using CrashPrivacy;

namespace DeskPal;

/// <summary>
/// Keeps the <see cref="CrashSendGate"/> of the running crash reporter, so sending can be stopped at once from any thread while the
/// reporter itself is started and stopped elsewhere. Never loads the crash-report library, and free of the app, so tests use it directly.
/// </summary>
internal sealed class CrashSendSwitch
{
    // Held for a few assignments only: nobody ever waits here for a start, a stop or a request.
    private readonly object _sync = new();
    private CrashSendGate? _gate;
    private int _lastAsk;

    /// <summary>True while there is a gate that lets reports through.</summary>
    public bool IsOpen { get { lock (_sync) return _gate is not null; } }

    /// <summary>Notes what is wanted from now on; off closes the current gate before this returns. The number goes to <see cref="Open"/>.</summary>
    public int Ask(bool on)
    {
        lock (_sync)
        {
            if (!on)
            {
                _gate?.Close();
                _gate = null;
            }
            return ++_lastAsk;
        }
    }

    /// <summary>A new gate for the reporter that is about to start; null when something else was asked for since.</summary>
    public CrashSendGate? Open(int ask)
    {
        lock (_sync) return ask == _lastAsk ? (_gate = new CrashSendGate()) : null;
    }
}
