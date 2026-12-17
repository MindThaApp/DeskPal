using DeskPal.Core;

namespace DeskPal.Core.Tests;

public sealed class NudgeCardStateTests
{
    private static NudgeCardInput MakeInput(
        bool hasNudge = true,
        bool isCelebrating = false,
        bool isExpiring = false,
        int timedSeconds = 0,
        bool engaged = false,
        long remainingExerciseMs = 0,
        bool isHovered = false,
        bool isBloopBusy = false,
        double autoHideFraction = 1.0,
        string? hintText = "Take a short break.") =>
        new(
            HasNudge: hasNudge,
            IsCelebrating: isCelebrating,
            IsExpiring: isExpiring,
            TimedSeconds: timedSeconds,
            Engaged: engaged,
            RemainingExerciseMs: remainingExerciseMs,
            IsHovered: isHovered,
            IsBloopBusy: isBloopBusy,
            AutoHideFraction: autoHideFraction,
            HintText: hintText);

    [Fact]
    public void Evaluate_ThrowsOnNullInput()
    {
        Assert.Throws<ArgumentNullException>(() => NudgeCardState.Evaluate(null!));
    }

    [Fact]
    public void Hidden_HidesAllControlsAndHasNoPrimaryAction()
    {
        var state = NudgeCardState.Evaluate(MakeInput(hasNudge: false));

        Assert.Equal(NudgeCardStatusKind.Hidden, state.Kind);
        Assert.Equal("NudgeCard_Status_Hidden", state.StatusKey);
        Assert.Equal(NudgeCardPrimaryAction.None, state.PrimaryAction);
        Assert.False(state.ShowHint);
        Assert.False(state.ShowCountdown);
        Assert.False(state.ShowHideLine);
        Assert.Equal(NudgeCardControlState.Hidden, state.DoneButton);
        Assert.Equal(NudgeCardControlState.Hidden, state.SnoozeButton);
        Assert.Equal(NudgeCardControlState.Hidden, state.MoreButton);
        Assert.Equal(NudgeCardControlState.Hidden, state.SkipItem);
    }

    [Fact]
    public void Celebrating_DisablesAllButtonsWithReasonAndHidesHideLine()
    {
        var state = NudgeCardState.Evaluate(MakeInput(hasNudge: false, isCelebrating: true));

        Assert.Equal(NudgeCardStatusKind.Celebrating, state.Kind);
        Assert.Equal("NudgeCard_Status_Celebrating", state.StatusKey);
        Assert.Equal(NudgeCardPrimaryAction.None, state.PrimaryAction);
        Assert.False(state.ShowCountdown);
        Assert.False(state.ShowHideLine);
        Assert.Equal(1.0, state.CompletionShare);

        Assert.True(state.DoneButton.Visible);
        Assert.False(state.DoneButton.Enabled);
        Assert.False(state.DoneButton.IsPrimary);
        Assert.Equal("NudgeCard_Disabled_Celebrating", state.DoneButton.DisabledReasonKey);

        Assert.True(state.SnoozeButton.Visible);
        Assert.False(state.SnoozeButton.Enabled);
        Assert.Equal("NudgeCard_Disabled_Celebrating", state.SnoozeButton.DisabledReasonKey);

        Assert.True(state.MoreButton.Visible);
        Assert.False(state.MoreButton.Enabled);
        Assert.Equal("NudgeCard_Disabled_Celebrating", state.MoreButton.DisabledReasonKey);

        Assert.False(state.SkipItem.Visible);
        Assert.False(state.SkipItem.Enabled);
    }

    [Fact]
    public void Expiring_DisablesAllButtonsWithReasonAndHidesHideLine()
    {
        var state = NudgeCardState.Evaluate(MakeInput(hasNudge: true, isExpiring: true));

        Assert.Equal(NudgeCardStatusKind.Expiring, state.Kind);
        Assert.Equal("NudgeCard_Status_Expiring", state.StatusKey);
        Assert.Equal(NudgeCardPrimaryAction.None, state.PrimaryAction);
        Assert.False(state.ShowCountdown);
        Assert.False(state.ShowHideLine);
        Assert.Equal(0.0, state.CompletionShare);

        Assert.True(state.DoneButton.Visible);
        Assert.False(state.DoneButton.Enabled);
        Assert.Equal("NudgeCard_Disabled_Expiring", state.DoneButton.DisabledReasonKey);
        Assert.Equal("NudgeCard_Disabled_Expiring", state.SnoozeButton.DisabledReasonKey);
        Assert.Equal("NudgeCard_Disabled_Expiring", state.MoreButton.DisabledReasonKey);
    }

