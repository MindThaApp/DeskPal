using System.Text.RegularExpressions;
using CrashPrivacy;
using DeskPal.Core;
using Sentry;

namespace DeskPal.Diagnostics.Tests;

// The order in which the app stops and starts sending. What needs the app is checked in the source.
[Collection(SentrySdkCollection.Name)]
public sealed class CrashSwitchOffTests
{
    [Fact]
    public async Task Off_WhileReportsWait_SendsNoneOfThemAndLeavesNoFile()
    {
        using var root = new TempDataRoot();
        var network = new FakeNetwork(hold: true);
        var sender = new CrashSendSwitch();
        var gate = sender.Open(sender.Ask(on: true));
        Assert.NotNull(gate);
        using (SentrySendHarness.Start(gate, network, root.Cache))
        {
            SentrySendHarness.Report(6);
            await network.Entered;
            sender.Ask(on: false);
            Assert.False(sender.IsOpen);
        }
        CrashReportCache.RemoveAll(root.Path);
        Assert.Equal(1, network.Requests);
        Assert.False(Directory.Exists(root.Cache));
    }

    [Fact]
    public void Off_BetweenOpeningTheGateAndTheStart_SendsNothing()
    {
        using var root = new TempDataRoot();
        var network = new FakeNetwork();
        var sender = new CrashSendSwitch();
        var gate = sender.Open(sender.Ask(on: true));
        Assert.NotNull(gate);
        sender.Ask(on: false);
        using (SentrySendHarness.Start(gate, network, root.Cache)) SentrySendHarness.Report(2);
        Assert.Equal(0, network.Requests);
    }

    [Fact]
    public void Off_WhileAStartStillWaitsForItsTurn_CallsThatStartOff()
    {
        var sender = new CrashSendSwitch();
        var on = sender.Ask(on: true);
        sender.Ask(on: false);
        Assert.Null(sender.Open(on));
        Assert.False(sender.IsOpen);
    }

    [Fact]
    public async Task OffThenOn_SendsAgainThroughANewGate()
    {
        using var root = new TempDataRoot();
        var (before, after) = (new FakeNetwork(), new FakeNetwork());
        var sender = new CrashSendSwitch();
        var first = sender.Open(sender.Ask(on: true));
        var sdk = SentrySendHarness.Start(first!, before, root.Cache);
        sender.Ask(on: false);
        var on = sender.Ask(on: true);
        Assert.False(sender.IsOpen); // the running library has a closed gate, so it must not be kept
        sdk.Dispose();
        var second = sender.Open(on);
        Assert.NotNull(second);
        Assert.NotSame(first, second);
        using (SentrySendHarness.Start(second, after, root.Cache))
        {
            SentrySendHarness.Report(1);
            await SentrySendHarness.Flush(5);
        }
        Assert.Equal((0, 1), (before.Requests, after.Requests));
    }

    [Fact]
    public async Task OffThenOn_WhileTheClosingStillRuns_StartsAfterItAndTheNewReporterStays()
    {
        using var reporters = new BlockingReporters();
        reporters.Run.Apply(CrashReportingMode.Always);

        var off = reporters.Run.ApplyInBackground(CrashReportingMode.Never);
        Assert.True(reporters.Gates[0].IsClosed); // at once, on the caller's thread
        await reporters.Stopping;
        var on = reporters.Run.ApplyInBackground(CrashReportingMode.Always);
        Assert.Equal(["start 1", "stop 1"], reporters.Steps); // the new start waits for its turn
        reporters.Release();
        await on.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.True(off.IsCompleted);
        Assert.Equal(["start 1", "stop 1", "drop", "start 2"], reporters.Steps);
        Assert.False(reporters.Gates[1].IsClosed);
        Assert.True(reporters.Run.TakesReports);
    }

    [Fact]
    public async Task OffOnOff_WhileTheFirstClosingStillRuns_EndsOff()
    {
        using var reporters = new BlockingReporters();
        reporters.Run.Apply(CrashReportingMode.Always);

        _ = reporters.Run.ApplyInBackground(CrashReportingMode.Never);
        await reporters.Stopping;
        _ = reporters.Run.ApplyInBackground(CrashReportingMode.Always);
        var last = reporters.Run.ApplyInBackground(CrashReportingMode.Never);
        reporters.Release();
        await last.WaitAsync(TimeSpan.FromSeconds(10));

        // The "on" in between was called off before its turn, so it started nothing.
        Assert.Equal(["start 1", "stop 1", "drop", "drop"], reporters.Steps);
        Assert.False(reporters.Run.IsRunning);
        Assert.False(reporters.Run.TakesReports);
    }

