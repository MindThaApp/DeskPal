namespace DeskPal.Core.Tests;

public class TrayCreateCoordinatorTests
{
    private sealed class FakeTray { }

    [Fact]
    public void InitialSuccess_CreatesImmediately_WithoutSchedulingRetry()
    {
        var created = new FakeTray();
        FakeTray? attached = null;
        var scheduled = new List<(TimeSpan Delay, Action Callback)>();
        var failures = 0;
        var exhausted = 0;

        var coordinator = new TrayCreateCoordinator<FakeTray>(
            _ => created,
            tray => attached = tray,
            (d, cb) => scheduled.Add((d, cb)),
            (_, _) => failures++,
            (_, _) => exhausted++);

        coordinator.Start();

        Assert.Same(created, attached);
        Assert.True(coordinator.IsCreated);
        Assert.False(coordinator.IsPending);
        Assert.False(coordinator.IsExhausted);
        Assert.Equal(1, coordinator.Attempts);
        Assert.Empty(scheduled);
        Assert.Equal(0, failures);
        Assert.Equal(0, exhausted);
    }

    [Fact]
    public void TransientInvalidOperationException_RetriesWithBackoff_ThenSucceeds()
    {
        var created = new FakeTray();
        FakeTray? attached = null;
        var scheduled = new List<(TimeSpan Delay, Action Callback)>();
        var failedAttempts = new List<int>();
        var exhausted = 0;

        var coordinator = new TrayCreateCoordinator<FakeTray>(
            attempt => attempt < 2 ? throw new InvalidOperationException("TryCreate failed.") : created,
            tray => attached = tray,
            (d, cb) => scheduled.Add((d, cb)),
            (_, attempt) => failedAttempts.Add(attempt),
            (_, _) => exhausted++,
            new TrayCreationOptions(maxAttempts: 5, initialDelay: TimeSpan.FromMilliseconds(250), maxDelay: TimeSpan.FromSeconds(1)));

        coordinator.Start();

        Assert.Null(attached);
        Assert.True(coordinator.IsPending);
        Assert.False(coordinator.IsCreated);
        Assert.Single(scheduled);
        Assert.Equal(TimeSpan.FromMilliseconds(250), scheduled[0].Delay);

        scheduled[0].Callback();

        Assert.Null(attached);
        Assert.True(coordinator.IsPending);
        Assert.Equal(2, scheduled.Count);
        Assert.Equal(TimeSpan.FromMilliseconds(500), scheduled[1].Delay);

        scheduled[1].Callback();

        Assert.Same(created, attached);
        Assert.True(coordinator.IsCreated);
        Assert.False(coordinator.IsPending);
        Assert.False(coordinator.IsExhausted);
        Assert.Equal(3, coordinator.Attempts);
        Assert.Equal([0, 1], failedAttempts);
        Assert.Equal(0, exhausted);
    }

    [Fact]
    public void AllAttemptsFail_ExhaustsGracefully_AndReportsOnceWithoutThrowing()
    {
        FakeTray? attached = null;
        var scheduled = new List<(TimeSpan Delay, Action Callback)>();
        var failedAttempts = new List<int>();
        Exception? exhaustedEx = null;
        var exhaustedAttempts = 0;
        var exhaustedCalls = 0;

        var coordinator = new TrayCreateCoordinator<FakeTray>(
            attempt => throw new InvalidOperationException($"TryCreate failed ({attempt})."),
            tray => attached = tray,
            (d, cb) => scheduled.Add((d, cb)),
            (_, attempt) => failedAttempts.Add(attempt),
            (ex, attempts) =>
            {
                exhaustedCalls++;
                exhaustedEx = ex;
                exhaustedAttempts = attempts;
            },
            new TrayCreationOptions(maxAttempts: 4, initialDelay: TimeSpan.FromMilliseconds(200), maxDelay: TimeSpan.FromMilliseconds(500)));

        coordinator.Start();
        for (var i = 0; i < scheduled.Count; i++)
            scheduled[i].Callback();

        Assert.Null(attached);
        Assert.False(coordinator.IsCreated);
        Assert.False(coordinator.IsPending);
        Assert.True(coordinator.IsExhausted);
        Assert.Equal(4, coordinator.Attempts);
        Assert.Equal([0, 1, 2, 3], failedAttempts);
        Assert.Equal([TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(400), TimeSpan.FromMilliseconds(500)],
            scheduled.Select(s => s.Delay));
        Assert.Equal(1, exhaustedCalls);
        Assert.Equal(4, exhaustedAttempts);
        Assert.IsType<InvalidOperationException>(exhaustedEx);
    }

