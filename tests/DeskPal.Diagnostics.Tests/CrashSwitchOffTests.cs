using System.Text.RegularExpressions;
using CrashPrivacy;
using DeskPal.Core;
using Sentry;

namespace DeskPal.Diagnostics.Tests;

// The order in which the app stops and starts sending. CrashReporting itself needs the app, so its steps are checked in the source.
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
        var code = Source("CrashReporting.cs");
        InOrder(Method(code, "public static void ApplyInBackground(CrashReportingMode mode)"), "Sender.Ask(", "_chain.ContinueWith(");
        InOrder(Method(code, "public static void Apply(CrashReportingMode mode)"), "Sender.Ask(", "ApplyNow(");
        // The app hands over every change; what is already asked for is known in one place only.
        Assert.Contains("CrashReporting.ApplyInBackground(EffectiveCrashMode());", Method(Source("App.xaml.cs"), "private void OnSettingsChanged()"), StringComparison.Ordinal);
    }

    [Fact]
    public void ApplyNow_StopsThenDeletes_AndOpensANewGateBeforeTheStart()
    {
        var code = Source("CrashReporting.cs");
        var apply = Method(code, "private static void ApplyNow(CrashReportingMode mode, int ask)");
        InOrder(apply, "Sender.IsOpen) return;", "StopSdk();", "DropWaiting();", "Sender.Open(ask)", "StartSdk(gate)");
        InOrder(Method(code, "public static void Shutdown()"), "StopSdk();", "DropWaiting();");
        // A run with reports off never loads the library: only this method names it, and it is never merged into its caller.
        Assert.Matches(@"MethodImplOptions\.NoInlining\)\]\s+private static IDisposable StartSdk\(CrashSendGate gate\)", code);
        // The gate goes in last, so it wraps whatever the options hold.
        Assert.Matches(@"gate\.Attach\(options\);\s+\}\);", code);
    }

    [Fact]
    public void AStartThatFailed_IsTriedAgainByTheUsersOwnOn_NotByEveryChange()
    {
        var code = Source("CrashReporting.cs");
        InOrder(Method(code, "private static void ApplyNow(CrashReportingMode mode, int ask)"), "_startFailed = true;", "_sdk = StartSdk(gate);", "_startFailed = false;");
        Assert.Contains("if (_startFailed && _asked == CrashReportingMode.Always) _asked = null;", Method(code, "public static void TurnOn()"), StringComparison.Ordinal);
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
