using System.Runtime.InteropServices;

namespace DeskPal.Core;

public enum TrayRegistrationState
{
    Pending,
    Registered,
    Retrying,
    Unavailable,
}

public sealed record TrayAttemptOutcome(
    bool Succeeded,
    bool ShouldScheduleRetry,
    TimeSpan RetryDelay,
    bool ShouldOpenMainFallback,
    bool ShouldReportFailure);

/// <summary>
/// Coordinates bounded, non-blocking tray icon registration retries and MainWindow fallback
/// when Shell_NotifyIcon / TrayIcon.ForceCreate fails transiently or persistently.
/// </summary>
public sealed class TrayStartupCoordinator : IDisposable
{
    public static readonly IReadOnlyList<TimeSpan> DefaultRetryDelays =
    [
        TimeSpan.FromMilliseconds(250),
        TimeSpan.FromMilliseconds(750),
        TimeSpan.FromMilliseconds(1500),
    ];

    private readonly IReadOnlyList<TimeSpan> _retryDelays;
    private int _retryIndex;
    private bool _fallbackSignalled;
    private bool _failureReported;
    private bool _disposed;

    public TrayStartupCoordinator(IReadOnlyList<TimeSpan>? retryDelays = null)
    {
        _retryDelays = retryDelays ?? DefaultRetryDelays;
    }

    public TrayRegistrationState State { get; private set; } = TrayRegistrationState.Pending;
    public bool IsRegistered => State == TrayRegistrationState.Registered;
    public bool CanHideToTray => IsRegistered;
    public int Attempts { get; private set; }
    public Exception? LastError { get; private set; }

    public static bool IsExpectedCreationException(Exception? exception) =>
        exception is InvalidOperationException or COMException;

    /// <summary>
    /// Runs one bounded registration attempt without throwing expected tray creation exceptions.
    /// </summary>
    public TrayAttemptOutcome TryAttempt(Func<bool> tryCreate)
    {
        ArgumentNullException.ThrowIfNull(tryCreate);
        if (_disposed)
            return new(false, false, TimeSpan.Zero, false, false);
        if (State == TrayRegistrationState.Registered)
            return new(true, false, TimeSpan.Zero, false, false);

        Attempts++;
        try
        {
            if (tryCreate())
            {
                MarkRegisteredCore();
                return new(true, false, TimeSpan.Zero, false, false);
            }
        }
        catch (Exception ex) when (IsExpectedCreationException(ex))
        {
            LastError = ex;
        }

        if (_retryIndex < _retryDelays.Count)
        {
            var delay = _retryDelays[_retryIndex++];
            State = TrayRegistrationState.Retrying;
            return new(false, true, delay, false, false);
        }

        State = TrayRegistrationState.Unavailable;
        var openFallback = !_fallbackSignalled;
        _fallbackSignalled = true;
        var reportFailure = !_failureReported;
        _failureReported = true;
        return new(false, false, TimeSpan.Zero, openFallback, reportFailure);
    }

    /// <summary>
    /// Marks the tray icon as created (for example when TrayIcon.Created fires from TaskbarCreated).
    /// </summary>
    public bool MarkCreated()
    {
        if (_disposed || State == TrayRegistrationState.Registered)
            return false;
        MarkRegisteredCore();
        return true;
    }

    /// <summary>
    /// Resets bounded retry state when the shell broadcasts TaskbarCreated while the icon is not created.
    /// Returns true if the caller should run a fresh registration attempt.
    /// </summary>
    public bool PrepareForTaskbarCreated(bool isCurrentlyCreated)
    {
        if (_disposed)
            return false;
        if (isCurrentlyCreated)
        {
            MarkCreated();
            return false;
        }
        State = TrayRegistrationState.Pending;
        _retryIndex = 0;
        return true;
    }

    /// <summary>
    /// Stops any further registration attempts during shutdown.
    /// </summary>
    public void Dispose() => _disposed = true;

    private void MarkRegisteredCore()
    {
        State = TrayRegistrationState.Registered;
        LastError = null;
        _retryIndex = 0;
    }
}
