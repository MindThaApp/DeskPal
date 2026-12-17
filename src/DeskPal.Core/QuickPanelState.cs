namespace DeskPal.Core;

public enum QuickPanelStatusKind
{
    ManualHold,
    FocusHold,
    ExternalHold,
    NoNudgesScheduled,
    Scheduled,
}

public enum QuickPanelPrimaryAction
{
    Resume,
    EndFocus,
    OpenSettings,
    StretchNow,
}

public readonly record struct QuickPanelControlState(
    bool Visible,
    bool Enabled,
    bool IsPrimary,
    string? LabelKey,
    string? DisabledReasonKey)
{
    public static readonly QuickPanelControlState Hidden = new(false, false, false, null, null);

    public static QuickPanelControlState Active(string? labelKey = null, bool isPrimary = false) =>
        new(true, true, isPrimary, labelKey, null);

    public static QuickPanelControlState Disabled(string reasonKey, string? labelKey = null, bool visible = true) =>
        new(visible, false, false, labelKey, reasonKey);
}

public sealed record QuickPanelInput(
    (NudgeKind Kind, DateTimeOffset At)? NextDue,
    bool HasManualHold,
    bool HasFocusHold,
    IReadOnlyList<string> HoldReasons,
    bool SoundSettingAvailable,
    bool SoundsEnabled);

public sealed record QuickPanelState(
    QuickPanelStatusKind Kind,
    string StatusKey,
    bool ShowHoldReasons,
    QuickPanelPrimaryAction PrimaryAction,
    QuickPanelControlState StretchButton,
    QuickPanelControlState EyeBreakButton,
    QuickPanelControlState PauseResumeButton,
    QuickPanelControlState OpenMainLink,
    QuickPanelControlState SoundToggle)
{
    public static QuickPanelState Evaluate(QuickPanelInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        var reasons = input.HoldReasons ?? [];
        var soundToggle = input.SoundSettingAvailable
            ? QuickPanelControlState.Active(input.SoundsEnabled ? "Home_SoundsOn" : "Home_SoundsOff")
            : QuickPanelControlState.Hidden;

        var eyeButton = QuickPanelControlState.Active("Quick_EyeButton");

        if (input.HasManualHold)
        {
            return new QuickPanelState(
                Kind: QuickPanelStatusKind.ManualHold,
                StatusKey: "Quick_Status_Paused",
                ShowHoldReasons: reasons.Count > 0,
                PrimaryAction: QuickPanelPrimaryAction.Resume,
                StretchButton: QuickPanelControlState.Active("Quick_StretchButton"),
                EyeBreakButton: eyeButton,
                PauseResumeButton: QuickPanelControlState.Active("Common_Resume", isPrimary: true),
                OpenMainLink: QuickPanelControlState.Active("Quick_OpenMain"),
                SoundToggle: soundToggle);
        }

        if (input.HasFocusHold)
        {
            return new QuickPanelState(
                Kind: QuickPanelStatusKind.FocusHold,
                StatusKey: "Quick_Status_Focus",
                ShowHoldReasons: reasons.Count > 0,
                PrimaryAction: QuickPanelPrimaryAction.EndFocus,
                StretchButton: QuickPanelControlState.Active("Quick_StretchButton"),
                EyeBreakButton: eyeButton,
                PauseResumeButton: QuickPanelControlState.Active("Quick_EndFocus", isPrimary: true),
                OpenMainLink: QuickPanelControlState.Active("Quick_OpenMain"),
                SoundToggle: soundToggle);
        }

        if (reasons.Count > 0)
        {
            return new QuickPanelState(
                Kind: QuickPanelStatusKind.ExternalHold,
                StatusKey: "Quick_Status_ExternalHold",
                ShowHoldReasons: true,
                PrimaryAction: QuickPanelPrimaryAction.StretchNow,
                StretchButton: QuickPanelControlState.Active("Quick_StretchButton", isPrimary: true),
                EyeBreakButton: eyeButton,
                PauseResumeButton: QuickPanelControlState.Active("Common_Pause30"),
                OpenMainLink: QuickPanelControlState.Active("Quick_OpenMain"),
                SoundToggle: soundToggle);
        }

        if (input.NextDue is null)
        {
            return new QuickPanelState(
                Kind: QuickPanelStatusKind.NoNudgesScheduled,
                StatusKey: "Quick_Status_NoNudges",
                ShowHoldReasons: false,
                PrimaryAction: QuickPanelPrimaryAction.OpenSettings,
                StretchButton: QuickPanelControlState.Active("Quick_StretchButton"),
                EyeBreakButton: eyeButton,
                PauseResumeButton: QuickPanelControlState.Disabled("Quick_PauseDisabled_NoNudges", labelKey: "Common_Pause30"),
                OpenMainLink: QuickPanelControlState.Active("Quick_OpenSettings", isPrimary: true),
                SoundToggle: soundToggle);
        }

        return new QuickPanelState(
            Kind: QuickPanelStatusKind.Scheduled,
            StatusKey: "Quick_Status_Scheduled",
            ShowHoldReasons: false,
            PrimaryAction: QuickPanelPrimaryAction.StretchNow,
            StretchButton: QuickPanelControlState.Active("Quick_StretchButton", isPrimary: true),
            EyeBreakButton: eyeButton,
            PauseResumeButton: QuickPanelControlState.Active("Common_Pause30"),
            OpenMainLink: QuickPanelControlState.Active("Quick_OpenMain"),
            SoundToggle: soundToggle);
    }
}
