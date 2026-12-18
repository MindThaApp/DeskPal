using DeskPal.Core;

namespace DeskPal.Core.Tests;

public sealed class WelcomeWizardStateTests
{
    private static WelcomeWizardInput MakeInput(
        bool isOpen = true,
        int pageIndex = 0,
        bool isRestartingForLanguage = false,
        bool isFinishing = false,
        TimeOnly? workStart = null,
        TimeOnly? workEnd = null,
        bool hasMoreLanguagesBelow = false,
        bool isTryStretchRunning = false,
        bool showCrashConsent = true,
        double footerWidth = 656,
        double footerLeftWidth = 220,
        double footerRightWidth = 200) =>
        new(
            IsOpen: isOpen,
            PageIndex: pageIndex,
            IsRestartingForLanguage: isRestartingForLanguage,
            IsFinishing: isFinishing,
            WorkStart: workStart ?? new TimeOnly(9, 0),
            WorkEnd: workEnd ?? new TimeOnly(17, 0),
            HasMoreLanguagesBelow: hasMoreLanguagesBelow,
            IsTryStretchRunning: isTryStretchRunning,
            ShowCrashConsent: showCrashConsent,
            FooterWidth: footerWidth,
            FooterLeftWidth: footerLeftWidth,
            FooterRightWidth: footerRightWidth);

    private static WelcomeWizardControlState[] AllControls(WelcomeWizardState state) =>
    [
        state.SkipButton,
        state.RecommendedButton,
        state.BackButton,
        state.NextButton,
        state.LanguagePicker,
        state.DaySettings,
        state.TryStretchButton,
        state.CrashConsentToggle,
    ];

    [Fact]
    public void Evaluate_ThrowsOnNullInput()
    {
        Assert.Throws<ArgumentNullException>(() => WelcomeWizardState.Evaluate(null!));
    }

    [Fact]
    public void Closed_HidesAllControlsAndHasNoPrimaryAction()
    {
        var state = WelcomeWizardState.Evaluate(MakeInput(isOpen: false, pageIndex: 1, hasMoreLanguagesBelow: true));

        Assert.Equal(WelcomeWizardStatusKind.Closed, state.Kind);
        Assert.Equal("Wizard_Status_Closed", state.StatusKey);
        Assert.Equal(WelcomeWizardPrimaryAction.None, state.PrimaryAction);
        Assert.Equal(-1, state.StepIndex);
        Assert.Equal(0, state.StepNumber);
        Assert.False(state.ShowMoreLanguagesHint);
        Assert.False(state.StackFooter);
        Assert.All(AllControls(state), c => Assert.Equal(WelcomeWizardControlState.Hidden, c));
    }

    [Fact]
    public void RestartingForLanguage_TakesPrecedenceAndDisablesVisibleControls()
    {
        var state = WelcomeWizardState.Evaluate(MakeInput(
            pageIndex: 0,
            isRestartingForLanguage: true,
            isFinishing: true,
            hasMoreLanguagesBelow: true));

        Assert.Equal(WelcomeWizardStatusKind.RestartingForLanguage, state.Kind);
        Assert.Equal("Wizard_Status_RestartingForLanguage", state.StatusKey);
        Assert.Equal(WelcomeWizardPrimaryAction.None, state.PrimaryAction);
        Assert.False(state.ShowMoreLanguagesHint);

        Assert.Equal(WelcomeWizardControlState.Disabled("Wizard_Disabled_Restarting", "Wizard_Skip"), state.SkipButton);
        Assert.Equal(WelcomeWizardControlState.Disabled("Wizard_Disabled_Restarting", "Wizard_Recommended"), state.RecommendedButton);
        Assert.Equal(WelcomeWizardControlState.Hidden, state.BackButton);
        Assert.Equal(WelcomeWizardControlState.Disabled("Wizard_Disabled_Restarting", "Wizard_Next"), state.NextButton);
        Assert.Equal(WelcomeWizardControlState.Disabled("Wizard_Disabled_Restarting"), state.LanguagePicker);
        Assert.Equal(WelcomeWizardControlState.Hidden, state.DaySettings);
        Assert.Equal(WelcomeWizardControlState.Hidden, state.TryStretchButton);
        Assert.Equal(WelcomeWizardControlState.Hidden, state.CrashConsentToggle);
    }

