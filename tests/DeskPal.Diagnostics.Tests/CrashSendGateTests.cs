using System.Net;
using System.Runtime.Loader;
using CrashPrivacy;
using DeskPal.Core;
using Sentry;

namespace DeskPal.Diagnostics.Tests;

[Collection(SentrySdkCollection.Name)]
public sealed class CrashSendGateTests
{
    private static HttpRequestMessage Request() => new(HttpMethod.Post, "https://example.invalid/") { Content = new StringContent("x") };

    // The way to the network as the library gets it.
    private static HttpMessageInvoker Through(CrashSendGate gate, HttpMessageHandler network)
    {
        var options = new SentryOptions { CreateHttpMessageHandler = () => network };
        gate.Attach(options);
        return new HttpMessageInvoker(options.CreateHttpMessageHandler!());
    }

    [Fact]
    public async Task Closed_AnswersWithAnEmptyOkAndNeverCallsTheNetwork()
    {
        var network = new FakeNetwork();
        var gate = new CrashSendGate();
        using var invoker = Through(gate, network);
        Assert.False(gate.IsClosed);
        gate.Close();
        gate.Close();
        Assert.True(gate.IsClosed);

        using var answer = await invoker.SendAsync(Request(), CancellationToken.None);
        using var direct = invoker.Send(Request(), CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        Assert.Empty(await answer.Content.ReadAsByteArrayAsync());
        Assert.Equal(HttpStatusCode.OK, direct.StatusCode);
        Assert.Equal(0, network.Requests);
    }

    [Fact]
    public async Task Open_LetsRequestsThrough()
    {
        var network = new FakeNetwork();
        using var invoker = Through(new CrashSendGate(), network);
        using var answer = await invoker.SendAsync(Request(), CancellationToken.None);
        using var direct = invoker.Send(Request(), CancellationToken.None);
        Assert.Equal("{}", await answer.Content.ReadAsStringAsync());
        Assert.Equal(2, network.Requests);
    }

    [Fact]
    public async Task Close_CancelsARunningRequest()
    {
        var network = new FakeNetwork(hold: true);
        var gate = new CrashSendGate();
        using var invoker = Through(gate, network);
        var running = invoker.SendAsync(Request(), CancellationToken.None);
        await network.Entered;

        gate.Close();

        await network.Cancelled;
        using var answer = await running.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
    }

    [Fact]
    public async Task TheCallersOwnCancelIsStillACancel()
    {
        var network = new FakeNetwork(hold: true);
        using var invoker = Through(new CrashSendGate(), network);
        using var caller = new CancellationTokenSource();
        var running = invoker.SendAsync(Request(), caller.Token);
        await network.Entered;
        await caller.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running);
    }

    [Fact]
    public void Close_AfterTheLibraryDisposedItsHandler_DoesNotThrow()
    {
        var gate = new CrashSendGate();
        Through(gate, new FakeNetwork()).Dispose();
        gate.Close();
    }

    [Fact]
    public async Task Close_BeforeAttach_LetsNothingThroughLater()
    {
        var network = new FakeNetwork();
        var gate = new CrashSendGate();
        gate.Close();
        using var invoker = Through(gate, network);
        using var answer = await invoker.SendAsync(Request(), CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        Assert.Equal(0, network.Requests);
    }

    [Fact]
    public async Task Attach_WithoutAHandlerInTheOptions_WrapsADefaultOne()
    {
        var options = new SentryOptions();
        var gate = new CrashSendGate();
        gate.Attach(options);
        gate.Close(); // so nothing really goes out
        using var invoker = new HttpMessageInvoker(options.CreateHttpMessageHandler!());
        using var answer = await invoker.SendAsync(Request(), CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
    }

    // A second copy of this assembly, which notes every assembly it needs. In a run with reports off the library is never one of them.
    [Fact]
    public void TheGateAndTheSwitch_NeverLoadTheLibrary_OnlyAttachDoes()
    {
        var context = new NotingLoadContext();
        try
        {
            var copy = context.LoadFromAssemblyPath(typeof(CrashSendGate).Assembly.Location);
            var gateType = copy.GetType(typeof(CrashSendGate).FullName!, throwOnError: true)!;
            var gate = Activator.CreateInstance(gateType)!;
            gateType.GetMethod("Close")!.Invoke(gate, null);
            Assert.True((bool)gateType.GetProperty("IsClosed")!.GetValue(gate)!);

            var switchType = copy.GetType(typeof(CrashSendSwitch).FullName!, throwOnError: true)!;
            var sender = Activator.CreateInstance(switchType)!;
            var ask = switchType.GetMethod("Ask")!;
            Assert.NotNull(switchType.GetMethod("Open")!.Invoke(sender, [ask.Invoke(sender, [true])]));
            ask.Invoke(sender, [false]);
            Assert.DoesNotContain("Sentry", context.Needed);

            _ = gateType.GetMethod("Attach")!.GetParameters()[0].ParameterType;
            Assert.Contains("Sentry", context.Needed); // so the check above would have seen it
        }
        finally { context.Unload(); }
    }

    private sealed class NotingLoadContext() : AssemblyLoadContext("noting", isCollectible: true)
    {
        public List<string> Needed { get; } = [];

        protected override System.Reflection.Assembly? Load(System.Reflection.AssemblyName assemblyName)
        {
            lock (Needed) Needed.Add(assemblyName.Name ?? "");
            return null; // taken from where it is loaded already
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReportsThatWaitInTheLibraryNeverLeaveAfterClose(bool withCache)
    {
        using var root = new TempDataRoot();
        var network = new FakeNetwork(hold: true);
        var gate = new CrashSendGate();
        using (SentrySendHarness.Start(gate, network, withCache ? root.Cache : null))
        {
            SentrySendHarness.Report(6);
            await network.Entered; // the first one is on its way, the others wait behind it
            gate.Close();
            await network.Cancelled;
        }
        Assert.Equal(1, network.Requests);

        CrashReportCache.RemoveAll(root.Path);
        Assert.False(Directory.Exists(root.Cache));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ANewGateSendsAfterAnOldOneWasClosed(bool withCache)
    {
        using var root = new TempDataRoot();
        var cache = withCache ? root.Cache : null;
        var before = new FakeNetwork();
        var old = new CrashSendGate();
        using (SentrySendHarness.Start(old, before, cache))
        {
            old.Close();
            SentrySendHarness.Report(2);
        }
        Assert.Equal(0, before.Requests);
        CrashReportCache.RemoveAll(root.Path);

        var after = new FakeNetwork();
        using (SentrySendHarness.Start(new CrashSendGate(), after, cache))
        {
            SentrySendHarness.Report(1);
            await SentrySendHarness.Flush(5);
        }
        Assert.Equal(1, after.Requests);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WithoutClose_ANormalExitStillSendsWhatWaits(bool withCache)
    {
        using var root = new TempDataRoot();
        var network = new FakeNetwork();
        using (SentrySendHarness.Start(new CrashSendGate(), network, withCache ? root.Cache : null)) SentrySendHarness.Report(3);
        Assert.Equal(3, network.Requests);
    }
}