    [Fact]
    public void AnExitWithReportsOn_LeavesTheGateOpenForWhatWaits()
    {
        using var reporters = new BlockingReporters();
        reporters.Release();
        reporters.Run.Apply(CrashReportingMode.Always);
        reporters.Run.Shutdown();
        Assert.Equal(["start 1", "stop 1"], reporters.Steps);
        Assert.False(reporters.Gates[0].IsClosed);
    }

    // Reporters that only note what is done with them. Closing one blocks until Release.
    private sealed class BlockingReporters : IDisposable
    {
        private readonly ManualResetEventSlim _release = new();
        private readonly TaskCompletionSource _stopping = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly List<string> _steps = [];

        public BlockingReporters() => Run = new(Start, static () => { }, () => Note("drop"), Note);

        public CrashReporterRun Run { get; }
        public List<CrashSendGate> Gates { get; } = [];
        public Task Stopping => _stopping.Task.WaitAsync(TimeSpan.FromSeconds(10));
        public IEnumerable<string> Steps { get { lock (_steps) return _steps.ToList(); } }

        public void Release() => _release.Set();

        // Not disposing the event: a worker may still wait on it when a test failed.
        public void Dispose() => _release.Set();

        private void Note(string step) { lock (_steps) _steps.Add(step); }

        private IDisposable Start(CrashSendGate gate)
        {
            Gates.Add(gate);
            var number = Gates.Count;
            Note("start " + number);
            return new Reporter(() =>
            {
                Note("stop " + number);
                _stopping.TrySetResult();
                _release.Wait(TimeSpan.FromSeconds(10));
            });
        }

        private sealed class Reporter(Action stop) : IDisposable
        {
            public void Dispose() => stop();
        }
    }

    [Fact]
    public void EveryPlaceWhereTheUserChooses_StopsSendingBeforeTheSave()
    {
        InOrder(Method(Source("SettingsHub.cs"), "public bool ChooseCrashReports(bool on)"),
            "Settings.ChooseCrashReports(on);", "if (!on) CrashReporting.TurnOff();", "Commit(false)");

        Assert.Contains("_hub.ChooseCrashReports(", Source("App.xaml.cs"), StringComparison.Ordinal);
        Assert.Contains("_hub.ChooseCrashReports(", Source("SettingsPage.xaml.cs"), StringComparison.Ordinal);
        Assert.Equal(2, Regex.Count(Source("CrashConsentUi.cs"), @"hub\.ChooseCrashReports\("));
        // Nobody goes around it.
        foreach (var file in Directory.EnumerateFiles(AppFolder(), "*.cs", SearchOption.TopDirectoryOnly))
        {
            if (Path.GetFileName(file) == "SettingsHub.cs") continue;
            Assert.DoesNotMatch(@"(?<!\b_?hub)\.ChooseCrashReports\(", File.ReadAllText(file));
        }
    }

    [Fact]
    public void AnyChangeToOff_ClosesTheGateBeforeItWaitsForTheWorker()
    {
        var code = Source("CrashReporterRun.cs");
        InOrder(Method(code, "public Task ApplyInBackground(CrashReportingMode mode)"), "_sender.Ask(", "_chain.ContinueWith(");
        InOrder(Method(code, "public void Apply(CrashReportingMode mode)"), "_sender.Ask(", "ApplyNow(");
        // The app hands over every change; what is already asked for is known in one place only.
        Assert.Contains("CrashReporting.ApplyInBackground(EffectiveCrashMode());", Method(Source("App.xaml.cs"), "private void OnSettingsChanged()"), StringComparison.Ordinal);
    }

