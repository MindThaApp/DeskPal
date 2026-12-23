using System.Diagnostics;
using System.Net;
using System.Text;
using CrashPrivacy;
using DeskPal.Core;
using Sentry;
using Xunit.Abstractions;

namespace DeskPal.Diagnostics.Tests;

/// <summary>
/// The crash report switch with real requests: the app's own options, gate, switch and cache folder, and the library's own network
/// handler, sending to a listener on this PC. The address and its key are made up, and nothing leaves the PC.
/// </summary>
[Collection(SentrySdkCollection.Name)]
public sealed class CrashReportingOverTheNetworkTests(ITestOutputHelper output)
{
    private const int Waiting = 4;

    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(20);

    // Long enough for a request that should not exist to show up on this PC.
    private static readonly TimeSpan Quiet = TimeSpan.FromSeconds(1);

    [Fact]
    public async Task With_reports_on_a_report_arrives()
    {
        await using var listener = new LoopbackListener();
        using var root = new TempDataRoot();
        using var reporter = new Reporter(listener, root);
        reporter.Start();

        reporter.Capture("qzmark-on");
        await listener.WaitForArrived(1);

        var request = Assert.Single(listener.Arrived);
        Assert.StartsWith("POST /api/1/envelope/ ", request.RequestLine);   // sent straight to the listener, not as to a proxy
        Assert.Contains("qzmark-on", request.Body);   // the marker gets through the redaction
        await AssertNothingMore(listener, 1);
    }

    [Fact]
    public async Task Switched_off_nothing_more_is_sent_or_kept_and_on_again_only_new_reports_go()
    {
        await using var listener = new LoopbackListener();
        using var root = new TempDataRoot();
        using var reporter = new Reporter(listener, root);
        reporter.Start();
        await HoldOneAndLetOthersWait(listener, root, reporter);

        var off = reporter.Run.ApplyInBackground(CrashReportingMode.Never);
        await listener.WaitForBrokenOff(1);
        await off.WaitAsync(Limit);   // the library is closed now, and what waited is deleted

        Assert.False(reporter.Run.IsRunning);
        Assert.False(SentrySdk.IsEnabled);
        Assert.False(CacheHolds(root, "qzmark"));
        Assert.False(Directory.Exists(root.Cache));
        reporter.Capture("qzmark-off");
        SentrySdk.CaptureException(new InvalidOperationException("qzmark-off-direct"));
        await Task.Delay(Quiet);
        Assert.Equal(1, listener.Begun);
        listener.Release();

        await reporter.Run.ApplyInBackground(CrashReportingMode.Always).WaitAsync(Limit);
        Assert.True(reporter.Run.IsRunning);
        reporter.Capture("qzmark-again");
        await listener.WaitForArrived(2);

        await AssertNothingMore(listener, 2);
        Assert.Contains("qzmark-onway", listener.Arrived[0].Body);
        Assert.Contains("qzmark-again", listener.Arrived[1].Body);
        Assert.DoesNotContain(listener.Arrived, r => r.Body.Contains("qzmark-waiting") || r.Body.Contains("qzmark-off"));
        Assert.Equal(1, listener.BrokenOff);
        Assert.Empty(reporter.Problems);
    }

    [Fact]
    public async Task At_a_normal_exit_a_waiting_report_goes_then_or_at_the_next_start()
    {
        await using var listener = new LoopbackListener();
        using var root = new TempDataRoot();
        using var reporter = new Reporter(listener, root);
        reporter.Start();
        listener.Hold();
        reporter.Capture("qzmark-first");
        await listener.WaitForArrived(1);
        reporter.Capture("qzmark-last");

        var exit = Task.Run(reporter.Run.Shutdown);
        // The library counts as off as soon as it starts to close; only then is the answer given.
        for (var i = 0; i < 1000 && SentrySdk.IsEnabled; i++) await Task.Delay(5);
        Assert.False(SentrySdk.IsEnabled);
        listener.Release();
        await exit.WaitAsync(Limit);

        if (Arrivals(listener, "qzmark-last") > 0)
        {
            output.WriteLine("The waiting report arrived during the exit.");
            return;
        }

        output.WriteLine("The waiting report stayed in the cache folder for the next start.");
        Assert.True(CacheHolds(root, "qzmark-last"), "Neither sent nor kept.");
        using var next = new Reporter(listener, root);
        next.Start();
        await WaitUntil(() => Arrivals(listener, "qzmark-last") > 0, "the kept report to arrive");
    }

