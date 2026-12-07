namespace DeskPal.Core.Tests;

public sealed class StartupDeferrerTests
{
    [Fact]
    public void Schedule_BeforeFirstPaint_DoesNotRunUntilMarked()
    {
        using var deferrer = new StartupDeferrer();
        var ran = false;

        deferrer.Schedule(() => ran = true);

        Assert.False(ran);
        Assert.False(deferrer.HasPainted);
        Assert.Equal(1, deferrer.PendingCount);

        deferrer.MarkFirstPaint();

        Assert.True(ran);
        Assert.True(deferrer.HasPainted);
        Assert.Equal(0, deferrer.PendingCount);
    }

    [Fact]
    public async Task MarkFirstPaint_IsIdempotent()
    {
        using var deferrer = new StartupDeferrer();
        var count = 0;

        deferrer.Schedule(() => Interlocked.Increment(ref count));
        deferrer.MarkFirstPaint();
        deferrer.MarkFirstPaint();
        await deferrer.WaitForIdleAsync();

        Assert.Equal(1, count);
    }

    [Fact]
    public async Task Schedule_AfterFirstPaint_RunsImmediately()
    {
        using var deferrer = new StartupDeferrer();
        deferrer.MarkFirstPaint();

        var ran = false;
        deferrer.Schedule(() => ran = true);
        await deferrer.WaitForIdleAsync();

        Assert.True(ran);
    }

    [Fact]
    public async Task Dispose_BeforeFirstPaint_CancelsAndDropsPendingWork()
    {
        var deferrer = new StartupDeferrer();
        var ran = false;
        deferrer.Schedule(() => ran = true);

        deferrer.Dispose();
        deferrer.MarkFirstPaint();
        await deferrer.WaitForIdleAsync();

        Assert.False(ran);
        Assert.True(deferrer.IsDisposed);
        Assert.Equal(0, deferrer.PendingCount);
        Assert.True(deferrer.Token.IsCancellationRequested);
    }

    [Fact]
    public async Task Dispose_WhileTaskInFlight_SignalsCancellationToken()
    {
        var deferrer = new StartupDeferrer();
        var started = new TaskCompletionSource();
        var cancelled = new TaskCompletionSource();

        deferrer.Schedule(async ct =>
        {
            started.TrySetResult();
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, ct);
            }
            catch (OperationCanceledException)
            {
                cancelled.TrySetResult();
            }
        });

        deferrer.MarkFirstPaint();
        await started.Task;
        deferrer.Dispose();
        await cancelled.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await deferrer.WaitForIdleAsync().WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task Schedule_WhenTaskThrows_ReportsToOnErrorWithoutCrashing()
    {
        Exception? captured = null;
        using var deferrer = new StartupDeferrer(ex => captured = ex);

        deferrer.Schedule(_ => throw new InvalidOperationException("boom"));
        deferrer.MarkFirstPaint();
        await deferrer.WaitForIdleAsync();

        Assert.IsType<InvalidOperationException>(captured);
        Assert.Equal("boom", captured.Message);
    }

    [Fact]
    public void Schedule_AfterDispose_IsIgnored()
    {
        var deferrer = new StartupDeferrer();
        deferrer.Dispose();

        var ran = false;
        deferrer.Schedule(() => ran = true);

        Assert.False(ran);
        Assert.Equal(0, deferrer.PendingCount);
    }
}
