using DeskPal.Core;

namespace DeskPal.Core.Tests;

public sealed class TrayMenuStateTests
{
    private static readonly (NudgeKind Kind, DateTimeOffset At) SampleDue =
        (NudgeKind.Stretch, new DateTimeOffset(2026, 12, 17, 15, 0, 0, TimeSpan.Zero));

    [Fact]
    public void Scheduled_ShowsOpenMainAsPrimaryAndHidesResume()
    {
        var state = TrayMenuState.Evaluate(new TrayMenuInput(
            NextDue: SampleDue,
            HasManualHold: false,
            HoldReasons: [],
            AvatarStyle: "soft3d",
            AnimateTray: true,
            CrashReports: CrashReportingMode.Always));

        Assert.Equal(TrayMenuStatusKind.Scheduled, state.Kind);
        Assert.Equal("Tray_Status_Scheduled", state.StatusKey);
        Assert.False(state.ShowHoldsLine);
        Assert.True(state.ShowNextUpLine);
        Assert.Equal(TrayMenuPrimaryAction.OpenMain, state.PrimaryAction);
        Assert.Equal("soft3d", state.SelectedAvatarStyle);
        Assert.True(state.AnimateTrayChecked);
        Assert.True(state.CrashReportsChecked);

        Assert.True(state.OpenMainButton.Visible);
        Assert.True(state.OpenMainButton.Enabled);
        Assert.True(state.OpenMainButton.IsPrimary);
        Assert.Equal("Tray_Open", state.OpenMainButton.LabelKey);

        Assert.False(state.ResumeButton.Visible);
        Assert.False(state.ResumeButton.Enabled);
        Assert.False(state.ResumeButton.IsPrimary);

        Assert.True(state.SettingsButton.Visible);
        Assert.True(state.SettingsButton.Enabled);
        Assert.False(state.SettingsButton.IsPrimary);
        Assert.True(state.ExitButton.Visible);
        Assert.True(state.ExitButton.Enabled);
    }

    [Fact]
    public void ManualHold_ShowsResumeAsPrimaryAndShowsHoldsLine()
    {
        var state = TrayMenuState.Evaluate(new TrayMenuInput(
            NextDue: SampleDue,
            HasManualHold: true,
            HoldReasons: [],
            AvatarStyle: "3d",
            AnimateTray: false,
            CrashReports: CrashReportingMode.Never));

        Assert.Equal(TrayMenuStatusKind.ManualHold, state.Kind);
        Assert.Equal("Tray_Status_Paused", state.StatusKey);
        Assert.True(state.ShowHoldsLine);
        Assert.True(state.ShowNextUpLine);
        Assert.Equal(TrayMenuPrimaryAction.Resume, state.PrimaryAction);
        Assert.Equal("3d", state.SelectedAvatarStyle);
        Assert.False(state.AnimateTrayChecked);
        Assert.False(state.CrashReportsChecked);

        Assert.True(state.ResumeButton.Visible);
        Assert.True(state.ResumeButton.Enabled);
        Assert.True(state.ResumeButton.IsPrimary);
        Assert.Equal("Tray_Resume", state.ResumeButton.LabelKey);

        Assert.False(state.OpenMainButton.IsPrimary);
        Assert.False(state.SettingsButton.IsPrimary);
    }

    [Fact]
    public void ManualAndExternalHold_UsesDistinctStatusKeyAndResumeAsPrimary()
    {
        var state = TrayMenuState.Evaluate(new TrayMenuInput(
            NextDue: SampleDue,
            HasManualHold: true,
            HoldReasons: ["In a call"],
            AvatarStyle: "flat",
            AnimateTray: true,
            CrashReports: CrashReportingMode.Always));

        Assert.Equal(TrayMenuStatusKind.ManualAndExternalHold, state.Kind);
        Assert.Equal("Tray_Status_PausedAndHolding", state.StatusKey);
        Assert.True(state.ShowHoldsLine);
        Assert.Equal(TrayMenuPrimaryAction.Resume, state.PrimaryAction);

        Assert.True(state.ResumeButton.Visible);
        Assert.True(state.ResumeButton.Enabled);
        Assert.True(state.ResumeButton.IsPrimary);
        Assert.False(state.OpenMainButton.IsPrimary);
    }