    [Fact]
    public void Celebrating_TakesPrecedenceOverExpiringAndActive()
    {
        var state = NudgeCardState.Evaluate(MakeInput(hasNudge: true, isCelebrating: true, isExpiring: true, timedSeconds: 20));

        Assert.Equal(NudgeCardStatusKind.Celebrating, state.Kind);
    }

    [Fact]
    public void UntimedActive_EnablesAllControlsWithDonePrimaryAndFullShare()
    {
        var state = NudgeCardState.Evaluate(MakeInput(timedSeconds: 0, autoHideFraction: 0.75));

        Assert.Equal(NudgeCardStatusKind.UntimedActive, state.Kind);
        Assert.Equal("NudgeCard_Status_Active", state.StatusKey);
        Assert.Equal(NudgeCardPrimaryAction.Done, state.PrimaryAction);
        Assert.True(state.ShowHint);
        Assert.False(state.ShowCountdown);
        Assert.Null(state.BonusHintKey);
        Assert.Equal(1.0, state.CompletionShare);
        Assert.True(state.ShowHideLine);
        Assert.False(state.AutoHidePaused);
        Assert.Equal(NudgeCardState.ActiveHideLineOpacity, state.HideLineOpacity);
        Assert.Equal(0.75, state.HideLineScale);

        Assert.True(state.DoneButton.Enabled);
        Assert.True(state.DoneButton.IsPrimary);
        Assert.True(state.SnoozeButton.Enabled);
        Assert.False(state.SnoozeButton.IsPrimary);
        Assert.True(state.MoreButton.Enabled);
        Assert.True(state.SkipItem.Enabled);
    }

    [Fact]
    public void TimedReady_ShowsFullCountdownAndZeroShareUntilEngaged()
    {
        var state = NudgeCardState.Evaluate(MakeInput(timedSeconds: 30, engaged: false, remainingExerciseMs: 30_000));

        Assert.Equal(NudgeCardStatusKind.TimedReady, state.Kind);
        Assert.Equal("NudgeCard_Status_TimedReady", state.StatusKey);
        Assert.Equal(NudgeCardPrimaryAction.Done, state.PrimaryAction);
        Assert.True(state.ShowCountdown);
        Assert.Equal(30, state.CountdownRemainingSeconds);
        Assert.Equal(0.0, state.CountdownProgress);
        Assert.Equal("Nudge_BonusHint", state.BonusHintKey);
        Assert.Equal(0.0, state.CompletionShare);
    }

    [Fact]
    public void TimedInProgress_ComputesRemainingSecondsProgressAndShare()
    {
        var state = NudgeCardState.Evaluate(MakeInput(timedSeconds: 20, engaged: true, remainingExerciseMs: 5_100));

        Assert.Equal(NudgeCardStatusKind.TimedInProgress, state.Kind);
        Assert.Equal("NudgeCard_Status_TimedInProgress", state.StatusKey);
        Assert.Equal(NudgeCardPrimaryAction.Done, state.PrimaryAction);
        Assert.True(state.ShowCountdown);
        Assert.Equal(6, state.CountdownRemainingSeconds);
        Assert.Equal(0.745, state.CompletionShare, precision: 6);
        Assert.Equal(74.5, state.CountdownProgress, precision: 6);
        Assert.Equal("Nudge_BonusHint", state.BonusHintKey);
    }

