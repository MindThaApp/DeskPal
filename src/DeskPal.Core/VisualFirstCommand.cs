namespace DeskPal.Core;

public enum VisualFirstState
{
    Idle,
    Running,
}

public enum VisualFirstOutcome
{
    None,
    Succeeded,
    RolledBack,
    Cancelled,
    Busy,
}

public readonly record struct VisualFirstResult(VisualFirstOutcome Outcome, Exception? Error = null)
{
    public bool Succeeded => Outcome == VisualFirstOutcome.Succeeded;
    public bool RolledBack => Outcome is VisualFirstOutcome.RolledBack or VisualFirstOutcome.Cancelled;
    public bool WasBusy => Outcome == VisualFirstOutcome.Busy;
}

/// <summary>
/// Runs a user command with immediate visual feedback before heavy async work,
/// and guarantees honest rollback if the work fails or is cancelled.
/// </summary>
public sealed class VisualFirstCommand
{
    public VisualFirstState State { get; private set; } = VisualFirstState.Idle;
    public bool IsRunning => State == VisualFirstState.Running;
    public VisualFirstOutcome LastOutcome { get; private set; } = VisualFirstOutcome.None;
    public Exception? LastError { get; private set; }

    public event Action<VisualFirstState>? StateChanged;

    public Task<VisualFirstResult> RunAsync(
        Action applyVisual,
        Func<CancellationToken, Task<bool>> work,
        Action<Exception?> rollback,
        Func<Task>? yieldFrame = null,
        Action? onSuccess = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(applyVisual);
        ArgumentNullException.ThrowIfNull(work);
        ArgumentNullException.ThrowIfNull(rollback);

        return RunAsync(
            captureSnapshot: static () => 0,
            applyVisual: applyVisual,
            work: work,
            rollback: (_, error) => rollback(error),
            yieldFrame: yieldFrame,
            onSuccess: onSuccess,
            cancellationToken: cancellationToken);
    }

    public async Task<VisualFirstResult> RunAsync<TState>(
        Func<TState> captureSnapshot,
        Action applyVisual,
        Func<CancellationToken, Task<bool>> work,
        Action<TState, Exception?> rollback,
        Func<Task>? yieldFrame = null,
        Action? onSuccess = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(captureSnapshot);
        ArgumentNullException.ThrowIfNull(applyVisual);
        ArgumentNullException.ThrowIfNull(work);
        ArgumentNullException.ThrowIfNull(rollback);

        if (IsRunning)
            return new VisualFirstResult(VisualFirstOutcome.Busy);

        SetState(VisualFirstState.Running);
        LastError = null;

        TState snapshot = default!;
        bool visualApplied = false;
        try
        {
            snapshot = captureSnapshot();
            applyVisual();
            visualApplied = true;

            if (yieldFrame is not null)
                await yieldFrame();

            var ok = await work(cancellationToken);
            if (ok)
            {
                LastOutcome = VisualFirstOutcome.Succeeded;
                onSuccess?.Invoke();
                return new VisualFirstResult(VisualFirstOutcome.Succeeded);
            }

            rollback(snapshot, null);
            LastOutcome = VisualFirstOutcome.RolledBack;
            return new VisualFirstResult(VisualFirstOutcome.RolledBack);
        }
        catch (OperationCanceledException ex)
        {
            if (visualApplied)
                rollback(snapshot, ex);
            LastError = ex;
            LastOutcome = VisualFirstOutcome.Cancelled;
            return new VisualFirstResult(VisualFirstOutcome.Cancelled, ex);
        }
        catch (Exception ex)
        {
            if (visualApplied)
                rollback(snapshot, ex);
            LastError = ex;
            LastOutcome = VisualFirstOutcome.RolledBack;
            return new VisualFirstResult(VisualFirstOutcome.RolledBack, ex);
        }
        finally
        {
            SetState(VisualFirstState.Idle);
        }
    }

    private void SetState(VisualFirstState next)
    {
        if (State == next) return;
        State = next;
        StateChanged?.Invoke(next);
    }
}
