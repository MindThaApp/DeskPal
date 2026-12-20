namespace DeskPal.Core;

/// <summary>
/// Bounded exponential retry settings for creating the shell tray icon when Explorer is not ready yet.
/// </summary>
public sealed class TrayCreationOptions
{
    public int MaxAttempts { get; }
    public TimeSpan InitialDelay { get; }
    public TimeSpan MaxDelay { get; }

    /// <summary>
    /// When set, the coordinator keeps trying quietly at this interval after the bounded attempts are used up
    /// (the taskbar may simply not exist yet, e.g. on a desktop with no shell). Null: give up after the bounded attempts.
    /// </summary>
    public TimeSpan? SlowRetryInterval { get; }

    public TrayCreationOptions(int maxAttempts = 6, TimeSpan? initialDelay = null, TimeSpan? maxDelay = null, TimeSpan? slowRetryInterval = null)
    {
        if (slowRetryInterval is { } slow && slow <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(slowRetryInterval));
        SlowRetryInterval = slowRetryInterval;
        if (maxAttempts < 1) throw new ArgumentOutOfRangeException(nameof(maxAttempts));
        var init = initialDelay ?? TimeSpan.FromMilliseconds(250);
        var max = maxDelay ?? TimeSpan.FromSeconds(4);
        if (init < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(initialDelay));
        if (max < init) throw new ArgumentOutOfRangeException(nameof(maxDelay));
        MaxAttempts = maxAttempts;
        InitialDelay = init;
        MaxDelay = max;
    }

    public TimeSpan DelayForRetry(int retryIndex)
    {
        if (retryIndex < 0) throw new ArgumentOutOfRangeException(nameof(retryIndex));
        var factor = 1L << Math.Min(retryIndex, 30);
        var ms = Math.Min(MaxDelay.TotalMilliseconds, InitialDelay.TotalMilliseconds * factor);
        return TimeSpan.FromMilliseconds(ms);
    }
}

/// <summary>
/// Coordinates non-blocking bounded retries for creating the system tray icon without crashing app startup.
/// </summary>
public sealed class TrayCreateCoordinator<TTray> where TTray : class
{
    private readonly Func<int, TTray> _createAttempt;
    private readonly Action<TTray> _onSuccess;
    private readonly Action<TimeSpan, Action> _scheduleRetry;
    private readonly Action<Exception, int>? _onAttemptFailed;
    private readonly Action<Exception, int>? _onExhausted;
    private readonly TrayCreationOptions _options;
    private bool _started;
    private bool _cancelled;

    public TrayCreateCoordinator(
        Func<int, TTray> createAttempt,
        Action<TTray> onSuccess,
        Action<TimeSpan, Action> scheduleRetry,
        Action<Exception, int>? onAttemptFailed = null,
        Action<Exception, int>? onExhausted = null,
        TrayCreationOptions? options = null)
    {
        _createAttempt = createAttempt ?? throw new ArgumentNullException(nameof(createAttempt));
        _onSuccess = onSuccess ?? throw new ArgumentNullException(nameof(onSuccess));
        _scheduleRetry = scheduleRetry ?? throw new ArgumentNullException(nameof(scheduleRetry));
        _onAttemptFailed = onAttemptFailed;
        _onExhausted = onExhausted;
        _options = options ?? new TrayCreationOptions();
    }

    public bool IsPending { get; private set; }
    public bool IsCreated { get; private set; }
    public bool IsExhausted { get; private set; }
    public int Attempts { get; private set; }

    public void Start()
    {
        if (_started || _cancelled) return;
        _started = true;
        RunAttempt(0);
    }

    public void Cancel()
    {
        _cancelled = true;
        IsPending = false;
    }

    private void RunAttempt(int attempt)
    {
        if (_cancelled || IsCreated || IsExhausted) return;
        Attempts = attempt + 1;
        try
        {
            var tray = _createAttempt(attempt)
                ?? throw new InvalidOperationException("Tray icon factory returned null.");
            if (_cancelled) return;
            IsPending = false;
            IsCreated = true;
            _onSuccess(tray);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException and not AccessViolationException)
        {
            if (_cancelled) return;
            _onAttemptFailed?.Invoke(ex, attempt);
            if (attempt + 1 < _options.MaxAttempts)
            {
                IsPending = true;
                var delay = _options.DelayForRetry(attempt);
                _scheduleRetry(delay, () => RunAttempt(attempt + 1));
            }
            else
            {
                IsPending = false;
                IsExhausted = true;
                _onExhausted?.Invoke(ex, Attempts);
                if (_options.SlowRetryInterval is { } interval && !_cancelled)
                    _scheduleRetry(interval, RunSlowAttempt);
            }
        }
    }

    /// <summary>One quiet attempt after the bounded ones are used up. A success clears the exhausted state.</summary>
    private void RunSlowAttempt()
    {
        if (_cancelled || IsCreated) return;
        Attempts++;
        try
        {
            var tray = _createAttempt(Attempts - 1)
                ?? throw new InvalidOperationException("Tray icon factory returned null.");
            if (_cancelled) return;
            IsPending = false;
            IsExhausted = false;
            IsCreated = true;
            _onSuccess(tray);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException and not AccessViolationException)
        {
            if (_cancelled) return;
            _scheduleRetry(_options.SlowRetryInterval!.Value, RunSlowAttempt);
        }
    }
}
