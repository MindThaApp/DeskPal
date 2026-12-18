using DeskPal.Core;

namespace DeskPal.Core.Tests;

public sealed class TourWindowStateTests
{
    private static readonly TourStep WelcomeStep = new("welcome", "home", null, "\uE80F", true);
    private static readonly TourStep TrayStep = new("tray", null, null, "\uE7C4");
    private static readonly TourStep RemindersStep = new("reminders", "settings", "Settings_Section_Reminders", "\uE823");
    private static readonly TourStep FinalStep = new("welcome-end", "home", null, "\uE80F", true);

    [Fact]
    public void Evaluate_ThrowsOnNullInput()
    {
        Assert.Throws<ArgumentNullException>(() => TourWindowState.Evaluate(null!));
    }

    [Fact]
    public void FromFlow_ThrowsOnNullFlow()
    {
        Assert.Throws<ArgumentNullException>(() => TourWindowInput.FromFlow(null!));
    }

    [Fact]
    public void Evaluate_Quitting_OverridesOpenAndActiveStep()
    {
        var state = TourWindowState.Evaluate(new TourWindowInput(
            IsOpen: true,
            IsQuitting: true,
            HasEnded: false,
            WasSkipped: false,
            StepCount: 3,
            StepIndex: 1,
            CurrentStep: RemindersStep,
            HasNavigator: true));

        Assert.Equal(TourWindowStatusKind.Quitting, state.Kind);
        Assert.Equal("TourWindow_Status_Quitting", state.StatusKey);
        Assert.Equal(TourWindowPrimaryAction.None, state.PrimaryAction);
        Assert.False(state.IsVisible);
        Assert.False(state.ShowProgressDots);
        Assert.False(state.EnterActivatesPrimary);
        Assert.False(state.EscapeSkips);
        Assert.Equal(TourWindowControlState.Hidden, state.BackButton);
        Assert.Equal(TourWindowControlState.Hidden, state.ShowMeButton);
        Assert.Equal(TourWindowControlState.Hidden, state.PrimaryButton);
        Assert.Equal(TourWindowControlState.Hidden, state.SkipButton);
    }

    [Fact]
    public void Evaluate_Closed_HidesWindowAndAllControls()
    {
        var state = TourWindowState.Evaluate(new TourWindowInput(
            IsOpen: false,
            IsQuitting: false,
            HasEnded: false,
            WasSkipped: false,
            StepCount: 3,
            StepIndex: 0,
            CurrentStep: WelcomeStep));

        Assert.Equal(TourWindowStatusKind.Closed, state.Kind);
        Assert.Equal("TourWindow_Status_Closed", state.StatusKey);
        Assert.Equal(TourWindowPrimaryAction.None, state.PrimaryAction);
        Assert.False(state.IsVisible);
        Assert.Equal(TourWindowControlState.Hidden, state.PrimaryButton);
        Assert.Equal(TourWindowControlState.Hidden, state.SkipButton);
    }

    [Fact]
    public void Evaluate_Completed_HidesWindowAndAllControls()
    {
        var state = TourWindowState.Evaluate(new TourWindowInput(
            IsOpen: true,
            IsQuitting: false,
            HasEnded: true,
            WasSkipped: false,
            StepCount: 3,
            StepIndex: 2,
            CurrentStep: FinalStep));

        Assert.Equal(TourWindowStatusKind.Completed, state.Kind);
        Assert.Equal("TourWindow_Status_Completed", state.StatusKey);
        Assert.Equal(TourWindowPrimaryAction.None, state.PrimaryAction);
        Assert.False(state.IsVisible);
        Assert.Equal(TourWindowControlState.Hidden, state.PrimaryButton);
    }

    [Fact]
    public void Evaluate_Skipped_HidesWindowAndAllControls()
    {
        var state = TourWindowState.Evaluate(new TourWindowInput(
            IsOpen: true,
            IsQuitting: false,
            HasEnded: true,
            WasSkipped: true,
            StepCount: 3,
            StepIndex: 1,
            CurrentStep: RemindersStep));

        Assert.Equal(TourWindowStatusKind.Skipped, state.Kind);
        Assert.Equal("TourWindow_Status_Skipped", state.StatusKey);
        Assert.Equal(TourWindowPrimaryAction.None, state.PrimaryAction);
        Assert.False(state.IsVisible);
        Assert.Equal(TourWindowControlState.Hidden, state.SkipButton);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(-1, true)]
    [InlineData(3, false)]
    public void Evaluate_NoSteps_AllowsOnlySkipAndEscape(int stepCount, bool includeStep)
    {
        var state = TourWindowState.Evaluate(new TourWindowInput(
            IsOpen: true,
            IsQuitting: false,
            HasEnded: false,
            WasSkipped: false,
            StepCount: stepCount,
            StepIndex: 0,
            CurrentStep: includeStep ? WelcomeStep : null));

        Assert.Equal(TourWindowStatusKind.NoSteps, state.Kind);
        Assert.Equal("TourWindow_Status_NoSteps", state.StatusKey);
        Assert.Equal(TourWindowPrimaryAction.None, state.PrimaryAction);
        Assert.True(state.IsVisible);
        Assert.False(state.EnterActivatesPrimary);
        Assert.True(state.EscapeSkips);
        Assert.Equal(TourWindowControlState.Hidden, state.BackButton);
        Assert.Equal(TourWindowControlState.Hidden, state.ShowMeButton);
        Assert.Equal(TourWindowControlState.Hidden, state.PrimaryButton);
        Assert.True(state.SkipButton.Visible);
        Assert.True(state.SkipButton.Enabled);
        Assert.Equal(TourWindowState.SkipLabelKey, state.SkipButton.LabelKey);
    }