    [Fact]
    public void ApplyNow_StopsThenDeletes_AndOpensANewGateBeforeTheStart()
    {
        var run = Source("CrashReporterRun.cs");
        InOrder(Method(run, "private void ApplyNow(CrashReportingMode mode, int ask)"), "_sender.IsOpen) return;", "StopSdk();", "drop();", "_sender.Open(ask)", "start(gate)");
        InOrder(Method(run, "public void Shutdown()"), "StopSdk();", "drop();");
        var code = Source("CrashReporting.cs");
        Assert.Contains("new(StartSdk, static () => CrashReportCache.RemoveOlder(AppData.Dir), DropWaiting,", code, StringComparison.Ordinal);
        // A run with reports off never loads the library: only this method names it, and it is never merged into its caller.
        Assert.Matches(@"MethodImplOptions\.NoInlining\)\]\s+private static IDisposable StartSdk\(CrashSendGate gate\)", code);
        // The gate goes in last, so it wraps whatever the options hold.
        Assert.Matches(@"gate\.Attach\(options\);\s+\}\);", code);
    }

    [Fact]
    public void AStartThatFailed_IsTriedAgainByTheUsersOwnOn_NotByEveryChange()
    {
        var code = Source("CrashReporterRun.cs");
        InOrder(Method(code, "private void ApplyNow(CrashReportingMode mode, int ask)"), "_startFailed = true;", "_sdk = start(gate);", "_startFailed = false;");
        Assert.Contains("if (_startFailed && _asked == CrashReportingMode.Always) _asked = null;", Method(code, "public void TurnOn()"), StringComparison.Ordinal);
        InOrder(Method(Source("SettingsHub.cs"), "public bool ChooseCrashReports(bool on)"), "CrashReporting.TurnOn();", "Commit(false)");
        var callers = Directory.EnumerateFiles(AppFolder(), "*.cs", SearchOption.TopDirectoryOnly)
            .Where(static f => File.ReadAllText(f).Contains("CrashReporting.TurnOn()", StringComparison.Ordinal)).Select(Path.GetFileName);
        Assert.Equal(["SettingsHub.cs"], callers);
    }

    [Fact]
    public void ALateChangeDuringARestore_CanSwitchOffButNotOn() =>
        InOrder(Method(Source("App.xaml.cs"), "private void OnSettingsChanged()"),
            "if (_restoring && EffectiveCrashMode() != CrashReportingMode.Never) return;", "CrashReporting.ApplyInBackground(EffectiveCrashMode());");

    [Fact]
    public void AFailedSaveOfTheSwitchOff_IsToldEvenAfterAnEarlierNotice()
    {
        Assert.Contains("SaveFailed?.Invoke(_turningCrashReportsOff);", Source("SettingsHub.cs"), StringComparison.Ordinal);
        Assert.Contains("if (_restoring || (_saveNoticeShown && !again)) return;", Source("App.xaml.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public void ARestoredFileThatSaysOff_StopsSendingBeforeTheRestart() =>
        InOrder(Method(Source("App.xaml.cs"), "private void RestoreUnsavedChanges()"), "SettingsRestore.FromTemp(AppData.SettingsPath, s, _settings)",
            "if (result == RestoreResult.Restart)", "_keepStateFile = t is not null;", "if (s is not null)", "_settingsRestored = true;",
            "CrashReporting.TurnOff();", "JsonFileStore.BlockWrites(AppData.SettingsPath);", "Shutdown(true, []);", "return;");

    private static string AppFolder()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "DeskPal.sln"))) dir = dir.Parent;
        return Path.Combine(dir?.FullName ?? throw new InvalidOperationException("DeskPal.sln not found above " + AppContext.BaseDirectory), "src", "DeskPal");
    }

    private static string Source(string file) => File.ReadAllText(Path.Combine(AppFolder(), file)).ReplaceLineEndings("\n");

    // From the signature to the closing brace of the method.
    private static string Method(string code, string signature)
    {
        var start = code.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(start >= 0, "not found: " + signature);
        var end = code.IndexOf("\n    }\n", start, StringComparison.Ordinal);
        Assert.True(end > start, "no end: " + signature);
        return code[start..end];
    }

    private static void InOrder(string code, params string[] steps)
    {
        var at = 0;
        foreach (var step in steps)
        {
            var next = code.IndexOf(step, at, StringComparison.Ordinal);
            Assert.True(next >= 0, "missing or out of order: " + step);
            at = next + step.Length;
        }
    }
}
