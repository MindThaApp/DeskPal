using DeskPal.Core;

namespace DeskPal.Core.Tests;

public sealed class TodayPageStateTests
{
    private static readonly DateTimeOffset SampleTime = new(2026, 12, 17, 10, 30, 0, TimeSpan.Zero);

    [Fact]
    public void ManualHold_ShowsResumeOnly_AndDistinctStatus()
    {
        var state = TodayPageState.Evaluate(new TodayPageInput(
            NextDue: (NudgeKind.Stretch, SampleTime),
            HasManualHold: true,
            HasFocusHold: false,
            HoldReasons: ["Paused"],
            StretchesToday: 2,
            EyeBreaksToday: 1,
            WalksToday: 0));

        Assert.Equal(TodayNextUpKind.ManualHold, state.Kind);
        Assert.Equal("Today_Status_Paused", state.StatusKey);
        Assert.True(state.ShowHoldReasons);
        Assert.Equal(TodayPrimaryAction.Resume, state.PrimaryAction);
        Assert.True(state.ResumeButton.Visible && state.ResumeButton.Enabled && state.ResumeButton.IsPrimary);
        Assert.False(state.EndFocusButton.Visible);
        Assert.False(state.OpenSettingsButton.Visible);
        Assert.True(state.ShowActionsBar);
        Assert.False(state.ShowEmptyState);
        Assert.False(state.EmptyStretchButton.Visible);
    }

    [Fact]
    public void FocusHold_ShowsEndFocusOnly_AndDistinctStatus()
    {
        var state = TodayPageState.Evaluate(new TodayPageInput(
            NextDue: (NudgeKind.Eyes, SampleTime),
            HasManualHold: false,
            HasFocusHold: true,
            HoldReasons: ["Focus"],
            StretchesToday: 1,
            EyeBreaksToday: 0,
            WalksToday: 0));

        Assert.Equal(TodayNextUpKind.FocusHold, state.Kind);
        Assert.Equal("Today_Status_Focus", state.StatusKey);
        Assert.True(state.ShowHoldReasons);
        Assert.Equal(TodayPrimaryAction.EndFocus, state.PrimaryAction);
        Assert.False(state.ResumeButton.Visible);
        Assert.True(state.EndFocusButton.Visible && state.EndFocusButton.Enabled && state.EndFocusButton.IsPrimary);
        Assert.False(state.OpenSettingsButton.Visible);
        Assert.True(state.ShowActionsBar);
    }

    [Fact]
    public void ExternalHold_HidesManualRecoveryActions()
    {
        var state = TodayPageState.Evaluate(new TodayPageInput(
            NextDue: (NudgeKind.Walk, SampleTime),
            HasManualHold: false,
            HasFocusHold: false,
            HoldReasons: ["In a call"],
            StretchesToday: 1,
            EyeBreaksToday: 1,
            WalksToday: 1));

        Assert.Equal(TodayNextUpKind.ExternalHold, state.Kind);
        Assert.Equal("Today_Status_ExternalHold", state.StatusKey);
        Assert.True(state.ShowHoldReasons);
        Assert.Equal(TodayPrimaryAction.None, state.PrimaryAction);
        Assert.False(state.ResumeButton.Visible);
        Assert.False(state.EndFocusButton.Visible);
        Assert.False(state.OpenSettingsButton.Visible);
        Assert.False(state.ShowActionsBar);
    }

    [Fact]
    public void NoNudgesScheduled_ShowsOpenSettings()
    {
        var state = TodayPageState.Evaluate(new TodayPageInput(
            NextDue: null,
            HasManualHold: false,
            HasFocusHold: false,
            HoldReasons: [],
            StretchesToday: 1,
            EyeBreaksToday: 0,
            WalksToday: 0));

        Assert.Equal(TodayNextUpKind.NoNudgesScheduled, state.Kind);
        Assert.Equal("Today_Status_NoNudges", state.StatusKey);
        Assert.False(state.ShowHoldReasons);
        Assert.Equal(TodayPrimaryAction.OpenSettings, state.PrimaryAction);
        Assert.False(state.ResumeButton.Visible);
        Assert.False(state.EndFocusButton.Visible);
        Assert.True(state.OpenSettingsButton.Visible && state.OpenSettingsButton.Enabled && state.OpenSettingsButton.IsPrimary);
        Assert.True(state.ShowActionsBar);
    }

