namespace DeskPal.Core;

public enum ApprovalCardStatusKind
{
    Idle,
    Quitting,
    InvalidRequest,
    AwaitingDecision,
    SystemInterrupted,
    Allowed,
    Declined,
}

public enum ApprovalCardPrimaryAction
{
    None,
    Allow,
    Decline,
}

public readonly record struct ApprovalCardControlState(
    bool Visible,
    bool Enabled,
    bool IsPrimary,
    string? LabelKey,
    string? DisabledReasonKey)
{
    public static readonly ApprovalCardControlState Hidden = new(false, false, false, null, null);

    public static ApprovalCardControlState Active(string labelKey, bool isPrimary = false) =>
        new(true, true, isPrimary, labelKey, null);

    public static ApprovalCardControlState Disabled(string reasonKey, string labelKey, bool visible = true) =>
        new(visible, false, false, labelKey, reasonKey);
}

public sealed record ApprovalCardInput(
    bool HasRequest,
    bool IsQuitting,
    bool IsAnswered,
    bool? Decision,
    bool SystemInterrupted,
    string? AppName,
    string? Detail);

public sealed record ApprovalCardState(
    ApprovalCardStatusKind Kind,
    string StatusKey,
    ApprovalCardPrimaryAction PrimaryAction,
    bool IsVisible,
    string CallerName,
    bool ShowDetail,
    string DetailText,
    bool CanDismissAsDecline,
    bool EscapeDeclines,
    bool EnterActivatesAllow,
    bool? EffectiveDecision,
    ApprovalCardControlState AllowButton,
    ApprovalCardControlState NotNowButton)
{
    public const string AllowLabelKey = "Approval_Allow";
    public const string NotNowLabelKey = "Approval_NotNow";

    public static ApprovalCardState Evaluate(ApprovalCardInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        var callerName = string.IsNullOrWhiteSpace(input.AppName) ? string.Empty : input.AppName.Trim();
        var detailText = string.IsNullOrWhiteSpace(input.Detail) ? string.Empty : input.Detail.Trim();
        var hasDetail = detailText.Length > 0;

        if (input.IsQuitting)
        {
            return new ApprovalCardState(
                Kind: ApprovalCardStatusKind.Quitting,
                StatusKey: "ApprovalCard_Status_Quitting",
                PrimaryAction: ApprovalCardPrimaryAction.None,
                IsVisible: false,
                CallerName: callerName,
                ShowDetail: false,
                DetailText: string.Empty,
                CanDismissAsDecline: false,
                EscapeDeclines: false,
                EnterActivatesAllow: false,
                EffectiveDecision: null,
                AllowButton: ApprovalCardControlState.Hidden,
                NotNowButton: ApprovalCardControlState.Hidden);
        }

        if (!input.HasRequest)
        {
            return new ApprovalCardState(
                Kind: ApprovalCardStatusKind.Idle,
                StatusKey: "ApprovalCard_Status_Idle",
                PrimaryAction: ApprovalCardPrimaryAction.None,
                IsVisible: false,
                CallerName: string.Empty,
                ShowDetail: false,
                DetailText: string.Empty,
                CanDismissAsDecline: false,
                EscapeDeclines: false,
                EnterActivatesAllow: false,
                EffectiveDecision: null,
                AllowButton: ApprovalCardControlState.Hidden,
                NotNowButton: ApprovalCardControlState.Hidden);
        }

        if (input.IsAnswered)
        {
            var allowed = input.Decision == true;
            return new ApprovalCardState(
                Kind: allowed ? ApprovalCardStatusKind.Allowed : ApprovalCardStatusKind.Declined,
                StatusKey: allowed ? "ApprovalCard_Status_Allowed" : "ApprovalCard_Status_Declined",
                PrimaryAction: ApprovalCardPrimaryAction.None,
                IsVisible: false,
                CallerName: callerName,
                ShowDetail: false,
                DetailText: string.Empty,
                CanDismissAsDecline: false,
                EscapeDeclines: false,
                EnterActivatesAllow: false,
                EffectiveDecision: allowed,
                AllowButton: ApprovalCardControlState.Hidden,
                NotNowButton: ApprovalCardControlState.Hidden);
        }

        if (input.SystemInterrupted)
        {
            return new ApprovalCardState(
                Kind: ApprovalCardStatusKind.SystemInterrupted,
                StatusKey: "ApprovalCard_Status_SystemInterrupted",
                PrimaryAction: ApprovalCardPrimaryAction.None,
                IsVisible: false,
                CallerName: callerName,
                ShowDetail: false,
                DetailText: string.Empty,
                CanDismissAsDecline: false,
                EscapeDeclines: false,
                EnterActivatesAllow: false,
                EffectiveDecision: false,
                AllowButton: ApprovalCardControlState.Hidden,
                NotNowButton: ApprovalCardControlState.Hidden);
        }

        if (callerName.Length == 0)
        {
            return new ApprovalCardState(
                Kind: ApprovalCardStatusKind.InvalidRequest,
                StatusKey: "ApprovalCard_Status_InvalidRequest",
                PrimaryAction: ApprovalCardPrimaryAction.Decline,
                IsVisible: true,
                CallerName: string.Empty,
                ShowDetail: hasDetail,
                DetailText: detailText,
                CanDismissAsDecline: true,
                EscapeDeclines: true,
                EnterActivatesAllow: false,
                EffectiveDecision: null,
                AllowButton: ApprovalCardControlState.Disabled("ApprovalCard_Reason_MissingCallerName", AllowLabelKey),
                NotNowButton: ApprovalCardControlState.Active(NotNowLabelKey, isPrimary: true));
        }

        return new ApprovalCardState(
            Kind: ApprovalCardStatusKind.AwaitingDecision,
            StatusKey: "ApprovalCard_Status_AwaitingDecision",
            PrimaryAction: ApprovalCardPrimaryAction.Allow,
            IsVisible: true,
            CallerName: callerName,
            ShowDetail: hasDetail,
            DetailText: detailText,
            CanDismissAsDecline: true,
            EscapeDeclines: true,
            EnterActivatesAllow: false,
            EffectiveDecision: null,
            AllowButton: ApprovalCardControlState.Active(AllowLabelKey, isPrimary: true),
            NotNowButton: ApprovalCardControlState.Active(NotNowLabelKey));
    }
}
