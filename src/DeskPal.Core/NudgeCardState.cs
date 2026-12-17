namespace DeskPal.Core;

public enum NudgeCardStatusKind
{
    Hidden,
    Celebrating,
    Expiring,
    UntimedActive,
    TimedReady,
    TimedInProgress,
    TimedBonusEarned,
}

public enum NudgeCardPrimaryAction
{
    None,
    Done,
}

public readonly record struct NudgeCardControlState(
    bool Visible,
    bool Enabled,
    bool IsPrimary,
    string? LabelKey,
    string? DisabledReasonKey)
{
    public static readonly NudgeCardControlState Hidden = new(false, false, false, null, null);

    public static NudgeCardControlState Active(string? labelKey = null, bool isPrimary = false) =>
        new(true, true, isPrimary, labelKey, null);

    public static NudgeCardControlState Disabled(string reasonKey, string? labelKey = null, bool visible = true) =>
        new(visible, false, false, labelKey, reasonKey);
}

public sealed record NudgeCardInput(
    bool HasNudge,
    bool IsCelebrating,
    bool IsExpiring,
    int TimedSeconds,
    bool Engaged,
    long RemainingExerciseMs,
    bool IsHovered,
    bool IsBloopBusy,
    double AutoHideFraction,
    string? HintText);