    [Fact]
    public void Scheduled_ShowsActiveStatus_WithNoRecoveryActions()
    {
        var state = TodayPageState.Evaluate(new TodayPageInput(
            NextDue: (NudgeKind.Stretch, SampleTime),
            HasManualHold: false,
            HasFocusHold: false,
            HoldReasons: [],
            StretchesToday: 3,
            EyeBreaksToday: 2,
            WalksToday: 1));

        Assert.Equal(TodayNextUpKind.Scheduled, state.Kind);
        Assert.Equal("Today_Status_Scheduled", state.StatusKey);
        Assert.False(state.ShowHoldReasons);
        Assert.Equal(TodayPrimaryAction.None, state.PrimaryAction);
        Assert.False(state.ResumeButton.Visible);
        Assert.False(state.EndFocusButton.Visible);
        Assert.False(state.OpenSettingsButton.Visible);
        Assert.False(state.ShowActionsBar);
        Assert.False(state.ShowEmptyState);
    }

    [Fact]
    public void EmptyDay_KeepsAtMostOnePrimaryAccentButton()
    {
        var inputs = new[]
        {
            new TodayPageInput((NudgeKind.Stretch, SampleTime), true, false, ["Paused"], 0, 0, 0),
            new TodayPageInput((NudgeKind.Stretch, SampleTime), false, true, ["Focus"], 0, 0, 0),
            new TodayPageInput((NudgeKind.Stretch, SampleTime), false, false, ["Call"], 0, 0, 0),
            new TodayPageInput(null, false, false, [], 0, 0, 0),
            new TodayPageInput((NudgeKind.Stretch, SampleTime), false, false, [], 0, 0, 0),
        };

        foreach (var input in inputs)
        {
            var state = TodayPageState.Evaluate(input);
            Assert.True(state.ShowEmptyState);
            Assert.True(state.EmptyStretchButton.Visible && state.EmptyStretchButton.IsPrimary);

            var primaryCount = new[]
            {
                state.ResumeButton,
                state.EndFocusButton,
                state.OpenSettingsButton,
                state.EmptyStretchButton,
            }.Count(c => c.Visible && c.IsPrimary);

            Assert.Equal(1, primaryCount);
        }
    }

    [Fact]
    public void EveryStateHasUniqueStatusKey()
    {
        var states = new[]
        {
            TodayPageState.Evaluate(new TodayPageInput((NudgeKind.Stretch, SampleTime), true, false, ["Paused"], 1, 0, 0)),
            TodayPageState.Evaluate(new TodayPageInput((NudgeKind.Stretch, SampleTime), false, true, ["Focus"], 1, 0, 0)),
            TodayPageState.Evaluate(new TodayPageInput((NudgeKind.Stretch, SampleTime), false, false, ["Call"], 1, 0, 0)),
            TodayPageState.Evaluate(new TodayPageInput(null, false, false, [], 1, 0, 0)),
            TodayPageState.Evaluate(new TodayPageInput((NudgeKind.Stretch, SampleTime), false, false, [], 1, 0, 0)),
        };

        Assert.Equal(5, states.Select(s => s.Kind).Distinct().Count());
        Assert.Equal(5, states.Select(s => s.StatusKey).Distinct().Count());
    }

    [Fact]
    public void ManualHold_TakesPrecedenceOverFocusAndExternalHolds()
    {
        var state = TodayPageState.Evaluate(new TodayPageInput(
            NextDue: null,
            HasManualHold: true,
            HasFocusHold: true,
            HoldReasons: ["Paused", "Focus", "Call"],
            StretchesToday: 1,
            EyeBreaksToday: 0,
            WalksToday: 0));

        Assert.Equal(TodayNextUpKind.ManualHold, state.Kind);
        Assert.Equal(TodayPrimaryAction.Resume, state.PrimaryAction);
    }
}
