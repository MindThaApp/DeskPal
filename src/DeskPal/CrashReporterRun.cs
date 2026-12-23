using CrashPrivacy;
using DeskPal.Core;

namespace DeskPal;

/// <summary>
/// Starts and stops the crash reporter, one change after the other. Free of the app and of the crash-report library, so tests use it
/// directly with a reporter of their own.
/// </summary>
/// <param name="start">Starts a reporter behind the given gate; disposing what it returns closes it.</param>
/// <param name="beforeStart">Runs before every start of a reporter.</param>
/// <param name="drop">Deletes what waits to be sent; runs while reports are off, after the reporter is closed.</param>
internal sealed class CrashReporterRun(Func<CrashSendGate, IDisposable> start, Action beforeStart, Action drop, Action<string> log)
{
    private readonly object _gate = new();
    private readonly object _chainGate = new();
    private readonly CrashSendSwitch _sender = new();
    private Task _chain = Task.CompletedTask;
    private IDisposable? _sdk;
    private CrashReportingMode _mode = CrashReportingMode.Never;
    // What was asked for last, under _chainGate; _mode follows when its turn comes.
    private CrashReportingMode? _asked;
    // The reporter was asked to start and did not. Only the user's own "on" tries that again (see TurnOn), not every settings change.
    private volatile bool _startFailed;
    private bool _shutDown;

    /// <summary>The mode carried out last.</summary>
    public CrashReportingMode Mode => _mode;

    // Only our own field: reading it never loads the library.
    public bool IsRunning => _sdk is not null;

    public bool TakesReports => IsRunning && _sender.IsOpen && CrashReportGate.StartsReporter(_mode);

    // The user chose on: call it before saving that. When the last start failed, the change that follows starts the reporter again,
    // although on was asked for before.
    public void TurnOn()
    {
        lock (_chainGate)
            if (_startFailed && _asked == CrashReportingMode.Always) _asked = null;
    }

    // Starting and stopping takes time, so it runs on a worker. Calls run one after the other in the order made, so the last mode
    // wins. Only the sending stops at once, on the caller's thread. The task ends when this and every earlier change is carried out.
    public Task ApplyInBackground(CrashReportingMode mode)
    {
        lock (_chainGate)
        {
            if (_asked == mode) return _chain;
            _asked = mode;
            var ask = _sender.Ask(CrashReportGate.StartsReporter(mode));
            return _chain = _chain.ContinueWith(_ =>
            {
                try { ApplyNow(mode, ask); }
                catch (Exception ex) when (ex is not OutOfMemoryException) { log("crash reporting change failed: " + ex.GetType().Name); }
            }, TaskScheduler.Default);
        }
    }

    public void Apply(CrashReportingMode mode)
    {
        int ask;
        lock (_chainGate)
        {
            _asked = mode;
            ask = _sender.Ask(CrashReportGate.StartsReporter(mode));
        }
        ApplyNow(mode, ask);
    }

    private void ApplyNow(CrashReportingMode mode, int ask)
    {
        lock (_gate)
        {
            if (_shutDown) return;
            // A reporter whose gate was closed never sends again, so it is not kept.
            if (_sdk is not null && _mode == mode && _sender.IsOpen) return;
            _mode = mode;
            _startFailed = false;
            StopSdk();

            if (!CrashReportGate.StartsReporter(mode))
            {
                drop();
                return;
            }

            beforeStart();
            // The gate is in place before the start, which can already send. None when reports were switched off meanwhile.
            if (_sender.Open(ask) is not { } gate) return;
            _startFailed = true; // until it has started, whatever goes wrong
            try
            {
                _sdk = start(gate);
                _startFailed = false;
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IOException or UnauthorizedAccessException)
            {
                log("crash reporting failed to start: " + ex.GetType().Name);
            }
        }
    }

    // With reports on, the gate stays open and the reporter still gets its moment to send what waits.
    public void Shutdown()
    {
        bool off;
        lock (_chainGate) off = _asked == CrashReportingMode.Never;
        lock (_gate)
        {
            _shutDown = true;
            StopSdk();
            // Switched off just before the exit: the worker had no turn yet, and nothing may wait for the next start.
            if (off && _mode != CrashReportingMode.Never) drop();
        }
    }

    // Under _gate. Without a closed gate the reporter first sends its queue, for up to its ShutdownTimeout.
    private void StopSdk()
    {
        var sdk = _sdk;
        _sdk = null;
        try { sdk?.Dispose(); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { log("crash reporting shutdown failed: " + ex.GetType().Name); }
    }
}