    [Fact]
    public void Evaluate_FirstStep_HidesBackAndActivatesNextAndShowMe()
    {
        var state = TourWindowState.Evaluate(new TourWindowInput(
            IsOpen: true,
            IsQuitting: false,
            HasEnded: false,
            WasSkipped: false,
            StepCount: 4,
            StepIndex: 0,
            CurrentStep: WelcomeStep,
            HasNavigator: true));

        Assert.Equal(TourWindowStatusKind.FirstStep, state.Kind);
        Assert.Equal("TourWindow_Status_FirstStep", state.StatusKey);
        Assert.Equal(TourWindowPrimaryAction.Next, state.PrimaryAction);
        Assert.True(state.IsVisible);
        Assert.Equal(1, state.StepNumber);
        Assert.Equal(4, state.StepCount);
        Assert.Equal("welcome", state.StepId);
        Assert.Equal("Tour_welcome_Title", state.TitleKey);
        Assert.Equal("Tour_welcome_Body", state.BodyKey);
        Assert.Equal(WelcomeStep.Glyph, state.Glyph);
        Assert.Equal(TourWindowState.NextGlyph, state.NextIconGlyph);
        Assert.True(state.ShowProgressDots);
        Assert.True(state.EnterActivatesPrimary);
        Assert.True(state.EscapeSkips);
        Assert.Equal("home", state.NavigationPage);
        Assert.Null(state.NavigationSectionKey);
        Assert.Equal(TourWindowControlState.Hidden, state.BackButton);
        Assert.True(state.ShowMeButton.Visible && state.ShowMeButton.Enabled);
        Assert.True(state.PrimaryButton.Visible && state.PrimaryButton.Enabled && state.PrimaryButton.IsPrimary);
        Assert.Equal(TourWindowState.NextLabelKey, state.PrimaryButton.LabelKey);
        Assert.True(state.SkipButton.Visible && state.SkipButton.Enabled);
    }

    [Fact]
    public void Evaluate_MiddleStepWithoutPage_HidesShowMeAndEnablesBack()
    {
        var state = TourWindowState.Evaluate(new TourWindowInput(
            IsOpen: true,
            IsQuitting: false,
            HasEnded: false,
            WasSkipped: false,
            StepCount: 4,
            StepIndex: 1,
            CurrentStep: TrayStep,
            HasNavigator: true));

        Assert.Equal(TourWindowStatusKind.MiddleStep, state.Kind);
        Assert.Equal("TourWindow_Status_MiddleStep", state.StatusKey);
        Assert.Equal(TourWindowPrimaryAction.Next, state.PrimaryAction);
        Assert.Equal(2, state.StepNumber);
        Assert.True(state.BackButton.Visible && state.BackButton.Enabled);
        Assert.Equal(TourWindowControlState.Hidden, state.ShowMeButton);
        Assert.Null(state.NavigationPage);
        Assert.Null(state.NavigationSectionKey);
    }

    [Fact]
    public void Evaluate_MiddleStepWithPageButNoNavigator_DisablesShowMeWithReason()
    {
        var state = TourWindowState.Evaluate(new TourWindowInput(
            IsOpen: true,
            IsQuitting: false,
            HasEnded: false,
            WasSkipped: false,
            StepCount: 4,
            StepIndex: 2,
            CurrentStep: RemindersStep,
            HasNavigator: false));

        Assert.Equal(TourWindowStatusKind.MiddleStep, state.Kind);
        Assert.True(state.ShowMeButton.Visible);
        Assert.False(state.ShowMeButton.Enabled);
        Assert.Equal(TourWindowState.ShowMeLabelKey, state.ShowMeButton.LabelKey);
        Assert.Equal(TourWindowState.ShowMeNoNavigatorReasonKey, state.ShowMeButton.DisabledReasonKey);
        Assert.Null(state.NavigationPage);
        Assert.Null(state.NavigationSectionKey);
    }

