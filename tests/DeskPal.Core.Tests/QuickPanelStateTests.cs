using DeskPal.Core;

namespace DeskPal.Core.Tests;

public sealed class QuickPanelStateTests
{
    private static readonly (NudgeKind Kind, DateTimeOffset At) SampleDue =
        (NudgeKind.Stretch, new DateTimeOffset(2026, 12, 17, 15, 0, 0, TimeSpan.Zero));

    [Fact]
    public void Scheduled_ShowsStretchAsPrimaryAndEnablesPause()
    {
        var state = QuickPanelState.Evaluate(new QuickPanelInput(
            NextDue: SampleDue,
            HasManualHold: false,
            HasFocusHold: false,
            HoldReasons: [],
            SoundSettingAvailable: true,
            SoundsEnabled: true));

        Assert.Equal(QuickPanelStatusKind.Scheduled, state.Kind);
        Assert.Equal("Quick_Status_Scheduled", state.StatusKey);
        Assert.False(state.ShowHoldReasons);
        Assert.Equal(QuickPanelPrimaryAction.StretchNow, state.PrimaryAction);

        Assert.True(state.StretchButton.Visible);
        Assert.True(state.StretchButton.Enabled);
        Assert.True(state.StretchButton.IsPrimary);

        Assert.True(state.EyeBreakButton.Visible);
        Assert.True(state.EyeBreakButton.Enabled);
        Assert.False(state.EyeBreakButton.IsPrimary);

        Assert.True(state.PauseResumeButton.Visible);
        Assert.True(state.PauseResumeButton.Enabled);
        Assert.False(state.PauseResumeButton.IsPrimary);
        Assert.Equal("Common_Pause30", state.PauseResumeButton.LabelKey);
        Assert.Null(state.PauseResumeButton.DisabledReasonKey);

        Assert.True(state.OpenMainLink.Visible);
        Assert.True(state.OpenMainLink.Enabled);
        Assert.False(state.OpenMainLink.IsPrimary);
        Assert.Equal("Quick_OpenMain", state.OpenMainLink.LabelKey);
    }

    [Fact]
    public void ManualHold_ShowsResumeAsPrimaryAndHonorsHoldReasons()
    {
        var state = QuickPanelState.Evaluate(new QuickPanelInput(
            NextDue: SampleDue,
            HasManualHold: true,
            HasFocusHold: true,
            HoldReasons: ["Paused for 30 min"],
            SoundSettingAvailable: false,
            SoundsEnabled: false));

        Assert.Equal(QuickPanelStatusKind.ManualHold, state.Kind);
        Assert.Equal("Quick_Status_Paused", state.StatusKey);
        Assert.True(state.ShowHoldReasons);
        Assert.Equal(QuickPanelPrimaryAction.Resume, state.PrimaryAction);

        Assert.True(state.PauseResumeButton.Visible);
        Assert.True(state.PauseResumeButton.Enabled);
        Assert.True(state.PauseResumeButton.IsPrimary);
        Assert.Equal("Common_Resume", state.PauseResumeButton.LabelKey);

        Assert.False(state.StretchButton.IsPrimary);
        Assert.False(state.OpenMainLink.IsPrimary);
    }

    [Fact]
    public void ManualHold_WithoutHoldReasons_HidesHoldReasonsLine()
    {
        var state = QuickPanelState.Evaluate(new QuickPanelInput(
            NextDue: null,
            HasManualHold: true,
            HasFocusHold: false,
            HoldReasons: [],
            SoundSettingAvailable: false,
            SoundsEnabled: false));

        Assert.Equal(QuickPanelStatusKind.ManualHold, state.Kind);
        Assert.False(state.ShowHoldReasons);
    }

    [Fact]
    public void FocusHold_ShowsEndFocusAsPrimary()
    {
        var state = QuickPanelState.Evaluate(new QuickPanelInput(
            NextDue: SampleDue,
            HasManualHold: false,
            HasFocusHold: true,
            HoldReasons: ["Focus session"],
            SoundSettingAvailable: true,
            SoundsEnabled: false));

        Assert.Equal(QuickPanelStatusKind.FocusHold, state.Kind);
        Assert.Equal("Quick_Status_Focus", state.StatusKey);
        Assert.True(state.ShowHoldReasons);
        Assert.Equal(QuickPanelPrimaryAction.EndFocus, state.PrimaryAction);

        Assert.True(state.PauseResumeButton.Visible);
        Assert.True(state.PauseResumeButton.Enabled);
        Assert.True(state.PauseResumeButton.IsPrimary);
        Assert.Equal("Quick_EndFocus", state.PauseResumeButton.LabelKey);
        Assert.False(state.StretchButton.IsPrimary);
    }