    [Fact]
    public void ExternalHold_HidesResumeAndShowsOpenMainAsPrimary()
    {
        var state = TrayMenuState.Evaluate(new TrayMenuInput(
            NextDue: SampleDue,
            HasManualHold: false,
            HoldReasons: ["Fullscreen app"],
            AvatarStyle: "flat",
            AnimateTray: true,
            CrashReports: CrashReportingMode.Ask));

        Assert.Equal(TrayMenuStatusKind.ExternalHold, state.Kind);
        Assert.Equal("Tray_Status_Holding", state.StatusKey);
        Assert.True(state.ShowHoldsLine);
        Assert.True(state.ShowNextUpLine);
        Assert.Equal(TrayMenuPrimaryAction.OpenMain, state.PrimaryAction);
        Assert.False(state.CrashReportsChecked);

        Assert.False(state.ResumeButton.Visible);
        Assert.True(state.OpenMainButton.IsPrimary);
        Assert.False(state.SettingsButton.IsPrimary);
    }

    [Fact]
    public void NoNudgesScheduled_ShowsSettingsAsPrimaryAndHidesNextUp()
    {
        var state = TrayMenuState.Evaluate(new TrayMenuInput(
            NextDue: null,
            HasManualHold: false,
            HoldReasons: [],
            AvatarStyle: null,
            AnimateTray: false,
            CrashReports: CrashReportingMode.Never));

        Assert.Equal(TrayMenuStatusKind.NoNudgesScheduled, state.Kind);
        Assert.Equal("Tray_Status_NoNudges", state.StatusKey);
        Assert.False(state.ShowHoldsLine);
        Assert.False(state.ShowNextUpLine);
        Assert.Equal(TrayMenuPrimaryAction.OpenSettings, state.PrimaryAction);
        Assert.Equal("flat", state.SelectedAvatarStyle);

        Assert.True(state.SettingsButton.Visible);
        Assert.True(state.SettingsButton.Enabled);
        Assert.True(state.SettingsButton.IsPrimary);
        Assert.False(state.OpenMainButton.IsPrimary);
        Assert.False(state.ResumeButton.Visible);
    }

    [Theory]
    [InlineData("flat", "flat")]
    [InlineData("soft3d", "soft3d")]
    [InlineData("3d", "3d")]
    [InlineData(null, "flat")]
    [InlineData("", "flat")]
    [InlineData("unknown", "flat")]
    public void NormalizeAvatarStyle_FallsBackToFlatForUnknownValues(string? raw, string expected)
    {
        Assert.Equal(expected, TrayMenuState.NormalizeAvatarStyle(raw));
    }

    [Fact]
    public void EveryState_HasUniqueStatusKeyAndExactlyOnePrimaryControl()
    {
        var states = new[]
        {
            TrayMenuState.Evaluate(new TrayMenuInput(SampleDue, true, ["In a call"], "flat", true, CrashReportingMode.Always)),
            TrayMenuState.Evaluate(new TrayMenuInput(SampleDue, true, [], "flat", true, CrashReportingMode.Always)),
            TrayMenuState.Evaluate(new TrayMenuInput(SampleDue, false, ["In a call"], "flat", true, CrashReportingMode.Always)),
            TrayMenuState.Evaluate(new TrayMenuInput(null, false, [], "flat", true, CrashReportingMode.Always)),
            TrayMenuState.Evaluate(new TrayMenuInput(SampleDue, false, [], "flat", true, CrashReportingMode.Always)),
        };

        var distinctKeys = states.Select(s => s.StatusKey).Distinct().Count();
        Assert.Equal(states.Length, distinctKeys);

        foreach (var state in states)
        {
            var controls = new[]
            {
                state.OpenMainButton,
                state.StretchNowButton,
                state.PauseExpander,
                state.ResumeButton,
                state.StyleExpander,
                state.AnimateIconToggle,
                state.CrashReportsToggle,
                state.SendFeedbackButton,
                state.SettingsButton,
                state.ExitButton,
            };

            Assert.Equal(1, controls.Count(c => c.IsPrimary));
            Assert.All(controls.Where(c => c.IsPrimary), c =>
            {
                Assert.True(c.Visible);
                Assert.True(c.Enabled);
            });
        }
    }

    [Fact]
    public void Evaluate_ThrowsOnNullInput()
    {
        Assert.Throws<ArgumentNullException>(() => TrayMenuState.Evaluate(null!));
    }
}