    [Fact]
    public void Cancel_PreventsScheduledRetryFromRunning()
    {
        var attempts = 0;
        var scheduled = new List<(TimeSpan Delay, Action Callback)>();
        var coordinator = new TrayCreateCoordinator<FakeTray>(
            _ => { attempts++; throw new InvalidOperationException("TryCreate failed."); },
            _ => { },
            (d, cb) => scheduled.Add((d, cb)));

        coordinator.Start();
        Assert.True(coordinator.IsPending);
        Assert.Equal(1, attempts);

        coordinator.Cancel();
        Assert.False(coordinator.IsPending);

        scheduled[0].Callback();
        Assert.Equal(1, attempts);
        Assert.False(coordinator.IsCreated);
        Assert.False(coordinator.IsExhausted);
    }

    [Fact]
    public void DoubleStart_IsIgnored()
    {
        var attempts = 0;
        var coordinator = new TrayCreateCoordinator<FakeTray>(
            _ => { attempts++; return new FakeTray(); },
            _ => { },
            (_, _) => { });

        coordinator.Start();
        coordinator.Start();

        Assert.Equal(1, attempts);
    }

    [Fact]
    public void SlowRetry_KeepsTryingQuietlyAfterExhaustion_AndAttachesWhenTheTaskbarAppears()
    {
        FakeTray? attached = null;
        var scheduled = new List<(TimeSpan Delay, Action Callback)>();
        var exhaustedCalls = 0;
        var failedCalls = 0;
        var taskbarUp = false;

        var coordinator = new TrayCreateCoordinator<FakeTray>(
            attempt => taskbarUp ? new FakeTray() : throw new InvalidOperationException("TryCreate failed."),
            tray => attached = tray,
            (d, cb) => scheduled.Add((d, cb)),
            (_, _) => failedCalls++,
            (_, _) => exhaustedCalls++,
            new TrayCreationOptions(maxAttempts: 2, initialDelay: TimeSpan.FromMilliseconds(100), maxDelay: TimeSpan.FromMilliseconds(100),
                slowRetryInterval: TimeSpan.FromSeconds(30)));

        coordinator.Start();
        scheduled[0].Callback();                      // second bounded attempt fails: exhausted
        Assert.True(coordinator.IsExhausted);
        Assert.Equal(1, exhaustedCalls);
        Assert.Equal(TimeSpan.FromSeconds(30), scheduled[^1].Delay);

        scheduled[^1].Callback();                     // quiet slow attempt, still no taskbar
        scheduled[^1].Callback();
        Assert.Null(attached);
        Assert.Equal(1, exhaustedCalls);              // not reported again
        Assert.Equal(2, failedCalls);                 // slow attempts are not reported as failures

        taskbarUp = true;
        scheduled[^1].Callback();
        Assert.NotNull(attached);
        Assert.True(coordinator.IsCreated);
        Assert.False(coordinator.IsExhausted);
    }

    [Fact]
    public void SlowRetry_StopsWhenCancelled()
    {
        var scheduled = new List<(TimeSpan Delay, Action Callback)>();
        var creates = 0;
        var coordinator = new TrayCreateCoordinator<FakeTray>(
            _ => { creates++; throw new InvalidOperationException("no taskbar"); },
            _ => { },
            (d, cb) => scheduled.Add((d, cb)),
            options: new TrayCreationOptions(maxAttempts: 1, slowRetryInterval: TimeSpan.FromSeconds(30)));
        coordinator.Start();
        coordinator.Cancel();
        var before = creates;
        scheduled[^1].Callback();
        Assert.Equal(before, creates);
    }
}
