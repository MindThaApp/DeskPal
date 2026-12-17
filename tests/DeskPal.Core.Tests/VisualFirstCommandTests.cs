using DeskPal.Core;

namespace DeskPal.Core.Tests;

public sealed class VisualFirstCommandTests
{
    [Fact]
    public async Task RunAsync_AppliesVisualBeforeYieldAndWork_ThenSucceeds()
    {
        var cmd = new VisualFirstCommand();
        var events = new List<string>();
        var states = new List<VisualFirstState>();
        cmd.StateChanged += s => states.Add(s);

        var result = await cmd.RunAsync(
            applyVisual: () => events.Add("visual"),
            yieldFrame: () => { events.Add("yield"); return Task.CompletedTask; },
            work: _ => { events.Add("work"); return Task.FromResult(true); },
            onSuccess: () => events.Add("success"),
            rollback: _ => events.Add("rollback"));

        Assert.True(result.Succeeded);
        Assert.False(result.RolledBack);
        Assert.Equal(VisualFirstState.Idle, cmd.State);
        Assert.Equal(VisualFirstOutcome.Succeeded, cmd.LastOutcome);
        Assert.Null(cmd.LastError);
        Assert.Equal(["visual", "yield", "work", "success"], events);
        Assert.Equal([VisualFirstState.Running, VisualFirstState.Idle], states);
    }

    [Fact]
    public async Task RunAsync_WhenWorkReturnsFalse_RollsBackSnapshotHonestly()
    {
        var cmd = new VisualFirstCommand();
        var currentLabel = "Ready";
        Exception? capturedError = new InvalidOperationException("sentinel");

        var result = await cmd.RunAsync(
            captureSnapshot: () => currentLabel,
            applyVisual: () => currentLabel = "Working...",
            work: _ => Task.FromResult(false),
            rollback: (snapshot, error) =>
            {
                currentLabel = snapshot;
                capturedError = error;
            });

        Assert.False(result.Succeeded);
        Assert.True(result.RolledBack);
        Assert.Equal(VisualFirstOutcome.RolledBack, result.Outcome);
        Assert.Equal("Ready", currentLabel);
        Assert.Null(capturedError);
        Assert.Equal(VisualFirstState.Idle, cmd.State);
    }

    [Fact]
    public async Task RunAsync_WhenWorkThrows_RollsBackCapturesErrorAndRecoversToIdle()
    {
        var cmd = new VisualFirstCommand();
        var value = 10;
        Exception? rolledBackWith = null;

        var result = await cmd.RunAsync(
            captureSnapshot: () => value,
            applyVisual: () => value = 20,
            work: _ => Task.FromException<bool>(new IOException("disk full")),
            rollback: (snapshot, ex) =>
            {
                value = snapshot;
                rolledBackWith = ex;
            });

        Assert.True(result.RolledBack);
        Assert.Equal(VisualFirstOutcome.RolledBack, result.Outcome);
        Assert.IsType<IOException>(result.Error);
        Assert.Same(result.Error, rolledBackWith);
        Assert.Same(result.Error, cmd.LastError);
        Assert.Equal(10, value);
        Assert.Equal(VisualFirstState.Idle, cmd.State);

        // Subsequent invocation works cleanly after recovery.
        var retry = await cmd.RunAsync(
            applyVisual: () => value = 30,
            work: _ => Task.FromResult(true),
            rollback: _ => value = 10);
        Assert.True(retry.Succeeded);
        Assert.Equal(30, value);
    }

    [Fact]
    public async Task RunAsync_WhenCancelled_RollsBackAndReportsCancelled()
    {
        var cmd = new VisualFirstCommand();
        var active = false;
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var result = await cmd.RunAsync(
            captureSnapshot: () => active,
            applyVisual: () => active = true,
            work: ct =>
            {
                ct.ThrowIfCancellationRequested();
                return Task.FromResult(true);
            },
            rollback: (snapshot, _) => active = snapshot,
            cancellationToken: cts.Token);

        Assert.True(result.RolledBack);
        Assert.Equal(VisualFirstOutcome.Cancelled, result.Outcome);
        Assert.IsAssignableFrom<OperationCanceledException>(result.Error);
        Assert.False(active);
        Assert.Equal(VisualFirstState.Idle, cmd.State);
    }

    [Fact]
    public async Task RunAsync_WhileRunning_RejectsReentryAsBusy()
    {
        var cmd = new VisualFirstCommand();
        var gate = new TaskCompletionSource<bool>();
        var secondVisualCalled = false;

        var first = cmd.RunAsync(
            applyVisual: () => { },
            work: _ => gate.Task,
            rollback: _ => { });

        Assert.True(cmd.IsRunning);

        var second = await cmd.RunAsync(
            applyVisual: () => secondVisualCalled = true,
            work: _ => Task.FromResult(true),
            rollback: _ => { });

        Assert.True(second.WasBusy);
        Assert.False(secondVisualCalled);

        gate.SetResult(true);
        var firstResult = await first;
        Assert.True(firstResult.Succeeded);
        Assert.False(cmd.IsRunning);
    }

    [Fact]
    public void UiCommandsAndIconOnlyControls_WireVisualFirstAndTooltips()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "DeskPal.sln")))
            dir = dir.Parent;
        Assert.NotNull(dir);

        var pro = File.ReadAllText(Path.Combine(dir!.FullName, "src", "DeskPal", "ProPage.cs"));
        var settings = File.ReadAllText(Path.Combine(dir.FullName, "src", "DeskPal", "SettingsPage.xaml.cs"));
        var quickPanel = File.ReadAllText(Path.Combine(dir.FullName, "src", "DeskPal", "QuickPanelWindow.xaml.cs"));
        var resw = File.ReadAllText(Path.Combine(dir.FullName, "src", "DeskPal", "Strings", "en-US", "Resources.resw"));

        Assert.Contains("VisualFirstCommand", pro, StringComparison.Ordinal);
        Assert.Contains("yieldFrame:", pro, StringComparison.Ordinal);
        Assert.Contains("VisualFirstCommand", settings, StringComparison.Ordinal);
        Assert.Contains("yieldFrame:", settings, StringComparison.Ordinal);

        Assert.Contains("Tip(ColumnsFewer, fewerCols, fewerCols)", quickPanel, StringComparison.Ordinal);
        Assert.Contains("Tip(ColumnsMore, moreCols, moreCols)", quickPanel, StringComparison.Ordinal);
        Assert.Contains("Tip(RowsFewer, fewerRows, fewerRows)", quickPanel, StringComparison.Ordinal);
        Assert.Contains("Tip(RowsMore, moreRows, moreRows)", quickPanel, StringComparison.Ordinal);
        Assert.Contains("ToolTipService.SetToolTip(SoundButton", quickPanel, StringComparison.Ordinal);
        Assert.Contains("Nudge_More.ToolTipService.ToolTip", resw, StringComparison.Ordinal);
    }
}