    [Fact]
    public void ExternalHold_ShowsHoldReasonsAndKeepsStretchPrimary()
    {
        var state = QuickPanelState.Evaluate(new QuickPanelInput(
            NextDue: null,
            HasManualHold: false,
            HasFocusHold: false,
            HoldReasons: ["In a call"],
            SoundSettingAvailable: false,
            SoundsEnabled: false));

        Assert.Equal(QuickPanelStatusKind.ExternalHold, state.Kind);
        Assert.Equal("Quick_Status_ExternalHold", state.StatusKey);
        Assert.True(state.ShowHoldReasons);
        Assert.Equal(QuickPanelPrimaryAction.StretchNow, state.PrimaryAction);

        Assert.True(state.StretchButton.IsPrimary);
        Assert.True(state.PauseResumeButton.Enabled);
        Assert.Equal("Common_Pause30", state.PauseResumeButton.LabelKey);
    }

    [Fact]
    public void NoNudgesScheduled_DisablesPauseWithReasonAndPromotesOpenSettings()
    {
        var state = QuickPanelState.Evaluate(new QuickPanelInput(
            NextDue: null,
            HasManualHold: false,
            HasFocusHold: false,
            HoldReasons: [],
            SoundSettingAvailable: false,
            SoundsEnabled: false));

        Assert.Equal(QuickPanelStatusKind.NoNudgesScheduled, state.Kind);
        Assert.Equal("Quick_Status_NoNudges", state.StatusKey);
        Assert.False(state.ShowHoldReasons);
        Assert.Equal(QuickPanelPrimaryAction.OpenSettings, state.PrimaryAction);

        Assert.True(state.PauseResumeButton.Visible);
        Assert.False(state.PauseResumeButton.Enabled);
        Assert.False(state.PauseResumeButton.IsPrimary);
        Assert.Equal("Quick_PauseDisabled_NoNudges", state.PauseResumeButton.DisabledReasonKey);

        Assert.True(state.OpenMainLink.Visible);
        Assert.True(state.OpenMainLink.Enabled);
        Assert.True(state.OpenMainLink.IsPrimary);
        Assert.Equal("Quick_OpenSettings", state.OpenMainLink.LabelKey);

        Assert.True(state.StretchButton.Enabled);
        Assert.False(state.StretchButton.IsPrimary);
    }

    [Fact]
    public void SoundToggle_ReflectsAvailabilityAndEnabledState()
    {
        var hidden = QuickPanelState.Evaluate(new QuickPanelInput(SampleDue, false, false, [], false, true));
        Assert.False(hidden.SoundToggle.Visible);
        Assert.False(hidden.SoundToggle.Enabled);

        var on = QuickPanelState.Evaluate(new QuickPanelInput(SampleDue, false, false, [], true, true));
        Assert.True(on.SoundToggle.Visible);
        Assert.True(on.SoundToggle.Enabled);
        Assert.Equal("Home_SoundsOn", on.SoundToggle.LabelKey);

        var off = QuickPanelState.Evaluate(new QuickPanelInput(SampleDue, false, false, [], true, false));
        Assert.True(off.SoundToggle.Visible);
        Assert.True(off.SoundToggle.Enabled);
        Assert.Equal("Home_SoundsOff", off.SoundToggle.LabelKey);
    }

    [Fact]
    public void EveryState_HasDistinctStatusKeyAndExactlyOnePrimaryControl()
    {
        QuickPanelInput[] inputs =
        [
            new(SampleDue, true, false, ["Paused"], false, false),
            new(SampleDue, false, true, ["Focus"], false, false),
            new(SampleDue, false, false, ["In a call"], false, false),
            new(null, false, false, [], false, false),
            new(SampleDue, false, false, [], false, false),
        ];

        var states = inputs.Select(QuickPanelState.Evaluate).ToArray();

        Assert.Equal(Enum.GetValues<QuickPanelStatusKind>().Length, states.Select(s => s.Kind).Distinct().Count());
        Assert.Equal(states.Length, states.Select(s => s.StatusKey).Distinct().Count());

        foreach (var state in states)
        {
            Assert.False(string.IsNullOrWhiteSpace(state.StatusKey));

            QuickPanelControlState[] controls =
            [
                state.StretchButton,
                state.EyeBreakButton,
                state.PauseResumeButton,
                state.OpenMainLink,
                state.SoundToggle,
            ];

            Assert.Equal(1, controls.Count(c => c.IsPrimary));
            var primary = controls.Single(c => c.IsPrimary);
            Assert.True(primary.Visible);
            Assert.True(primary.Enabled);

            foreach (var control in controls.Where(c => c.Visible && !c.Enabled))
            {
                Assert.False(string.IsNullOrWhiteSpace(control.DisabledReasonKey));
            }
        }
    }

    [Fact]
    public void Evaluate_ThrowsOnNullInput()
    {
        Assert.Throws<ArgumentNullException>(() => QuickPanelState.Evaluate(null!));
    }
}