public sealed record NudgeCardState(
    NudgeCardStatusKind Kind,
    string StatusKey,
    NudgeCardPrimaryAction PrimaryAction,
    bool ShowHint,
    bool ShowCountdown,
    int CountdownRemainingSeconds,
    double CountdownProgress,
    string? BonusHintKey,
    double CompletionShare,
    bool ShowHideLine,
    bool AutoHidePaused,
    double HideLineOpacity,
    double HideLineScale,
    NudgeCardControlState DoneButton,
    NudgeCardControlState SnoozeButton,
    NudgeCardControlState MoreButton,
    NudgeCardControlState SkipItem)
{
    public const double ActiveHideLineOpacity = 0.6;
    public const double PausedHideLineOpacity = 0.25;

    public static NudgeCardState Evaluate(NudgeCardInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        var showHint = !string.IsNullOrWhiteSpace(input.HintText);
        var autoHidePaused = input.IsHovered || input.IsBloopBusy;
        var hideLineOpacity = autoHidePaused ? PausedHideLineOpacity : ActiveHideLineOpacity;
        var hideLineScale = ClampUnit(input.AutoHideFraction);

        if (input.IsCelebrating)
        {
            return new NudgeCardState(
                Kind: NudgeCardStatusKind.Celebrating,
                StatusKey: "NudgeCard_Status_Celebrating",
                PrimaryAction: NudgeCardPrimaryAction.None,
                ShowHint: showHint,
                ShowCountdown: false,
                CountdownRemainingSeconds: 0,
                CountdownProgress: 0.0,
                BonusHintKey: null,
                CompletionShare: 1.0,
                ShowHideLine: false,
                AutoHidePaused: false,
                HideLineOpacity: 0.0,
                HideLineScale: 0.0,
                DoneButton: NudgeCardControlState.Disabled("NudgeCard_Disabled_Celebrating", "Nudge_Done"),
                SnoozeButton: NudgeCardControlState.Disabled("NudgeCard_Disabled_Celebrating", "Nudge_Snooze"),
                MoreButton: NudgeCardControlState.Disabled("NudgeCard_Disabled_Celebrating", "Nudge_More"),
                SkipItem: NudgeCardControlState.Disabled("NudgeCard_Disabled_Celebrating", "Nudge_Skip", visible: false));
        }

        if (input.IsExpiring)
        {
            return new NudgeCardState(
                Kind: NudgeCardStatusKind.Expiring,
                StatusKey: "NudgeCard_Status_Expiring",
                PrimaryAction: NudgeCardPrimaryAction.None,
                ShowHint: showHint,
                ShowCountdown: false,
                CountdownRemainingSeconds: 0,
                CountdownProgress: 0.0,
                BonusHintKey: null,
                CompletionShare: 0.0,
                ShowHideLine: false,
                AutoHidePaused: false,
                HideLineOpacity: 0.0,
                HideLineScale: 0.0,
                DoneButton: NudgeCardControlState.Disabled("NudgeCard_Disabled_Expiring", "Nudge_Done"),
                SnoozeButton: NudgeCardControlState.Disabled("NudgeCard_Disabled_Expiring", "Nudge_Snooze"),
                MoreButton: NudgeCardControlState.Disabled("NudgeCard_Disabled_Expiring", "Nudge_More"),
                SkipItem: NudgeCardControlState.Disabled("NudgeCard_Disabled_Expiring", "Nudge_Skip", visible: false));
        }

        if (!input.HasNudge)
        {
            return new NudgeCardState(
                Kind: NudgeCardStatusKind.Hidden,
                StatusKey: "NudgeCard_Status_Hidden",
                PrimaryAction: NudgeCardPrimaryAction.None,
                ShowHint: false,
                ShowCountdown: false,
                CountdownRemainingSeconds: 0,
                CountdownProgress: 0.0,
                BonusHintKey: null,
                CompletionShare: 0.0,
                ShowHideLine: false,
                AutoHidePaused: false,
                HideLineOpacity: 0.0,
                HideLineScale: 0.0,
                DoneButton: NudgeCardControlState.Hidden,
                SnoozeButton: NudgeCardControlState.Hidden,
                MoreButton: NudgeCardControlState.Hidden,
                SkipItem: NudgeCardControlState.Hidden);
        }

        var doneButton = NudgeCardControlState.Active("Nudge_Done", isPrimary: true);
        var snoozeButton = NudgeCardControlState.Active("Nudge_Snooze");
        var moreButton = NudgeCardControlState.Active("Nudge_More");
        var skipItem = NudgeCardControlState.Active("Nudge_Skip");

        if (input.TimedSeconds <= 0)
        {
            return new NudgeCardState(
                Kind: NudgeCardStatusKind.UntimedActive,
                StatusKey: "NudgeCard_Status_Active",
                PrimaryAction: NudgeCardPrimaryAction.Done,
                ShowHint: showHint,
                ShowCountdown: false,
                CountdownRemainingSeconds: 0,
                CountdownProgress: 0.0,
                BonusHintKey: null,
                CompletionShare: 1.0,
                ShowHideLine: true,
                AutoHidePaused: autoHidePaused,
                HideLineOpacity: hideLineOpacity,
                HideLineScale: hideLineScale,
                DoneButton: doneButton,
                SnoozeButton: snoozeButton,
                MoreButton: moreButton,
                SkipItem: skipItem);
        }

        if (!input.Engaged)
        {
            return new NudgeCardState(
                Kind: NudgeCardStatusKind.TimedReady,
                StatusKey: "NudgeCard_Status_TimedReady",
                PrimaryAction: NudgeCardPrimaryAction.Done,
                ShowHint: showHint,
                ShowCountdown: true,
                CountdownRemainingSeconds: input.TimedSeconds,
                CountdownProgress: 0.0,
                BonusHintKey: "Nudge_BonusHint",
                CompletionShare: 0.0,
                ShowHideLine: true,
                AutoHidePaused: autoHidePaused,
                HideLineOpacity: hideLineOpacity,
                HideLineScale: hideLineScale,
                DoneButton: doneButton,
                SnoozeButton: snoozeButton,
                MoreButton: moreButton,
                SkipItem: skipItem);
        }

        var totalMs = input.TimedSeconds * 1000.0;
        var leftMs = Math.Max(0L, input.RemainingExerciseMs);
        var share = Math.Clamp(1.0 - leftMs / totalMs, 0.0, 1.0);
        var progress = 100.0 * share;
        var remainingSeconds = (int)Math.Ceiling(leftMs / 1000.0);

        if (leftMs == 0)
        {
            return new NudgeCardState(
                Kind: NudgeCardStatusKind.TimedBonusEarned,
                StatusKey: "NudgeCard_Status_TimedBonusEarned",
                PrimaryAction: NudgeCardPrimaryAction.Done,
                ShowHint: showHint,
                ShowCountdown: true,
                CountdownRemainingSeconds: 0,
                CountdownProgress: 100.0,
                BonusHintKey: "Nudge_BonusDone",
                CompletionShare: 1.0,
                ShowHideLine: true,
                AutoHidePaused: autoHidePaused,
                HideLineOpacity: hideLineOpacity,
                HideLineScale: hideLineScale,
                DoneButton: doneButton,
                SnoozeButton: snoozeButton,
                MoreButton: moreButton,
                SkipItem: skipItem);
        }

        return new NudgeCardState(
            Kind: NudgeCardStatusKind.TimedInProgress,
            StatusKey: "NudgeCard_Status_TimedInProgress",
            PrimaryAction: NudgeCardPrimaryAction.Done,
            ShowHint: showHint,
            ShowCountdown: true,
            CountdownRemainingSeconds: remainingSeconds,
            CountdownProgress: progress,
            BonusHintKey: "Nudge_BonusHint",
            CompletionShare: share,
            ShowHideLine: true,
            AutoHidePaused: autoHidePaused,
            HideLineOpacity: hideLineOpacity,
            HideLineScale: hideLineScale,
            DoneButton: doneButton,
            SnoozeButton: snoozeButton,
            MoreButton: moreButton,
            SkipItem: skipItem);
    }

    private static double ClampUnit(double value) =>
        double.IsNaN(value) || double.IsInfinity(value) ? 0.0 : Math.Clamp(value, 0.0, 1.0);
}