    [Fact]
    public void Evaluate_FinalStep_SetsFinishPrimaryActionAndDoneGlyph()
    {
        var state = TourWindowState.Evaluate(new TourWindowInput(
            IsOpen: true,
            IsQuitting: false,
            HasEnded: false,
            WasSkipped: false,
            StepCount: 4,
            StepIndex: 3,
            CurrentStep: FinalStep,
            HasNavigator: true));

        Assert.Equal(TourWindowStatusKind.FinalStep, state.Kind);
        Assert.Equal("TourWindow_Status_FinalStep", state.StatusKey);
        Assert.Equal(TourWindowPrimaryAction.Finish, state.PrimaryAction);
        Assert.Equal(4, state.StepNumber);
        Assert.Equal(TourWindowState.DoneGlyph, state.NextIconGlyph);
        Assert.Equal(TourWindowState.DoneLabelKey, state.PrimaryButton.LabelKey);
        Assert.True(state.PrimaryButton.IsPrimary);
        Assert.True(state.BackButton.Visible && state.BackButton.Enabled);
    }

    [Fact]
    public void Evaluate_SingleStepTour_IsFinalStepWithNoBackAndNoDots()
    {
        var state = TourWindowState.Evaluate(new TourWindowInput(
            IsOpen: true,
            IsQuitting: false,
            HasEnded: false,
            WasSkipped: false,
            StepCount: 1,
            StepIndex: 0,
            CurrentStep: WelcomeStep,
            HasNavigator: true));

        Assert.Equal(TourWindowStatusKind.FinalStep, state.Kind);
        Assert.Equal(TourWindowPrimaryAction.Finish, state.PrimaryAction);
        Assert.Equal(1, state.StepNumber);
        Assert.False(state.ShowProgressDots);
        Assert.Equal(TourWindowControlState.Hidden, state.BackButton);
        Assert.Equal(TourWindowState.DoneLabelKey, state.PrimaryButton.LabelKey);
    }

    [Fact]
    public void Evaluate_ClampsOutOfRangeIndexAndTrimsNavigationTarget()
    {
        var paddedStep = new TourStep("reminders", "  settings  ", "  Settings_Section_Reminders  ", "\uE823");
        var state = TourWindowState.Evaluate(new TourWindowInput(
            IsOpen: true,
            IsQuitting: false,
            HasEnded: false,
            WasSkipped: false,
            StepCount: 3,
            StepIndex: 99,
            CurrentStep: paddedStep,
            HasNavigator: true));

        Assert.Equal(TourWindowStatusKind.FinalStep, state.Kind);
        Assert.Equal(3, state.StepNumber);
        Assert.Equal("settings", state.NavigationPage);
        Assert.Equal("Settings_Section_Reminders", state.NavigationSectionKey);
    }

    [Fact]
    public void FromFlow_TracksProgressionToCompletionAndSkip()
    {
        var flow = new TourFlow([WelcomeStep, TrayStep, FinalStep]);

        var first = TourWindowState.Evaluate(TourWindowInput.FromFlow(flow));
        Assert.Equal(TourWindowStatusKind.FirstStep, first.Kind);

        flow.Next();
        var middle = TourWindowState.Evaluate(TourWindowInput.FromFlow(flow));
        Assert.Equal(TourWindowStatusKind.MiddleStep, middle.Kind);
        Assert.Equal(TourWindowControlState.Hidden, middle.ShowMeButton);

        flow.Next();
        var last = TourWindowState.Evaluate(TourWindowInput.FromFlow(flow));
        Assert.Equal(TourWindowStatusKind.FinalStep, last.Kind);

        flow.Next();
        var completed = TourWindowState.Evaluate(TourWindowInput.FromFlow(flow));
        Assert.Equal(TourWindowStatusKind.Completed, completed.Kind);

        var skippedFlow = new TourFlow([WelcomeStep, FinalStep]);
        skippedFlow.Skip();
        var skipped = TourWindowState.Evaluate(TourWindowInput.FromFlow(skippedFlow));
        Assert.Equal(TourWindowStatusKind.Skipped, skipped.Kind);
    }

    [Fact]
    public void Evaluate_EveryStatusKindHasUniqueStatusKey()
    {
        var states = new[]
        {
            TourWindowState.Evaluate(new TourWindowInput(false, false, false, false, 3, 0, WelcomeStep)),
            TourWindowState.Evaluate(new TourWindowInput(true, true, false, false, 3, 0, WelcomeStep)),
            TourWindowState.Evaluate(new TourWindowInput(true, false, false, false, 0, 0, null)),
            TourWindowState.Evaluate(new TourWindowInput(true, false, false, false, 3, 0, WelcomeStep)),
            TourWindowState.Evaluate(new TourWindowInput(true, false, false, false, 3, 1, TrayStep)),
            TourWindowState.Evaluate(new TourWindowInput(true, false, false, false, 3, 2, FinalStep)),
            TourWindowState.Evaluate(new TourWindowInput(true, false, true, false, 3, 2, FinalStep)),
            TourWindowState.Evaluate(new TourWindowInput(true, false, true, true, 3, 1, TrayStep)),
        };

        Assert.Equal(Enum.GetValues<TourWindowStatusKind>().Length, states.Select(s => s.Kind).Distinct().Count());
        Assert.Equal(states.Length, states.Select(s => s.StatusKey).Distinct(StringComparer.Ordinal).Count());
    }
}