    [Fact]
    public void Finishing_DisablesVisibleControlsOnLastStep()
    {
        var state = WelcomeWizardState.Evaluate(MakeInput(
            pageIndex: 2,
            isFinishing: true,
            showCrashConsent: true));

        Assert.Equal(WelcomeWizardStatusKind.Finishing, state.Kind);
        Assert.Equal("Wizard_Status_Finishing", state.StatusKey);
        Assert.Equal(WelcomeWizardPrimaryAction.None, state.PrimaryAction);

        Assert.Equal(WelcomeWizardControlState.Disabled("Wizard_Disabled_Finishing", "Wizard_Skip"), state.SkipButton);
        Assert.Equal(WelcomeWizardControlState.Disabled("Wizard_Disabled_Finishing", "Wizard_Recommended"), state.RecommendedButton);
        Assert.Equal(WelcomeWizardControlState.Disabled("Wizard_Disabled_Finishing", "Wizard_Back"), state.BackButton);
        Assert.Equal(WelcomeWizardControlState.Disabled("Wizard_Disabled_Finishing", "Wizard_Finish"), state.NextButton);
        Assert.Equal(WelcomeWizardControlState.Hidden, state.LanguagePicker);
        Assert.Equal(WelcomeWizardControlState.Hidden, state.DaySettings);
        Assert.Equal(WelcomeWizardControlState.Disabled("Wizard_Disabled_Finishing", "Wizard_TryStretch"), state.TryStretchButton);
        Assert.Equal(WelcomeWizardControlState.Disabled("Wizard_Disabled_Finishing", "Wizard_CrashConsent"), state.CrashConsentToggle);
    }

    [Theory]
    [InlineData(-3, true)]
    [InlineData(0, false)]
    public void StepLanguage_ClampsNegativeIndexAndShowsLanguageControls(int pageIndex, bool hasMoreBelow)
    {
        var state = WelcomeWizardState.Evaluate(MakeInput(pageIndex: pageIndex, hasMoreLanguagesBelow: hasMoreBelow));

        Assert.Equal(WelcomeWizardStatusKind.StepLanguage, state.Kind);
        Assert.Equal("Wizard_Status_StepLanguage", state.StatusKey);
        Assert.Equal(WelcomeWizardPrimaryAction.Next, state.PrimaryAction);
        Assert.Equal(0, state.StepIndex);
        Assert.Equal(1, state.StepNumber);
        Assert.Equal(hasMoreBelow, state.ShowMoreLanguagesHint);

        Assert.Equal(WelcomeWizardControlState.Active("Wizard_Skip"), state.SkipButton);
        Assert.Equal(WelcomeWizardControlState.Active("Wizard_Recommended"), state.RecommendedButton);
        Assert.Equal(WelcomeWizardControlState.Hidden, state.BackButton);
        Assert.Equal(WelcomeWizardControlState.Active("Wizard_Next", isPrimary: true), state.NextButton);
        Assert.Equal(WelcomeWizardControlState.Active(), state.LanguagePicker);
        Assert.Equal(WelcomeWizardControlState.Hidden, state.DaySettings);
        Assert.Equal(WelcomeWizardControlState.Hidden, state.TryStretchButton);
        Assert.Equal(WelcomeWizardControlState.Hidden, state.CrashConsentToggle);
    }

    [Fact]
    public void StepDay_WithValidHours_EnablesNavigationAndDaySettings()
    {
        var state = WelcomeWizardState.Evaluate(MakeInput(
            pageIndex: 1,
            workStart: new TimeOnly(8, 30),
            workEnd: new TimeOnly(17, 30)));

        Assert.Equal(WelcomeWizardStatusKind.StepDay, state.Kind);
        Assert.Equal("Wizard_Status_StepDay", state.StatusKey);
        Assert.Equal(WelcomeWizardPrimaryAction.Next, state.PrimaryAction);
        Assert.Equal(1, state.StepIndex);
        Assert.Equal(2, state.StepNumber);

        Assert.Equal(WelcomeWizardControlState.Active("Wizard_Back"), state.BackButton);
        Assert.Equal(WelcomeWizardControlState.Active("Wizard_Next", isPrimary: true), state.NextButton);
        Assert.Equal(WelcomeWizardControlState.Active("Wizard_Recommended"), state.RecommendedButton);
        Assert.Equal(WelcomeWizardControlState.Active(), state.DaySettings);
        Assert.Equal(WelcomeWizardControlState.Hidden, state.LanguagePicker);
        Assert.Equal(WelcomeWizardControlState.Hidden, state.TryStretchButton);
    }

    [Theory]
    [InlineData(17, 0, 17, 0)]
    [InlineData(18, 0, 9, 0)]
    public void StepDayInvalidHours_DisablesNextAndPromotesRecommended(int startHour, int startMinute, int endHour, int endMinute)
    {
        var state = WelcomeWizardState.Evaluate(MakeInput(
            pageIndex: 1,
            workStart: new TimeOnly(startHour, startMinute),
            workEnd: new TimeOnly(endHour, endMinute)));

        Assert.Equal(WelcomeWizardStatusKind.StepDayInvalidHours, state.Kind);
        Assert.Equal("Wizard_Status_InvalidHours", state.StatusKey);
        Assert.Equal(WelcomeWizardPrimaryAction.ApplyRecommended, state.PrimaryAction);

        Assert.Equal(WelcomeWizardControlState.Active("Wizard_Recommended", isPrimary: true), state.RecommendedButton);
        Assert.Equal(WelcomeWizardControlState.Disabled("Wizard_Disabled_InvalidHours", "Wizard_Next"), state.NextButton);
        Assert.Equal(WelcomeWizardControlState.Active("Wizard_Back"), state.BackButton);
        Assert.Equal(WelcomeWizardControlState.Active(), state.DaySettings);
    }

