namespace DeskPal.Core;

public enum WelcomeWizardStatusKind
{
    Closed,
    RestartingForLanguage,
    Finishing,
    StepLanguage,
    StepDay,
    StepDayInvalidHours,
    StepTry,
}

public enum WelcomeWizardPrimaryAction
{
    None,
    Next,
    ApplyRecommended,
    Finish,
}

public readonly record struct WelcomeWizardControlState(
    bool Visible,
    bool Enabled,
    bool IsPrimary,
    string? LabelKey,
    string? DisabledReasonKey)
{
    public static readonly WelcomeWizardControlState Hidden = new(false, false, false, null, null);

    public static WelcomeWizardControlState Active(string? labelKey = null, bool isPrimary = false) =>
        new(true, true, isPrimary, labelKey, null);

    public static WelcomeWizardControlState Disabled(string reasonKey, string? labelKey = null, bool visible = true) =>
        new(visible, false, false, labelKey, reasonKey);
}

public sealed record WelcomeWizardInput(
    bool IsOpen,
    int PageIndex,
    bool IsRestartingForLanguage,
    bool IsFinishing,
    TimeOnly WorkStart,
    TimeOnly WorkEnd,
    bool HasMoreLanguagesBelow,
    bool IsTryStretchRunning,
    bool ShowCrashConsent,
    double FooterWidth,
    double FooterLeftWidth,
    double FooterRightWidth);

