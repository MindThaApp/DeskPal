namespace DeskPal.Core;

public enum TrayMenuStatusKind
{
    ManualAndExternalHold,
    ManualHold,
    ExternalHold,
    NoNudgesScheduled,
    Scheduled,
}

public enum TrayMenuPrimaryAction
{
    Resume,
    OpenMain,
    OpenSettings,
}

public readonly record struct TrayMenuControlState(
    bool Visible,
    bool Enabled,
    bool IsPrimary,
    string? LabelKey,
    string? DisabledReasonKey)
{
    public static readonly TrayMenuControlState Hidden = new(false, false, false, null, null);

    public static TrayMenuControlState Active(string? labelKey = null, bool isPrimary = false) =>
        new(true, true, isPrimary, labelKey, null);

    public static TrayMenuControlState Disabled(string reasonKey, string? labelKey = null, bool visible = true) =>
        new(visible, false, false, labelKey, reasonKey);
}

public sealed record TrayMenuInput(
    (NudgeKind Kind, DateTimeOffset At)? NextDue,
    bool HasManualHold,
    IReadOnlyList<string> HoldReasons,
    string? AvatarStyle,
    bool AnimateTray,
    CrashReportingMode CrashReports);

public sealed record TrayMenuState(
    TrayMenuStatusKind Kind,
    string StatusKey,
    bool ShowHoldsLine,
    bool ShowNextUpLine,
    TrayMenuPrimaryAction PrimaryAction,
    string SelectedAvatarStyle,
    bool AnimateTrayChecked,
    bool CrashReportsChecked,
    TrayMenuControlState OpenMainButton,
    TrayMenuControlState StretchNowButton,
    TrayMenuControlState PauseExpander,
    TrayMenuControlState ResumeButton,
    TrayMenuControlState StyleExpander,
    TrayMenuControlState AnimateIconToggle,
    TrayMenuControlState CrashReportsToggle,
    TrayMenuControlState SendFeedbackButton,
    TrayMenuControlState SettingsButton,
    TrayMenuControlState ExitButton)
{
    public static string NormalizeAvatarStyle(string? style) =>
        style is "soft3d" or "3d" ? style : "flat";

    public static TrayMenuState Evaluate(TrayMenuInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        var reasons = input.HoldReasons ?? [];
        var hasExternalHold = reasons.Count > 0;
        var selectedStyle = NormalizeAvatarStyle(input.AvatarStyle);
        var crashChecked = input.CrashReports == CrashReportingMode.Always;
        var showNextUp = input.NextDue is not null;

        var stretchNow = TrayMenuControlState.Active("Tray_StretchNow");
        var pauseExpander = TrayMenuControlState.Active("Tray_Pause");
        var styleExpander = TrayMenuControlState.Active("Tray_Style");
        var animateToggle = TrayMenuControlState.Active("Tray_AnimateIcon");
        var crashToggle = TrayMenuControlState.Active("Tray_CrashReports");
        var feedbackButton = TrayMenuControlState.Active("SendFeedback");
        var exitButton = TrayMenuControlState.Active("Tray_Exit");

        if (input.HasManualHold && hasExternalHold)
        {
            return new TrayMenuState(
                Kind: TrayMenuStatusKind.ManualAndExternalHold,
                StatusKey: "Tray_Status_PausedAndHolding",
                ShowHoldsLine: true,
                ShowNextUpLine: showNextUp,
                PrimaryAction: TrayMenuPrimaryAction.Resume,
                SelectedAvatarStyle: selectedStyle,
                AnimateTrayChecked: input.AnimateTray,
                CrashReportsChecked: crashChecked,
                OpenMainButton: TrayMenuControlState.Active("Tray_Open"),
                StretchNowButton: stretchNow,
                PauseExpander: pauseExpander,
                ResumeButton: TrayMenuControlState.Active("Tray_Resume", isPrimary: true),
                StyleExpander: styleExpander,
                AnimateIconToggle: animateToggle,
                CrashReportsToggle: crashToggle,
                SendFeedbackButton: feedbackButton,
                SettingsButton: TrayMenuControlState.Active("Tray_Settings"),
                ExitButton: exitButton);
        }

        if (input.HasManualHold)
        {
            return new TrayMenuState(
                Kind: TrayMenuStatusKind.ManualHold,
                StatusKey: "Tray_Status_Paused",
                ShowHoldsLine: true,
                ShowNextUpLine: showNextUp,
                PrimaryAction: TrayMenuPrimaryAction.Resume,
                SelectedAvatarStyle: selectedStyle,
                AnimateTrayChecked: input.AnimateTray,
                CrashReportsChecked: crashChecked,
                OpenMainButton: TrayMenuControlState.Active("Tray_Open"),
                StretchNowButton: stretchNow,
                PauseExpander: pauseExpander,
                ResumeButton: TrayMenuControlState.Active("Tray_Resume", isPrimary: true),
                StyleExpander: styleExpander,
                AnimateIconToggle: animateToggle,
                CrashReportsToggle: crashToggle,
                SendFeedbackButton: feedbackButton,
                SettingsButton: TrayMenuControlState.Active("Tray_Settings"),
                ExitButton: exitButton);
        }

        if (hasExternalHold)
        {
            return new TrayMenuState(
                Kind: TrayMenuStatusKind.ExternalHold,
                StatusKey: "Tray_Status_Holding",
                ShowHoldsLine: true,
                ShowNextUpLine: showNextUp,
                PrimaryAction: TrayMenuPrimaryAction.OpenMain,
                SelectedAvatarStyle: selectedStyle,
                AnimateTrayChecked: input.AnimateTray,
                CrashReportsChecked: crashChecked,
                OpenMainButton: TrayMenuControlState.Active("Tray_Open", isPrimary: true),
                StretchNowButton: stretchNow,
                PauseExpander: pauseExpander,
                ResumeButton: TrayMenuControlState.Hidden,
                StyleExpander: styleExpander,
                AnimateIconToggle: animateToggle,
                CrashReportsToggle: crashToggle,
                SendFeedbackButton: feedbackButton,
                SettingsButton: TrayMenuControlState.Active("Tray_Settings"),
                ExitButton: exitButton);
        }

        if (input.NextDue is null)
        {
            return new TrayMenuState(
                Kind: TrayMenuStatusKind.NoNudgesScheduled,
                StatusKey: "Tray_Status_NoNudges",
                ShowHoldsLine: false,
                ShowNextUpLine: false,
                PrimaryAction: TrayMenuPrimaryAction.OpenSettings,
                SelectedAvatarStyle: selectedStyle,
                AnimateTrayChecked: input.AnimateTray,
                CrashReportsChecked: crashChecked,
                OpenMainButton: TrayMenuControlState.Active("Tray_Open"),
                StretchNowButton: stretchNow,
                PauseExpander: pauseExpander,
                ResumeButton: TrayMenuControlState.Hidden,
                StyleExpander: styleExpander,
                AnimateIconToggle: animateToggle,
                CrashReportsToggle: crashToggle,
                SendFeedbackButton: feedbackButton,
                SettingsButton: TrayMenuControlState.Active("Tray_Settings", isPrimary: true),
                ExitButton: exitButton);
        }

        return new TrayMenuState(
            Kind: TrayMenuStatusKind.Scheduled,
            StatusKey: "Tray_Status_Scheduled",
            ShowHoldsLine: false,
            ShowNextUpLine: true,
            PrimaryAction: TrayMenuPrimaryAction.OpenMain,
            SelectedAvatarStyle: selectedStyle,
            AnimateTrayChecked: input.AnimateTray,
            CrashReportsChecked: crashChecked,
            OpenMainButton: TrayMenuControlState.Active("Tray_Open", isPrimary: true),
            StretchNowButton: stretchNow,
            PauseExpander: pauseExpander,
            ResumeButton: TrayMenuControlState.Hidden,
            StyleExpander: styleExpander,
            AnimateIconToggle: animateToggle,
            CrashReportsToggle: crashToggle,
            SendFeedbackButton: feedbackButton,
            SettingsButton: TrayMenuControlState.Active("Tray_Settings"),
            ExitButton: exitButton);
    }
}