    [Fact]
    public async Task At_an_exit_without_an_answer_a_waiting_report_stays_and_goes_at_the_next_start()
    {
        await using var listener = new LoopbackListener();
        using var root = new TempDataRoot();
        using var reporter = new Reporter(listener, root);
        reporter.Start();
        listener.Hold();
        reporter.Capture("qzmark-first");
        await listener.WaitForArrived(1);
        reporter.Capture("qzmark-last");
        await WaitUntil(() => CacheHolds(root, "qzmark-last"), "the report to wait in the cache folder");

        await Task.Run(reporter.Run.Shutdown).WaitAsync(Limit);   // the answer is still held

        Assert.False(SentrySdk.IsEnabled);
        Assert.True(CacheHolds(root, "qzmark-last"), "The report that was never answered is gone.");
        var before = Arrivals(listener, "qzmark-last");
        listener.Release();
        using var next = new Reporter(listener, root);
        next.Start();
        await WaitUntil(() => Arrivals(listener, "qzmark-last") > before, "the kept report to arrive");
    }

    [Fact]
    public async Task Switched_off_and_closed_at_once_nothing_more_is_sent_then_or_at_the_next_start()
    {
        await using var listener = new LoopbackListener();
        using var root = new TempDataRoot();
        using var reporter = new Reporter(listener, root);
        reporter.Start();
        await HoldOneAndLetOthersWait(listener, root, reporter);

        var off = reporter.Run.ApplyInBackground(CrashReportingMode.Never);
        await Task.Run(reporter.Run.Shutdown).WaitAsync(Limit);
        await off.WaitAsync(Limit);
        await listener.WaitForBrokenOff(1);

        Assert.False(SentrySdk.IsEnabled);
        Assert.False(CacheHolds(root, "qzmark"));
        await Task.Delay(Quiet);
        Assert.Equal(1, listener.Begun);
        listener.Release();

        using var next = new Reporter(listener, root);
        next.Start();
        await AssertNothingMore(listener, 1);   // nothing old goes at the start
        next.Capture("qzmark-again");
        await listener.WaitForArrived(2);

        await AssertNothingMore(listener, 2);
        Assert.Contains("qzmark-again", listener.Arrived[1].Body);
        Assert.DoesNotContain("qzmark-waiting", listener.Arrived[1].Body);
    }

    // One report on its way with its answer held, and several behind it, all of them in the cache folder.
    private static async Task HoldOneAndLetOthersWait(LoopbackListener listener, TempDataRoot root, Reporter reporter)
    {
        listener.Hold();
        reporter.Capture("qzmark-onway");
        await listener.WaitForArrived(1);
        for (var i = 0; i < Waiting; i++) reporter.Capture("qzmark-waiting-" + i);
        await WaitUntil(() => Enumerable.Range(0, Waiting).All(i => CacheHolds(root, "qzmark-waiting-" + i)), "the reports to wait in the cache folder");
        Assert.Equal(1, listener.Begun);
    }

    private static int Arrivals(LoopbackListener listener, string marker) => listener.Arrived.Count(r => r.Body.Contains(marker));

