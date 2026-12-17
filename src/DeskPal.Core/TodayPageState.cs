namespace DeskPal.Core;

public enum TodayNextUpKind
{
    ManualHold,
    FocusHold,
    ExternalHold,
    NoNudgesScheduled,
    Scheduled,
}

public enum TodayPrimaryAction
{
    None,
    Resume,
    EndFocus,
    OpenSettings,
}

public readonly record struct TodayControlState(
    bool Visible,
    bool Enabled,
    bool IsPrimary,
    string? DisabledReasonKey)
{
    public static readonly TodayControlState Hidden = new(false, false, false, null);

    public static TodayControlState Active(bool isPrimary = false) =>
        new(true, true, isPrimary, null);

    public static TodayControlState Disabled(string reasonKey, bool visible = true) =>
        new(visible, false, false, reasonKey);
}

public sealed record TodayPageInput(
    (NudgeKind Kind, DateTimeOffset At)? NextDue,
    bool HasManualHold,
    bool HasFocusHold,
    IReadOnlyList<string> HoldReasons,
    int StretchesToday,
    int EyeBreaksToday,
    int WalksToday);

public sealed record TodayPageState(
    TodayNextUpKind Kind,
    string StatusKey,
    bool ShowHoldReasons,
    TodayPrimaryAction PrimaryAction,
    TodayControlState ResumeButton,
    TodayControlState EndFocusButton,
    TodayControlState OpenSettingsButton,
    bool ShowActionsBar,
    bool ShowEmptyState,
    TodayControlState EmptyStretchButton)
{
    public static TodayPageState Evaluate(TodayPageInput input)
    {
        var totalDone = Math.Max(0, input.StretchesToday)
            + Math.Max(0, input.EyeBreaksToday)
            + Math.Max(0, input.WalksToday);
        var showEmpty = totalDone == 0;
        var emptyStretch = showEmpty
            ? TodayControlState.Active(isPrimary: true)
            : TodayControlState.Hidden;

        if (input.HasManualHold)
        {
            return new TodayPageState(
                Kind: TodayNextUpKind.ManualHold,
                StatusKey: "Today_Status_Paused",
                ShowHoldReasons: input.HoldReasons.Count > 0,
                PrimaryAction: TodayPrimaryAction.Resume,
                ResumeButton: TodayControlState.Active(isPrimary: !showEmpty),
                EndFocusButton: TodayControlState.Hidden,
                OpenSettingsButton: TodayControlState.Hidden,
                ShowActionsBar: true,
                ShowEmptyState: showEmpty,
                EmptyStretchButton: emptyStretch);
        }

        if (input.HasFocusHold)
        {
            return new TodayPageState(
                Kind: TodayNextUpKind.FocusHold,
                StatusKey: "Today_Status_Focus",
                ShowHoldReasons: input.HoldReasons.Count > 0,
                PrimaryAction: TodayPrimaryAction.EndFocus,
                ResumeButton: TodayControlState.Hidden,
                EndFocusButton: TodayControlState.Active(isPrimary: !showEmpty),
                OpenSettingsButton: TodayControlState.Hidden,
                ShowActionsBar: true,
                ShowEmptyState: showEmpty,
                EmptyStretchButton: emptyStretch);
        }

        if (input.HoldReasons.Count > 0)
        {
            return new TodayPageState(
                Kind: TodayNextUpKind.ExternalHold,
                StatusKey: "Today_Status_ExternalHold",
                ShowHoldReasons: true,
                PrimaryAction: TodayPrimaryAction.None,
                ResumeButton: TodayControlState.Hidden,
                EndFocusButton: TodayControlState.Hidden,
                OpenSettingsButton: TodayControlState.Hidden,
                ShowActionsBar: false,
                ShowEmptyState: showEmpty,
                EmptyStretchButton: emptyStretch);
        }

        if (input.NextDue is null)
        {
            return new TodayPageState(
                Kind: TodayNextUpKind.NoNudgesScheduled,
                StatusKey: "Today_Status_NoNudges",
                ShowHoldReasons: false,
                PrimaryAction: TodayPrimaryAction.OpenSettings,
                ResumeButton: TodayControlState.Hidden,
                EndFocusButton: TodayControlState.Hidden,
                OpenSettingsButton: TodayControlState.Active(isPrimary: !showEmpty),
                ShowActionsBar: true,
                ShowEmptyState: showEmpty,
                EmptyStretchButton: emptyStretch);
        }

        return new TodayPageState(
            Kind: TodayNextUpKind.Scheduled,
            StatusKey: "Today_Status_Scheduled",
            ShowHoldReasons: false,
            PrimaryAction: TodayPrimaryAction.None,
            ResumeButton: TodayControlState.Hidden,
            EndFocusButton: TodayControlState.Hidden,
            OpenSettingsButton: TodayControlState.Hidden,
            ShowActionsBar: false,
            ShowEmptyState: showEmpty,
            EmptyStretchButton: emptyStretch);
    }
}
