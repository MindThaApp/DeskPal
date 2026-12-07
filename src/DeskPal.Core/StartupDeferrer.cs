namespace DeskPal.Core;

/// <summary>
/// Queues non-critical startup work until after the first frame has painted (or tray-only launch settles),
/// and cancels pending or in-flight work cleanly when disposed on shutdown.
/// </summary>
public sealed class StartupDeferrer : IDisposable
{
    private readonly Action<Exception>? _onError;
    private readonly object _gate = new();
    private readonly List<Func<CancellationToken, Task>> _pending = [];
    private readonly CancellationTokenSource _cts = new();
    private readonly CancellationToken _token;
    private TaskCompletionSource _idleTcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool _painted;
    private bool _disposed;
    private int _runningCount;

    public StartupDeferrer(Action<Exception>? onError = null)
    {
        _onError = onError;
        _token = _cts.Token;
    }

    public bool HasPainted
    {
        get { lock (_gate) return _painted; }
    }

    public bool IsDisposed
    {
        get { lock (_gate) return _disposed; }
    }

    public int PendingCount
    {
        get { lock (_gate) return _pending.Count; }
    }

    public CancellationToken Token => _token;

    /// <summary>Schedules synchronous work to run after first paint.</summary>
    public void Schedule(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        Schedule(_ =>
        {
            action();
            return Task.CompletedTask;
        });
    }

    /// <summary>Schedules async work to run after first paint. Ignored if already disposed.</summary>
    public void Schedule(Func<CancellationToken, Task> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        CancellationToken token;
        lock (_gate)
        {
            if (_disposed) return;
            if (!_painted)
            {
                _pending.Add(work);
                return;
            }
            if (_runningCount == 0 && _idleTcs.Task.IsCompleted)
                _idleTcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
            _runningCount++;
            token = _cts.Token;
        }
        _ = ExecuteAsync(work, token);
    }

    /// <summary>Marks first paint complete and starts all queued startup tasks. Idempotent.</summary>
    public void MarkFirstPaint()
    {
        List<Func<CancellationToken, Task>>? toRun = null;
        CancellationToken token;
        lock (_gate)
        {
            if (_disposed || _painted) return;
            _painted = true;
            if (_pending.Count == 0)
            {
                _idleTcs.TrySetResult();
                return;
            }
            toRun = [.. _pending];
            _pending.Clear();
            _runningCount += toRun.Count;
            token = _cts.Token;
        }
        foreach (var work in toRun)
            _ = ExecuteAsync(work, token);
    }

    /// <summary>Completes once first paint has occurred and all scheduled tasks have finished or been cancelled.</summary>
    public Task WaitForIdleAsync()
    {
        lock (_gate) return _idleTcs.Task;
    }

    private async Task ExecuteAsync(Func<CancellationToken, Task> work, CancellationToken token)
    {
        try
        {
            if (!token.IsCancellationRequested)
                await work(token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _onError?.Invoke(ex);
        }
        finally
        {
            lock (_gate)
            {
                _runningCount--;
                if (_runningCount == 0)
                    _idleTcs.TrySetResult();
            }
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            _pending.Clear();
            _cts.Cancel();
            if (_runningCount == 0)
                _idleTcs.TrySetResult();
        }
        _cts.Dispose();
    }
}
