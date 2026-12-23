using System.Net;
using DeskPal.Core;
using Sentry;

namespace DeskPal.Diagnostics.Tests;

[Collection(SentrySdkCollection.Name)]
public sealed class CrashSendGateTests
{
    private static HttpRequestMessage Request() => new(HttpMethod.Post, "https://example.invalid/") { Content = new StringContent("x") };

    [Fact]
    public async Task Closed_AnswersWithAnEmptyOkAndNeverCallsTheNetwork()
    {
        var network = new FakeNetwork();
        var gate = new CrashSendGate(network);
        using var invoker = new HttpMessageInvoker(gate);
        gate.Close();
        gate.Close();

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
        using var invoker = new HttpMessageInvoker(new CrashSendGate(network));
        using var answer = await invoker.SendAsync(Request(), CancellationToken.None);
        using var direct = invoker.Send(Request(), CancellationToken.None);
        Assert.Equal("{}", await answer.Content.ReadAsStringAsync());
        Assert.Equal(2, network.Requests);
    }

    [Fact]
    public async Task Close_CancelsARunningRequest()
    {
        var network = new FakeNetwork(hold: true);
        var gate = new CrashSendGate(network);
        using var invoker = new HttpMessageInvoker(gate);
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
        using var invoker = new HttpMessageInvoker(new CrashSendGate(network));
        using var caller = new CancellationTokenSource();
        var running = invoker.SendAsync(Request(), caller.Token);
        await network.Entered;
        await caller.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running);
    }

    [Fact]
    public void Close_AfterDispose_DoesNotThrow()
    {
        var gate = new CrashSendGate(new FakeNetwork());
        gate.Dispose();
        gate.Close();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReportsThatWaitInTheLibraryNeverLeaveAfterClose(bool withCache)
    {
        using var root = new TempDataRoot();
        var network = new FakeNetwork(hold: true);
        var gate = new CrashSendGate(network);
        using (SentrySendHarness.Start(gate, withCache ? root.Cache : null))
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
        var old = new CrashSendGate(before);
        using (SentrySendHarness.Start(old, cache))
        {
            old.Close();
            SentrySendHarness.Report(2);
        }
        Assert.Equal(0, before.Requests);
        CrashReportCache.RemoveAll(root.Path);

        var after = new FakeNetwork();
        using (SentrySendHarness.Start(new CrashSendGate(after), cache))
        {
            SentrySendHarness.Report(1);
            await SentrySdk.FlushAsync(TimeSpan.FromSeconds(5));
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
        using (SentrySendHarness.Start(new CrashSendGate(network), withCache ? root.Cache : null)) SentrySendHarness.Report(3);
        Assert.Equal(3, network.Requests);
    }
}
