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
    public void DefaultBackoffUsesOneTwoFiveSecondsThenSteadyThirtySecondsAndOpensFallbackPromptly()
    {
        var coord = new TrayStartupCoordinator();

        var o1 = coord.TryAttempt(() => throw new InvalidOperationException("TryCreate failed."));
        var o2 = coord.TryAttempt(() => throw new InvalidOperationException("TryCreate failed."));
        var o3 = coord.TryAttempt(() => throw new InvalidOperationException("TryCreate failed."));
        var o4 = coord.TryAttempt(() => throw new InvalidOperationException("TryCreate failed."));
        var o5 = coord.TryAttempt(() => false);
        var o6 = coord.TryAttempt(() => false);

        Assert.Equal(TimeSpan.FromSeconds(1), o1.RetryDelay);
        Assert.True(o1.ShouldScheduleRetry);
        Assert.False(o1.ShouldOpenMainFallback);
        Assert.False(o1.ShouldReportFailure);

        Assert.Equal(TimeSpan.FromSeconds(2), o2.RetryDelay);
        Assert.True(o2.ShouldScheduleRetry);
        Assert.False(o2.ShouldOpenMainFallback);
        Assert.False(o2.ShouldReportFailure);

        Assert.Equal(TimeSpan.FromSeconds(5), o3.RetryDelay);
        Assert.True(o3.ShouldScheduleRetry);
        Assert.False(o3.ShouldOpenMainFallback);
        Assert.False(o3.ShouldReportFailure);

        // Once the initial 1s/2s/5s ramp fails, MainWindow fallback + Sentry report fire once,
        // while steady-state 30 s retries keep running until the shell/taskbar becomes available.
        Assert.Equal(TrayRegistrationState.Unavailable, coord.State);
        Assert.True(o4.ShouldScheduleRetry);
        Assert.Equal(TimeSpan.FromSeconds(30), o4.RetryDelay);
        Assert.True(o4.ShouldOpenMainFallback);
        Assert.True(o4.ShouldReportFailure);

        Assert.True(o5.ShouldScheduleRetry);
        Assert.Equal(TimeSpan.FromSeconds(30), o5.RetryDelay);
        Assert.False(o5.ShouldOpenMainFallback);
        Assert.False(o5.ShouldReportFailure);

        Assert.True(o6.ShouldScheduleRetry);
        Assert.Equal(TimeSpan.FromSeconds(30), o6.RetryDelay);
        Assert.False(o6.ShouldOpenMainFallback);
        Assert.False(o6.ShouldReportFailure);

        // Steady-state recovery still succeeds and stops further retries.
        var recovered = coord.TryAttempt(() => true);
        Assert.True(recovered.Succeeded);
        Assert.False(recovered.ShouldScheduleRetry);
        Assert.True(coord.IsRegistered);
        Assert.True(coord.CanHideToTray);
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
    public void PersistentFailureRequestsFallbackAndReportOnceAcrossSteadyRetries()
    {
        var delays = new[] { TimeSpan.FromMilliseconds(250), TimeSpan.FromMilliseconds(750) };
        var coord = new TrayStartupCoordinator(delays, TimeSpan.FromSeconds(30));

        var o1 = coord.TryAttempt(() => throw new InvalidOperationException("TryCreate failed."));
        var o2 = coord.TryAttempt(() => throw new InvalidOperationException("TryCreate failed."));
        var o3 = coord.TryAttempt(() => throw new InvalidOperationException("TryCreate failed."));

        Assert.True(o1.ShouldScheduleRetry);
        Assert.True(o2.ShouldScheduleRetry);

        Assert.False(o3.Succeeded);
        Assert.True(o3.ShouldScheduleRetry);
        Assert.Equal(TimeSpan.FromSeconds(30), o3.RetryDelay);
        Assert.True(o3.ShouldOpenMainFallback);
        Assert.True(o3.ShouldReportFailure);
        Assert.Equal(TrayRegistrationState.Unavailable, coord.State);
        Assert.False(coord.IsRegistered);
        Assert.False(coord.CanHideToTray);
        Assert.Equal(3, coord.Attempts);
        Assert.NotNull(coord.LastError);

        // Subsequent 30 s retries keep scheduling without spamming fallback or failure reporting.
        var o4 = coord.TryAttempt(() => false);
        Assert.False(o4.Succeeded);
        Assert.True(o4.ShouldScheduleRetry);
        Assert.Equal(TimeSpan.FromSeconds(30), o4.RetryDelay);
        Assert.False(o4.ShouldOpenMainFallback);
        Assert.False(o4.ShouldReportFailure);
    }

    [Fact]
    public void MarkCreatedTransitionsFromUnavailableToRegistered()
    {
        var coord = new TrayStartupCoordinator([], TimeSpan.Zero);
        var failed = coord.TryAttempt(() => throw new InvalidOperationException("TryCreate failed."));
        Assert.True(failed.ShouldOpenMainFallback);
        Assert.False(failed.ShouldScheduleRetry);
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
    public void PrepareForTaskbarCreatedResetsRampWithoutReopeningFallback()
    {
        var delays = new[] { TimeSpan.FromMilliseconds(100) };
        var coord = new TrayStartupCoordinator(delays, TimeSpan.FromSeconds(30));

        _ = coord.TryAttempt(() => throw new InvalidOperationException("TryCreate failed."));
        var exhausted = coord.TryAttempt(() => throw new InvalidOperationException("TryCreate failed."));
        Assert.True(exhausted.ShouldOpenMainFallback);
        Assert.True(exhausted.ShouldReportFailure);
        Assert.Equal(TimeSpan.FromSeconds(30), exhausted.RetryDelay);

        Assert.True(coord.PrepareForTaskbarCreated(isCurrentlyCreated: false));
        Assert.Equal(TrayRegistrationState.Pending, coord.State);

        var retryAfterReset = coord.TryAttempt(() => false);
        Assert.True(retryAfterReset.ShouldScheduleRetry);
        Assert.Equal(TimeSpan.FromMilliseconds(100), retryAfterReset.RetryDelay);

        var steadyAgain = coord.TryAttempt(() => false);
        Assert.False(steadyAgain.Succeeded);
        Assert.True(steadyAgain.ShouldScheduleRetry);
        Assert.Equal(TimeSpan.FromSeconds(30), steadyAgain.RetryDelay);
        Assert.False(steadyAgain.ShouldOpenMainFallback);
        Assert.False(steadyAgain.ShouldReportFailure);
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

    [Fact]
    public void CreateInstallTrayIdIsDeterministicUniqueAndNonEmpty()
    {
        var id1 = TrayStartupCoordinator.CreateInstallTrayId(@"C:\Program Files\DeskPal\DeskPal.exe", @"C:\Users\Alice\AppData\Roaming\DeskPal");
        var id1Slash = TrayStartupCoordinator.CreateInstallTrayId(@"c:\program files\deskpal\DeskPal.exe", @"C:\Users\Alice\AppData\Roaming\DeskPal\");
        var idDebug = TrayStartupCoordinator.CreateInstallTrayId(@"C:\Program Files\DeskPal\DeskPal.exe", @"C:\Users\Alice\AppData\Roaming\DeskPal\debug");
        var idOtherBin = TrayStartupCoordinator.CreateInstallTrayId(@"C:\Temp\smoke\DeskPal.exe", @"C:\Users\Alice\AppData\Roaming\DeskPal");
        var idFallback = TrayStartupCoordinator.CreateInstallTrayId(null, null);

        Assert.NotEqual(Guid.Empty, id1);
        Assert.NotEqual(Guid.Empty, idFallback);
        Assert.Equal(id1, id1Slash);
        Assert.NotEqual(id1, idDebug);
        Assert.NotEqual(id1, idOtherBin);
        Assert.NotEqual(id1, idFallback);
    }
}
