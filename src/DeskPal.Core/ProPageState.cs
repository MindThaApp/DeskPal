namespace DeskPal.Core;

public enum ProPageKind
{
    LicenceUnavailable,
    Working,
    Owned,
    StoreRequired,
    FreeTrialAvailable,
    TrialActive,
    TrialLastDay,
    TrialEnded,
}

public enum ProPagePrimaryAction
{
    None,
    StartTrial,
    Buy,
    OpenStore,
}

public readonly record struct ProPageControlState(
    bool Visible,
    bool Enabled,
    bool IsPrimary,
    string? DisabledReasonKey)
{
    public static readonly ProPageControlState Hidden = new(false, false, false, null);

    public static ProPageControlState Active(bool isPrimary = false) =>
        new(true, true, isPrimary, null);

    public static ProPageControlState Disabled(string reasonKey, bool visible = true) =>
        new(visible, false, false, reasonKey);
}

public sealed record ProPageInput(
    bool HasLicence,
    ProState LicenceState,
    bool IsPackaged,
    bool IsWorking,
    bool SummaryDue,
    bool SummaryDismissed);

public sealed record ProPageState(
    ProPageKind Kind,
    string StatusKey,
    int? StatusFormatArg,
    bool ShowSummary,
    bool ShowStatusLine,
    bool ShowBusy,
    ProPagePrimaryAction PrimaryAction,
    ProPageControlState TryButton,
    ProPageControlState BuyButton,
    ProPageControlState RestoreButton,
    ProPageControlState OpenStoreButton)
{
    public static ProPageState Evaluate(ProPageInput input)
    {
        if (!input.HasLicence)
        {
            return new ProPageState(
                Kind: ProPageKind.LicenceUnavailable,
                StatusKey: "Pro_Status_Unavailable",
                StatusFormatArg: null,
                ShowSummary: false,
                ShowStatusLine: true,
                ShowBusy: false,
                PrimaryAction: ProPagePrimaryAction.None,
                TryButton: ProPageControlState.Hidden,
                BuyButton: ProPageControlState.Hidden,
                RestoreButton: ProPageControlState.Hidden,
                OpenStoreButton: ProPageControlState.Hidden);
        }

        var state = input.LicenceState;
        if (state.Tier == ProTier.Owned)
        {
            return new ProPageState(
                Kind: ProPageKind.Owned,
                StatusKey: "Pro_Status_Owned",
                StatusFormatArg: null,
                ShowSummary: false,
                ShowStatusLine: true,
                ShowBusy: false,
                PrimaryAction: ProPagePrimaryAction.None,
                TryButton: ProPageControlState.Hidden,
                BuyButton: ProPageControlState.Hidden,
                RestoreButton: ProPageControlState.Hidden,
                OpenStoreButton: ProPageControlState.Hidden);
        }

        if (input.IsWorking)
        {
            return new ProPageState(
                Kind: ProPageKind.Working,
                StatusKey: "Pro_Status_Working",
                StatusFormatArg: null,
                ShowSummary: false,
                ShowStatusLine: true,
                ShowBusy: true,
                PrimaryAction: ProPagePrimaryAction.None,
                TryButton: state.CanStartTrial
                    ? ProPageControlState.Disabled("Pro_Tip_Working")
                    : ProPageControlState.Hidden,
                BuyButton: input.IsPackaged
                    ? ProPageControlState.Disabled("Pro_Tip_Working")
                    : ProPageControlState.Hidden,
                RestoreButton: input.IsPackaged
                    ? ProPageControlState.Disabled("Pro_Tip_Working")
                    : ProPageControlState.Hidden,
                OpenStoreButton: !input.IsPackaged
                    ? ProPageControlState.Disabled("Pro_Tip_Working")
                    : ProPageControlState.Hidden);
        }

        var showSummary = input.SummaryDue && !input.SummaryDismissed;

        if (!input.IsPackaged)
        {
            return new ProPageState(
                Kind: ProPageKind.StoreRequired,
                StatusKey: "Pro_Msg_NoStore",
                StatusFormatArg: null,
                ShowSummary: showSummary,
                ShowStatusLine: !showSummary,
                ShowBusy: false,
                PrimaryAction: ProPagePrimaryAction.OpenStore,
                TryButton: state.CanStartTrial
                    ? ProPageControlState.Active(isPrimary: false)
                    : ProPageControlState.Hidden,
                BuyButton: ProPageControlState.Hidden,
                RestoreButton: ProPageControlState.Hidden,
                OpenStoreButton: ProPageControlState.Active(isPrimary: true));
        }

        if (state.Tier == ProTier.Trial)
        {
            var isLastDay = state.TrialDaysLeft <= 1;
            return new ProPageState(
                Kind: isLastDay ? ProPageKind.TrialLastDay : ProPageKind.TrialActive,
                StatusKey: isLastDay ? "Pro_Status_TrialLastDay" : "Pro_Status_Trial",
                StatusFormatArg: isLastDay ? null : state.TrialDaysLeft,
                ShowSummary: false,
                ShowStatusLine: true,
                ShowBusy: false,
                PrimaryAction: ProPagePrimaryAction.Buy,
                TryButton: ProPageControlState.Hidden,
                BuyButton: ProPageControlState.Active(isPrimary: true),
                RestoreButton: ProPageControlState.Active(isPrimary: false),
                OpenStoreButton: ProPageControlState.Hidden);
        }

        if (state.TrialUsed)
        {
            return new ProPageState(
                Kind: ProPageKind.TrialEnded,
                StatusKey: "Pro_Status_TrialEnded",
                StatusFormatArg: null,
                ShowSummary: showSummary,
                ShowStatusLine: !showSummary,
                ShowBusy: false,
                PrimaryAction: ProPagePrimaryAction.Buy,
                TryButton: ProPageControlState.Hidden,
                BuyButton: ProPageControlState.Active(isPrimary: true),
                RestoreButton: ProPageControlState.Active(isPrimary: false),
                OpenStoreButton: ProPageControlState.Hidden);
        }

        return new ProPageState(
            Kind: ProPageKind.FreeTrialAvailable,
            StatusKey: "Pro_Status_Free",
            StatusFormatArg: null,
            ShowSummary: false,
            ShowStatusLine: true,
            ShowBusy: false,
            PrimaryAction: ProPagePrimaryAction.StartTrial,
            TryButton: ProPageControlState.Active(isPrimary: true),
            BuyButton: ProPageControlState.Active(isPrimary: false),
            RestoreButton: ProPageControlState.Active(isPrimary: false),
            OpenStoreButton: ProPageControlState.Hidden);
    }
}