public sealed record WelcomeWizardState(
    WelcomeWizardStatusKind Kind,
    string StatusKey,
    WelcomeWizardPrimaryAction PrimaryAction,
    int StepIndex,
    int StepNumber,
    bool ShowMoreLanguagesHint,
    bool StackFooter,
    WelcomeWizardControlState SkipButton,
    WelcomeWizardControlState RecommendedButton,
    WelcomeWizardControlState BackButton,
    WelcomeWizardControlState NextButton,
    WelcomeWizardControlState LanguagePicker,
    WelcomeWizardControlState DaySettings,
    WelcomeWizardControlState TryStretchButton,
    WelcomeWizardControlState CrashConsentToggle)
{
    public const int StepCount = 3;
    public const double FooterGap = 16.0;
    public const double ActiveStepDotWidth = 24.0;
    public const double InactiveStepDotWidth = 8.0;
    public const double ActiveStepDotOpacity = 1.0;
    public const double InactiveStepDotOpacity = 0.35;

    public static WelcomeWizardState Evaluate(WelcomeWizardInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        if (!input.IsOpen)
        {
            return new WelcomeWizardState(
                Kind: WelcomeWizardStatusKind.Closed,
                StatusKey: "Wizard_Status_Closed",
                PrimaryAction: WelcomeWizardPrimaryAction.None,
                StepIndex: -1,
                StepNumber: 0,
                ShowMoreLanguagesHint: false,
                StackFooter: false,
                SkipButton: WelcomeWizardControlState.Hidden,
                RecommendedButton: WelcomeWizardControlState.Hidden,
                BackButton: WelcomeWizardControlState.Hidden,
                NextButton: WelcomeWizardControlState.Hidden,
                LanguagePicker: WelcomeWizardControlState.Hidden,
                DaySettings: WelcomeWizardControlState.Hidden,
                TryStretchButton: WelcomeWizardControlState.Hidden,
                CrashConsentToggle: WelcomeWizardControlState.Hidden);
        }

        var stepIndex = Math.Clamp(input.PageIndex, 0, StepCount - 1);
        var stepNumber = stepIndex + 1;
        var stackFooter = input.FooterWidth > 0
            && input.FooterLeftWidth + input.FooterRightWidth + FooterGap > input.FooterWidth;
        var nextLabelKey = stepIndex == StepCount - 1 ? "Wizard_Finish" : "Wizard_Next";

        if (input.IsRestartingForLanguage)
        {
            const string reason = "Wizard_Disabled_Restarting";
            return new WelcomeWizardState(
                Kind: WelcomeWizardStatusKind.RestartingForLanguage,
                StatusKey: "Wizard_Status_RestartingForLanguage",
                PrimaryAction: WelcomeWizardPrimaryAction.None,
                StepIndex: stepIndex,
                StepNumber: stepNumber,
                ShowMoreLanguagesHint: false,
                StackFooter: stackFooter,
                SkipButton: WelcomeWizardControlState.Disabled(reason, "Wizard_Skip"),
                RecommendedButton: WelcomeWizardControlState.Disabled(reason, "Wizard_Recommended"),
                BackButton: stepIndex == 0
                    ? WelcomeWizardControlState.Hidden
                    : WelcomeWizardControlState.Disabled(reason, "Wizard_Back"),
                NextButton: WelcomeWizardControlState.Disabled(reason, nextLabelKey),
                LanguagePicker: stepIndex == 0
                    ? WelcomeWizardControlState.Disabled(reason)
                    : WelcomeWizardControlState.Hidden,
                DaySettings: stepIndex == 1
                    ? WelcomeWizardControlState.Disabled(reason)
                    : WelcomeWizardControlState.Hidden,
                TryStretchButton: stepIndex == 2
                    ? WelcomeWizardControlState.Disabled(reason, "Wizard_TryStretch")
                    : WelcomeWizardControlState.Hidden,
                CrashConsentToggle: stepIndex == 2 && input.ShowCrashConsent
                    ? WelcomeWizardControlState.Disabled(reason, "Wizard_CrashConsent")
                    : WelcomeWizardControlState.Hidden);
        }

        if (input.IsFinishing)
        {
            const string reason = "Wizard_Disabled_Finishing";
            return new WelcomeWizardState(
                Kind: WelcomeWizardStatusKind.Finishing,
                StatusKey: "Wizard_Status_Finishing",
                PrimaryAction: WelcomeWizardPrimaryAction.None,
                StepIndex: stepIndex,
                StepNumber: stepNumber,
                ShowMoreLanguagesHint: false,
                StackFooter: stackFooter,
                SkipButton: WelcomeWizardControlState.Disabled(reason, "Wizard_Skip"),
                RecommendedButton: WelcomeWizardControlState.Disabled(reason, "Wizard_Recommended"),
                BackButton: stepIndex == 0
                    ? WelcomeWizardControlState.Hidden
                    : WelcomeWizardControlState.Disabled(reason, "Wizard_Back"),
                NextButton: WelcomeWizardControlState.Disabled(reason, nextLabelKey),
                LanguagePicker: stepIndex == 0
                    ? WelcomeWizardControlState.Disabled(reason)
                    : WelcomeWizardControlState.Hidden,
                DaySettings: stepIndex == 1
                    ? WelcomeWizardControlState.Disabled(reason)
                    : WelcomeWizardControlState.Hidden,
                TryStretchButton: stepIndex == 2
                    ? WelcomeWizardControlState.Disabled(reason, "Wizard_TryStretch")
                    : WelcomeWizardControlState.Hidden,
                CrashConsentToggle: stepIndex == 2 && input.ShowCrashConsent
                    ? WelcomeWizardControlState.Disabled(reason, "Wizard_CrashConsent")
                    : WelcomeWizardControlState.Hidden);
        }

        if (stepIndex == 0)
        {
            return new WelcomeWizardState(
                Kind: WelcomeWizardStatusKind.StepLanguage,
                StatusKey: "Wizard_Status_StepLanguage",
                PrimaryAction: WelcomeWizardPrimaryAction.Next,
                StepIndex: 0,
                StepNumber: 1,
                ShowMoreLanguagesHint: input.HasMoreLanguagesBelow,
                StackFooter: stackFooter,
                SkipButton: WelcomeWizardControlState.Active("Wizard_Skip"),
                RecommendedButton: WelcomeWizardControlState.Active("Wizard_Recommended"),
                BackButton: WelcomeWizardControlState.Hidden,
                NextButton: WelcomeWizardControlState.Active("Wizard_Next", isPrimary: true),
                LanguagePicker: WelcomeWizardControlState.Active(),
                DaySettings: WelcomeWizardControlState.Hidden,
                TryStretchButton: WelcomeWizardControlState.Hidden,
                CrashConsentToggle: WelcomeWizardControlState.Hidden);
        }

        if (stepIndex == 1)
        {
            var validHours = input.WorkEnd > input.WorkStart;
            if (!validHours)
            {
                return new WelcomeWizardState(
                    Kind: WelcomeWizardStatusKind.StepDayInvalidHours,
                    StatusKey: "Wizard_Status_InvalidHours",
                    PrimaryAction: WelcomeWizardPrimaryAction.ApplyRecommended,
                    StepIndex: 1,
                    StepNumber: 2,
                    ShowMoreLanguagesHint: false,
                    StackFooter: stackFooter,
                    SkipButton: WelcomeWizardControlState.Active("Wizard_Skip"),
                    RecommendedButton: WelcomeWizardControlState.Active("Wizard_Recommended", isPrimary: true),
                    BackButton: WelcomeWizardControlState.Active("Wizard_Back"),
                    NextButton: WelcomeWizardControlState.Disabled("Wizard_Disabled_InvalidHours", "Wizard_Next"),
                    LanguagePicker: WelcomeWizardControlState.Hidden,
                    DaySettings: WelcomeWizardControlState.Active(),
                    TryStretchButton: WelcomeWizardControlState.Hidden,
                    CrashConsentToggle: WelcomeWizardControlState.Hidden);
            }

            return new WelcomeWizardState(
                Kind: WelcomeWizardStatusKind.StepDay,
                StatusKey: "Wizard_Status_StepDay",
                PrimaryAction: WelcomeWizardPrimaryAction.Next,
                StepIndex: 1,
                StepNumber: 2,
                ShowMoreLanguagesHint: false,
                StackFooter: stackFooter,
                SkipButton: WelcomeWizardControlState.Active("Wizard_Skip"),
                RecommendedButton: WelcomeWizardControlState.Active("Wizard_Recommended"),
                BackButton: WelcomeWizardControlState.Active("Wizard_Back"),
                NextButton: WelcomeWizardControlState.Active("Wizard_Next", isPrimary: true),
                LanguagePicker: WelcomeWizardControlState.Hidden,
                DaySettings: WelcomeWizardControlState.Active(),
                TryStretchButton: WelcomeWizardControlState.Hidden,
                CrashConsentToggle: WelcomeWizardControlState.Hidden);
        }

        var tryStretch = input.IsTryStretchRunning
            ? WelcomeWizardControlState.Disabled("Wizard_Disabled_StretchInProgress", "Wizard_TryStretch")
            : WelcomeWizardControlState.Active("Wizard_TryStretch");

        var crashConsent = input.ShowCrashConsent
            ? WelcomeWizardControlState.Active("Wizard_CrashConsent")
            : WelcomeWizardControlState.Hidden;

        return new WelcomeWizardState(
            Kind: WelcomeWizardStatusKind.StepTry,
            StatusKey: "Wizard_Status_StepTry",
            PrimaryAction: WelcomeWizardPrimaryAction.Finish,
            StepIndex: 2,
            StepNumber: 3,
            ShowMoreLanguagesHint: false,
            StackFooter: stackFooter,
            SkipButton: WelcomeWizardControlState.Active("Wizard_Skip"),
            RecommendedButton: WelcomeWizardControlState.Active("Wizard_Recommended"),
            BackButton: WelcomeWizardControlState.Active("Wizard_Back"),
            NextButton: WelcomeWizardControlState.Active("Wizard_Finish", isPrimary: true),
            LanguagePicker: WelcomeWizardControlState.Hidden,
            DaySettings: WelcomeWizardControlState.Hidden,
            TryStretchButton: tryStretch,
            CrashConsentToggle: crashConsent);
    }

    public double StepDotWidth(int index) =>
        index == StepIndex ? ActiveStepDotWidth : InactiveStepDotWidth;

    public double StepDotOpacity(int index) =>
        index == StepIndex ? ActiveStepDotOpacity : InactiveStepDotOpacity;
}
