namespace DeskPal.Core;

public enum EyeCuePillStatusKind
{
    Idle,
    CountingDown,
    FadingOut,
    CompletedByUser,
    FadedOut,
}

public enum EyeCuePillPrimaryAction
{
    None,
    Dismiss,
}

public readonly record struct EyeCuePillControlState(
    bool Visible,
    bool Enabled,
    bool IsPrimary,
    string? LabelKey,
    string? DisabledReasonKey)
{
    public static readonly EyeCuePillControlState Hidden = new(false, false, false, null, null);

    public static EyeCuePillControlState Active(string labelKey, bool isPrimary = false) =>
        new(true, true, isPrimary, labelKey, null);

    public static EyeCuePillControlState Disabled(string reasonKey, string labelKey, bool visible = true) =>
        new(visible, false, false, labelKey, reasonKey);
}

public sealed record EyeCuePillInput(
    bool IsActive,
    bool IsFading,
    bool IsFinished,
    bool? DismissedByUser,
    TimeSpan Remaining,
    TimeSpan TotalDuration,
    bool ReducedMotion = false);

public sealed record EyeCuePillState(
    EyeCuePillStatusKind Kind,
    string StatusKey,
    EyeCuePillPrimaryAction PrimaryAction,
    bool IsVisible,
    bool IsTimerRunning,
    bool IsFadingOut,
    bool ShouldAnimateFade,
    int RemainingSeconds,
    double ProgressPercent,
    bool PointerDismissEnabled,
    bool? EffectiveDismissedByUser,
    EyeCuePillControlState PillButton)
{
    public const int DefaultDurationSeconds = 20;
    public const string PillLabelKey = "Eye_Pill";

    public static EyeCuePillState Evaluate(EyeCuePillInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        if (input.IsFinished)
        {
            var dismissedByUser = input.DismissedByUser == true;
            return new EyeCuePillState(
                Kind: dismissedByUser ? EyeCuePillStatusKind.CompletedByUser : EyeCuePillStatusKind.FadedOut,
                StatusKey: dismissedByUser ? "EyeCuePill_Status_CompletedByUser" : "EyeCuePill_Status_FadedOut",
                PrimaryAction: EyeCuePillPrimaryAction.None,
                IsVisible: false,
                IsTimerRunning: false,
                IsFadingOut: false,
                ShouldAnimateFade: false,
                RemainingSeconds: 0,
                ProgressPercent: 0.0,
                PointerDismissEnabled: false,
                EffectiveDismissedByUser: dismissedByUser,
                PillButton: EyeCuePillControlState.Hidden);
        }

        if (!input.IsActive)
        {
            return new EyeCuePillState(
                Kind: EyeCuePillStatusKind.Idle,
                StatusKey: "EyeCuePill_Status_Idle",
                PrimaryAction: EyeCuePillPrimaryAction.None,
                IsVisible: false,
                IsTimerRunning: false,
                IsFadingOut: false,
                ShouldAnimateFade: false,
                RemainingSeconds: 0,
                ProgressPercent: 0.0,
                PointerDismissEnabled: false,
                EffectiveDismissedByUser: null,
                PillButton: EyeCuePillControlState.Hidden);
        }

        if (input.IsFading || input.Remaining <= TimeSpan.Zero)
        {
            return new EyeCuePillState(
                Kind: EyeCuePillStatusKind.FadingOut,
                StatusKey: "EyeCuePill_Status_FadingOut",
                PrimaryAction: EyeCuePillPrimaryAction.Dismiss,
                IsVisible: true,
                IsTimerRunning: false,
                IsFadingOut: true,
                ShouldAnimateFade: !input.ReducedMotion,
                RemainingSeconds: 0,
                ProgressPercent: 0.0,
                PointerDismissEnabled: true,
                EffectiveDismissedByUser: null,
                PillButton: EyeCuePillControlState.Active(PillLabelKey, isPrimary: true));
        }

        var effectiveTotalMs = input.TotalDuration > TimeSpan.Zero
            ? input.TotalDuration.TotalMilliseconds
            : DefaultDurationSeconds * 1000.0;
        var clampedRemainingMs = Math.Clamp(input.Remaining.TotalMilliseconds, 0.0, effectiveTotalMs);
        var remainingSeconds = (int)Math.Ceiling(clampedRemainingMs / 1000.0);
        var progressPercent = Math.Clamp(100.0 * clampedRemainingMs / effectiveTotalMs, 0.0, 100.0);

        return new EyeCuePillState(
            Kind: EyeCuePillStatusKind.CountingDown,
            StatusKey: "EyeCuePill_Status_CountingDown",
            PrimaryAction: EyeCuePillPrimaryAction.Dismiss,
            IsVisible: true,
            IsTimerRunning: true,
            IsFadingOut: false,
            ShouldAnimateFade: false,
            RemainingSeconds: remainingSeconds,
            ProgressPercent: progressPercent,
            PointerDismissEnabled: true,
            EffectiveDismissedByUser: null,
            PillButton: EyeCuePillControlState.Active(PillLabelKey, isPrimary: true));
    }
}
