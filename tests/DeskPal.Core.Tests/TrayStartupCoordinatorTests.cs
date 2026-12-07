using System.Runtime.InteropServices;
using DeskPal.Core;

namespace DeskPal.Core.Tests;

public sealed class TrayStartupCoordinatorTests
{
    [Fact]
    public void ImmediateSuccessRegistersWithoutRetryOrFallback()
    {
        var coord = new TrayStartupCoordinator();

        var outcome = coord.TryAttempt(() => true);

        Assert.True(outcome.Succeeded);
        Assert.False(outcome.ShouldScheduleRetry);
        Assert.False(outcome.ShouldOpenMainFallback);
        Assert.False(outcome.ShouldReportFailure);
        Assert.Equal(TrayRegistrationState.Registered, coord.State);
        Assert.True(coord.IsRegistered);
        Assert.True(coord.CanHideToTray);
        Assert.Equal(1, coord.Attempts);
        Assert.Null(coord.LastError);
    }

    [Fact]
    public void TransientInvalidOperationExceptionSucceedsOnRetry()
    {
        var delays = new[] { TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(300) };
        var coord = new TrayStartupCoordinator(delays);
        var attempt = 0;

        var first = coord.TryAttempt(() =>
        {
            attempt++;
            throw new InvalidOperationException("TryCreate failed.");
        });

        Assert.False(first.Succeeded);
        Assert.True(first.ShouldScheduleRetry);
        Assert.Equal(TimeSpan.FromMilliseconds(100), first.RetryDelay);
        Assert.False(first.ShouldOpenMainFallback);
        Assert.False(first.ShouldReportFailure);
        Assert.Equal(TrayRegistrationState.Retrying, coord.State);
        Assert.False(coord.CanHideToTray);
        Assert.IsType<InvalidOperationException>(coord.LastError);

        var second = coord.TryAttempt(() =>
        {
            attempt++;
            return true;
        });

        Assert.True(second.Succeeded);
        Assert.False(second.ShouldScheduleRetry);
        Assert.False(second.ShouldOpenMainFallback);
        Assert.False(second.ShouldReportFailure);
        Assert.Equal(TrayRegistrationState.Registered, coord.State);
        Assert.True(coord.IsRegistered);
        Assert.True(coord.CanHideToTray);
        Assert.Equal(2, attempt);
        Assert.Equal(2, coord.Attempts);
        Assert.Null(coord.LastError);
    }

    [Fact]
    public void TransientComExceptionAndFalseReturnRecoverOnFinalRetry()
    {
        var delays = new[] { TimeSpan.FromMilliseconds(50), TimeSpan.FromMilliseconds(150) };
        var coord = new TrayStartupCoordinator(delays);
        var calls = 0;

        var o1 = coord.TryAttempt(() =>
        {
            calls++;
            throw new COMException("Shell busy", unchecked((int)0x80004005));
        });
        var o2 = coord.TryAttempt(() =>
        {
            calls++;
            return false;
        });
        var o3 = coord.TryAttempt(() =>
        {
            calls++;
            return true;
        });

        Assert.True(o1.ShouldScheduleRetry);
        Assert.Equal(TimeSpan.FromMilliseconds(50), o1.RetryDelay);
        Assert.True(o2.ShouldScheduleRetry);
        Assert.Equal(TimeSpan.FromMilliseconds(150), o2.RetryDelay);
        Assert.True(o3.Succeeded);
        Assert.True(coord.CanHideToTray);
        Assert.Equal(3, calls);
    }

    [Fact]
    public void PersistentFailureExhaustsRetriesAndRequestsMainWindowFallbackOnce()
    {
        var delays = new[] { TimeSpan.FromMilliseconds(250), TimeSpan.FromMilliseconds(750) };
        var coord = new TrayStartupCoordinator(delays);

        var o1 = coord.TryAttempt(() => throw new InvalidOperationException("TryCreate failed."));
        var o2 = coord.TryAttempt(() => throw new InvalidOperationException("TryCreate failed."));
        var o3 = coord.TryAttempt(() => throw new InvalidOperationException("TryCreate failed."));

        Assert.True(o1.ShouldScheduleRetry);
        Assert.True(o2.ShouldScheduleRetry);

        Assert.False(o3.Succeeded);
        Assert.False(o3.ShouldScheduleRetry);
        Assert.True(o3.ShouldOpenMainFallback);
        Assert.True(o3.ShouldReportFailure);
        Assert.Equal(TrayRegistrationState.Unavailable, coord.State);
        Assert.False(coord.IsRegistered);
        Assert.False(coord.CanHideToTray);
        Assert.Equal(3, coord.Attempts);
        Assert.NotNull(coord.LastError);

        // An extra attempt after exhaustion does not spam fallback or failure reporting.
        var o4 = coord.TryAttempt(() => false);
        Assert.False(o4.Succeeded);
        Assert.False(o4.ShouldOpenMainFallback);
        Assert.False(o4.ShouldReportFailure);
    }