    [Fact]
    public void TimedBonusEarned_ShowsDoneBonusAndFullProgressWhenZeroOrNegativeMsLeft()
    {
        var state = NudgeCardState.Evaluate(MakeInput(timedSeconds: 20, engaged: true, remainingExerciseMs: -250));

        Assert.Equal(NudgeCardStatusKind.TimedBonusEarned, state.Kind);
        Assert.Equal("NudgeCard_Status_TimedBonusEarned", state.StatusKey);
        Assert.Equal(NudgeCardPrimaryAction.Done, state.PrimaryAction);
        Assert.True(state.ShowCountdown);
        Assert.Equal(0, state.CountdownRemainingSeconds);
        Assert.Equal(100.0, state.CountdownProgress);
        Assert.Equal(1.0, state.CompletionShare);
        Assert.Equal("Nudge_BonusDone", state.BonusHintKey);
    }

    [Theory]
    [InlineData(true, false, true, NudgeCardState.PausedHideLineOpacity)]
    [InlineData(false, true, true, NudgeCardState.PausedHideLineOpacity)]
    [InlineData(true, true, true, NudgeCardState.PausedHideLineOpacity)]
    [InlineData(false, false, false, NudgeCardState.ActiveHideLineOpacity)]
    public void AutoHidePaused_FollowsHoverOrBloopBusy(bool hovered, bool bloopBusy, bool expectedPaused, double expectedOpacity)
    {
        var state = NudgeCardState.Evaluate(MakeInput(isHovered: hovered, isBloopBusy: bloopBusy));

        Assert.Equal(expectedPaused, state.AutoHidePaused);
        Assert.Equal(expectedOpacity, state.HideLineOpacity);
    }

    [Theory]
    [InlineData(-0.5, 0.0)]
    [InlineData(0.0, 0.0)]
    [InlineData(0.42, 0.42)]
    [InlineData(1.5, 1.0)]
    [InlineData(double.NaN, 0.0)]
    [InlineData(double.PositiveInfinity, 0.0)]
    public void HideLineScale_IsClampedToUnitRange(double fraction, double expected)
    {
        var state = NudgeCardState.Evaluate(MakeInput(autoHideFraction: fraction));

        Assert.Equal(expected, state.HideLineScale);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData("Roll your shoulders.", true)]
    public void ShowHint_ReflectsNonEmptyHintText(string? hint, bool expected)
    {
        var state = NudgeCardState.Evaluate(MakeInput(hintText: hint));

        Assert.Equal(expected, state.ShowHint);
    }

    [Fact]
    public void AllStates_HaveDistinctStatusKeysAndConsistentControlInvariants()
    {
        var states = new[]
        {
            NudgeCardState.Evaluate(MakeInput(hasNudge: false)),
            NudgeCardState.Evaluate(MakeInput(isCelebrating: true)),
            NudgeCardState.Evaluate(MakeInput(isExpiring: true)),
            NudgeCardState.Evaluate(MakeInput(timedSeconds: 0)),
            NudgeCardState.Evaluate(MakeInput(timedSeconds: 20, engaged: false)),
            NudgeCardState.Evaluate(MakeInput(timedSeconds: 20, engaged: true, remainingExerciseMs: 10_000)),
            NudgeCardState.Evaluate(MakeInput(timedSeconds: 20, engaged: true, remainingExerciseMs: 0)),
        };

        var kinds = states.Select(s => s.Kind).ToHashSet();
        Assert.Equal(Enum.GetValues<NudgeCardStatusKind>().Length, kinds.Count);

        var statusKeys = states.Select(s => s.StatusKey).ToHashSet();
        Assert.Equal(states.Length, statusKeys.Count);

        foreach (var state in states)
        {
            var controls = new[] { state.DoneButton, state.SnoozeButton, state.MoreButton, state.SkipItem };
            foreach (var control in controls)
            {
                if (control.Visible && !control.Enabled)
                    Assert.False(string.IsNullOrWhiteSpace(control.DisabledReasonKey));
                if (control.Enabled)
                    Assert.Null(control.DisabledReasonKey);
            }

            var primaryCount = controls.Count(c => c.IsPrimary);
            Assert.Equal(state.PrimaryAction == NudgeCardPrimaryAction.None ? 0 : 1, primaryCount);
        }
    }
}