    [Theory]
    [InlineData(2, false, true)]
    [InlineData(9, true, false)]
    public void StepTry_ClampsHighIndexAndReflectsStretchAndConsent(int pageIndex, bool stretchRunning, bool showCrashConsent)
    {
        var state = WelcomeWizardState.Evaluate(MakeInput(
            pageIndex: pageIndex,
            isTryStretchRunning: stretchRunning,
            showCrashConsent: showCrashConsent));

        Assert.Equal(WelcomeWizardStatusKind.StepTry, state.Kind);
        Assert.Equal("Wizard_Status_StepTry", state.StatusKey);
        Assert.Equal(WelcomeWizardPrimaryAction.Finish, state.PrimaryAction);
        Assert.Equal(2, state.StepIndex);
        Assert.Equal(3, state.StepNumber);

        Assert.Equal(WelcomeWizardControlState.Active("Wizard_Finish", isPrimary: true), state.NextButton);
        Assert.Equal(WelcomeWizardControlState.Active("Wizard_Back"), state.BackButton);

        var expectedStretch = stretchRunning
            ? WelcomeWizardControlState.Disabled("Wizard_Disabled_StretchInProgress", "Wizard_TryStretch")
            : WelcomeWizardControlState.Active("Wizard_TryStretch");
        Assert.Equal(expectedStretch, state.TryStretchButton);

        var expectedConsent = showCrashConsent
            ? WelcomeWizardControlState.Active("Wizard_CrashConsent")
            : WelcomeWizardControlState.Hidden;
        Assert.Equal(expectedConsent, state.CrashConsentToggle);
    }

    [Theory]
    [InlineData(600, 200, 200, false)]
    [InlineData(416, 200, 200, false)]
    [InlineData(415, 200, 200, true)]
    [InlineData(0, 200, 200, false)]
    public void StackFooter_ReflectsAvailableWidth(double width, double left, double right, bool expectedStack)
    {
        var state = WelcomeWizardState.Evaluate(MakeInput(
            footerWidth: width,
            footerLeftWidth: left,
            footerRightWidth: right));

        Assert.Equal(expectedStack, state.StackFooter);
    }

    [Fact]
    public void StepDots_HighlightOnlyCurrentStep()
    {
        var state = WelcomeWizardState.Evaluate(MakeInput(pageIndex: 1));

        Assert.Equal(WelcomeWizardState.InactiveStepDotWidth, state.StepDotWidth(0));
        Assert.Equal(WelcomeWizardState.ActiveStepDotWidth, state.StepDotWidth(1));
        Assert.Equal(WelcomeWizardState.InactiveStepDotWidth, state.StepDotWidth(2));

        Assert.Equal(WelcomeWizardState.InactiveStepDotOpacity, state.StepDotOpacity(0));
        Assert.Equal(WelcomeWizardState.ActiveStepDotOpacity, state.StepDotOpacity(1));
        Assert.Equal(WelcomeWizardState.InactiveStepDotOpacity, state.StepDotOpacity(2));
    }

    [Fact]
    public void AllStates_HaveDistinctStatusKeysAndConsistentPrimaryControl()
    {
        var states = new[]
        {
            WelcomeWizardState.Evaluate(MakeInput(isOpen: false)),
            WelcomeWizardState.Evaluate(MakeInput(isRestartingForLanguage: true)),
            WelcomeWizardState.Evaluate(MakeInput(isFinishing: true)),
            WelcomeWizardState.Evaluate(MakeInput(pageIndex: 0)),
            WelcomeWizardState.Evaluate(MakeInput(pageIndex: 1)),
            WelcomeWizardState.Evaluate(MakeInput(pageIndex: 1, workStart: new TimeOnly(17, 0), workEnd: new TimeOnly(9, 0))),
            WelcomeWizardState.Evaluate(MakeInput(pageIndex: 2)),
        };

        var distinctKeys = states.Select(s => s.StatusKey).Distinct().ToArray();
        Assert.Equal(states.Length, distinctKeys.Length);

        foreach (var state in states)
        {
            var primaryCount = AllControls(state).Count(c => c.IsPrimary);
            if (state.PrimaryAction == WelcomeWizardPrimaryAction.None)
            {
                Assert.Equal(0, primaryCount);
            }
            else
            {
                Assert.Equal(1, primaryCount);
            }
        }
    }
}