    [Fact]
    public void MarkCreatedTransitionsFromUnavailableToRegistered()
    {
        var coord = new TrayStartupCoordinator([]);
        var failed = coord.TryAttempt(() => throw new InvalidOperationException("TryCreate failed."));
        Assert.True(failed.ShouldOpenMainFallback);
        Assert.False(coord.CanHideToTray);

        Assert.True(coord.MarkCreated());
        Assert.Equal(TrayRegistrationState.Registered, coord.State);
        Assert.True(coord.IsRegistered);
        Assert.True(coord.CanHideToTray);
        Assert.Null(coord.LastError);

        // Idempotent once already registered.
        Assert.False(coord.MarkCreated());
        var noop = coord.TryAttempt(() => throw new InvalidOperationException("Should not run"));
        Assert.True(noop.Succeeded);
        Assert.Equal(1, coord.Attempts);
    }

    [Fact]
    public void PrepareForTaskbarCreatedResetsBoundedRetriesWithoutReopeningFallback()
    {
        var delays = new[] { TimeSpan.FromMilliseconds(100) };
        var coord = new TrayStartupCoordinator(delays);

        _ = coord.TryAttempt(() => throw new InvalidOperationException("TryCreate failed."));
        var exhausted = coord.TryAttempt(() => throw new InvalidOperationException("TryCreate failed."));
        Assert.True(exhausted.ShouldOpenMainFallback);
        Assert.True(exhausted.ShouldReportFailure);

        Assert.True(coord.PrepareForTaskbarCreated(isCurrentlyCreated: false));
        Assert.Equal(TrayRegistrationState.Pending, coord.State);

        var retryAfterReset = coord.TryAttempt(() => false);
        Assert.True(retryAfterReset.ShouldScheduleRetry);
        Assert.Equal(TimeSpan.FromMilliseconds(100), retryAfterReset.RetryDelay);

        var exhaustedAgain = coord.TryAttempt(() => false);
        Assert.False(exhaustedAgain.Succeeded);
        Assert.False(exhaustedAgain.ShouldOpenMainFallback);
        Assert.False(exhaustedAgain.ShouldReportFailure);
    }

    [Fact]
    public void PrepareForTaskbarCreatedWhenAlreadyCreatedMarksRegistered()
    {
        var coord = new TrayStartupCoordinator([]);
        _ = coord.TryAttempt(() => false);

        var shouldRetry = coord.PrepareForTaskbarCreated(isCurrentlyCreated: true);

        Assert.False(shouldRetry);
        Assert.True(coord.IsRegistered);
        Assert.True(coord.CanHideToTray);
    }

    [Fact]
    public void ExpectedCreationExceptionPredicateMatchesOnlyInvalidOpAndCom()
    {
        Assert.True(TrayStartupCoordinator.IsExpectedCreationException(new InvalidOperationException("TryCreate failed.")));
        Assert.True(TrayStartupCoordinator.IsExpectedCreationException(new COMException("COM")));
        Assert.False(TrayStartupCoordinator.IsExpectedCreationException(new ArgumentException("bad arg")));
        Assert.False(TrayStartupCoordinator.IsExpectedCreationException(null));

        var coord = new TrayStartupCoordinator([]);
        Assert.Throws<ArgumentException>(() => coord.TryAttempt(() => throw new ArgumentException("unexpected")));
    }

    [Fact]
    public void DisposeStopsFurtherAttemptsAndTransitions()
    {
        var coord = new TrayStartupCoordinator();
        coord.Dispose();

        var outcome = coord.TryAttempt(() => true);
        Assert.False(outcome.Succeeded);
        Assert.False(outcome.ShouldScheduleRetry);
        Assert.False(outcome.ShouldOpenMainFallback);
        Assert.False(outcome.ShouldReportFailure);
        Assert.False(coord.MarkCreated());
        Assert.False(coord.PrepareForTaskbarCreated(isCurrentlyCreated: false));
        Assert.Equal(0, coord.Attempts);
    }
}