    private static bool CacheHolds(TempDataRoot root, string marker)
    {
        if (!Directory.Exists(root.Cache)) return false;
        try
        {
            foreach (var file in Directory.EnumerateFiles(root.Cache, "*", SearchOption.AllDirectories))
            {
                try
                {
                    using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    using var reader = new StreamReader(stream, Encoding.UTF8);
                    if (reader.ReadToEnd().Contains(marker, StringComparison.Ordinal)) return true;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // Moved or held by the library just now.
                }
            }
        }
        catch (DirectoryNotFoundException)
        {
            // Removed while it was read.
        }

        return false;
    }

    private static async Task WaitUntil(Func<bool> condition, string what)
    {
        var waited = Stopwatch.StartNew();
        while (!condition())
        {
            Assert.True(waited.Elapsed < Limit, "Waited for " + what + ".");
            await Task.Delay(20);
        }
    }

    private static async Task AssertNothingMore(LoopbackListener listener, int requests)
    {
        await Task.Delay(Quiet);
        Assert.Equal(requests, listener.Begun);
        Assert.Equal(requests, listener.Arrived.Count);
        Assert.Empty(listener.Errors);
    }

    // One run of the app: its switch with what CrashReporting hands to it, on a data folder in the temp folder. CrashReporting itself
    // needs the whole app, so its few lines are repeated here.
    private sealed class Reporter : IDisposable
    {
        private readonly List<string> _problems = [];

        public Reporter(LoopbackListener listener, TempDataRoot root)
        {
            var address = $"http://0123456789abcdef0123456789abcdef@127.0.0.1:{listener.Port}/1";
            var redactor = CrashReportRedactor.ForThisPc();
            var outbox = new CrashReportOutbox(new PendingCrashReports(Path.Combine(root.Path, "CrashReports", "pending")));
            CrashReporterRun? run = null;
            Run = run = new CrashReporterRun(
                gate => SentrySdk.Init(options =>
                {
                    CrashSentryScrubber.ConfigureOptions(
                        options,
                        address,
                        CrashReportRelease.Release("0.0.0", null),
                        CrashReportRelease.Environment(debug: true),
                        CrashReportCache.Folder(root.Path),
                        (evt, hint) => CrashSentryScrubber.FilterBeforeSend(
                            evt, hint, run!.Mode, redactor, (consented, serialize) => outbox.Admit(run!.Mode, consented, serialize), static _ => "{}"),
                        crumb => CrashSentryScrubber.ScrubBreadcrumb(crumb, redactor));
                    // Throwing here keeps the library from starting, so it never runs with any address but one on this PC.
                    if (!new Uri(options.Dsn!).IsLoopback) throw new InvalidOperationException("The address is not on this PC.");
                    options.HttpProxy = new NoProxy();
                    // The library's own way to the network: no handler or transport of the test.
                    Assert.Null(options.CreateHttpMessageHandler);
                    Assert.Null(options.Transport);
                    // Last, as in the app.
                    gate.Attach(options);
                }),
                () => CrashReportCache.RemoveOlder(root.Path),
                () =>
                {
                    outbox.DiscardPending();
                    CrashReportCache.RemoveAll(root.Path);
                },
                line => { lock (_problems) _problems.Add(line); });
        }

        public CrashReporterRun Run { get; }

        public IReadOnlyList<string> Problems { get { lock (_problems) return [.. _problems]; } }

        // As at the app's start.
        public void Start()
        {
            Run.Apply(CrashReportingMode.Always);
            Assert.True(Run.IsRunning, string.Join(" ", Problems));
        }

        public void Capture(string marker)
        {
            if (Run.TakesReports) SentrySdk.CaptureException(new InvalidOperationException(marker), scope => scope.SetTag("source", "test"));
        }

        public void Dispose() => Run.Shutdown();
    }

    // Says of every address that it is reached directly, so that a proxy set up on the PC has no part in this.
    private sealed class NoProxy : IWebProxy
    {
        public ICredentials? Credentials { get; set; }

        public Uri GetProxy(Uri destination) => destination;

        public bool IsBypassed(Uri host) => true;
    }
}
