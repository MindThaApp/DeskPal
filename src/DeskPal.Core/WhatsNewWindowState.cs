namespace DeskPal.Core;

public enum WhatsNewStatusKind
{
    Hidden,
    AlreadyOpen,
    Quitting,
    NoHighlights,
    Ready,
}

public enum WhatsNewPrimaryAction
{
    None,
    ActivateExisting,
    Done,
}

public readonly record struct WhatsNewControlState(
    bool Visible,
    bool Enabled,
    bool IsPrimary,
    string? LabelKey,
    string? TooltipKey,
    string? DisabledReasonKey)
{
    public static readonly WhatsNewControlState Hidden = new(false, false, false, null, null, null);

    public static WhatsNewControlState Active(string labelKey, bool isPrimary = false, string? tooltipKey = null) =>
        new(true, true, isPrimary, labelKey, tooltipKey, null);

    public static WhatsNewControlState Disabled(string reasonKey, string labelKey, string? tooltipKey = null, bool visible = true) =>
        new(visible, false, false, labelKey, tooltipKey, reasonKey);
}

public sealed record WhatsNewCardState(
    WhatsNewGroup Group,
    bool StartsGroup,
    string GroupHeaderKey,
    string Key,
    string TitleKey,
    string BodyKey,
    string? Page,
    WhatsNewControlState ShowMeButton);

public sealed record WhatsNewWindowInput(
    bool IsOpen,
    bool IsAlreadyOpen,
    bool IsManualOpen,
    bool IsQuitting,
    string? SeenVersion,
    string? CurrentVersion,
    bool FirstRunShown,
    bool CanNavigate,
    bool CanOpenTour,
    bool HasCompletedFirstFit,
    IReadOnlyList<WhatsNewCard>? Cards = null);

public sealed record WhatsNewWindowState(
    WhatsNewStatusKind Kind,
    string StatusKey,
    WhatsNewPrimaryAction PrimaryAction,
    bool IsVisible,
    bool ShouldOpenWindow,
    bool ShouldActivateExisting,
    bool ShouldStartFitTimer,
    bool ShouldCenterOnFit,
    bool ShowFixedGroup,
    bool ShowNewGroup,
    bool ShowThanksFooter,
    bool EnterActivatesDone,
    bool EscapeCloses,
    IReadOnlyList<WhatsNewCardState> Cards,
    WhatsNewControlState DoneButton,
    WhatsNewControlState TourButton)
{
    public const string TitleKey = "WhatsNew_Title";
    public const string DoneLabelKey = "WhatsNew_Done";
    public const string TourLabelKey = "Tour_Open";
    public const string TourTooltipKey = "Tour_Open_Tip";
    public const string ShowMeLabelKey = "WhatsNew_ShowMe";
    public const string FixedGroupHeaderKey = "WhatsNew_Group_Fixed";
    public const string NewGroupHeaderKey = "WhatsNew_Group_New";
    public const string ThanksKey = "WhatsNew_Thanks";

    public const string StatusHiddenKey = "WhatsNew_Status_Hidden";
    public const string StatusAlreadyOpenKey = "WhatsNew_Status_AlreadyOpen";
    public const string StatusQuittingKey = "WhatsNew_Status_Quitting";
    public const string StatusNoHighlightsKey = "WhatsNew_Status_NoHighlights";
    public const string StatusReadyKey = "WhatsNew_Status_Ready";

    public const string ReasonQuittingKey = "WhatsNew_Reason_Quitting";
    public const string ReasonNavigationUnavailableKey = "WhatsNew_Reason_NavigationUnavailable";
    public const string ReasonTourUnavailableKey = "WhatsNew_Reason_TourUnavailable";

    public static WhatsNewWindowState Evaluate(WhatsNewWindowInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        if (input.IsQuitting)
        {
            return new WhatsNewWindowState(
                Kind: WhatsNewStatusKind.Quitting,
                StatusKey: StatusQuittingKey,
                PrimaryAction: WhatsNewPrimaryAction.None,
                IsVisible: false,
                ShouldOpenWindow: false,
                ShouldActivateExisting: false,
                ShouldStartFitTimer: false,
                ShouldCenterOnFit: false,
                ShowFixedGroup: false,
                ShowNewGroup: false,
                ShowThanksFooter: false,
                EnterActivatesDone: false,
                EscapeCloses: false,
                Cards: [],
                DoneButton: WhatsNewControlState.Disabled(ReasonQuittingKey, DoneLabelKey, visible: false),
                TourButton: WhatsNewControlState.Hidden);
        }

        if (input.IsAlreadyOpen)
        {
            return new WhatsNewWindowState(
                Kind: WhatsNewStatusKind.AlreadyOpen,
                StatusKey: StatusAlreadyOpenKey,
                PrimaryAction: WhatsNewPrimaryAction.ActivateExisting,
                IsVisible: true,
                ShouldOpenWindow: false,
                ShouldActivateExisting: true,
                ShouldStartFitTimer: false,
                ShouldCenterOnFit: false,
                ShowFixedGroup: false,
                ShowNewGroup: false,
                ShowThanksFooter: false,
                EnterActivatesDone: false,
                EscapeCloses: false,
                Cards: [],
                DoneButton: WhatsNewControlState.Hidden,
                TourButton: WhatsNewControlState.Hidden);
        }

        var seen = input.SeenVersion ?? string.Empty;
        var current = input.CurrentVersion ?? string.Empty;
        var shouldShow = input.IsOpen
            || input.IsManualOpen
            || WhatsNewPlan.ShouldShow(seen, current, input.FirstRunShown);

        if (!shouldShow)
        {
            return new WhatsNewWindowState(
                Kind: WhatsNewStatusKind.Hidden,
                StatusKey: StatusHiddenKey,
                PrimaryAction: WhatsNewPrimaryAction.None,
                IsVisible: false,
                ShouldOpenWindow: false,
                ShouldActivateExisting: false,
                ShouldStartFitTimer: false,
                ShouldCenterOnFit: false,
                ShowFixedGroup: false,
                ShowNewGroup: false,
                ShowThanksFooter: false,
                EnterActivatesDone: false,
                EscapeCloses: false,
                Cards: [],
                DoneButton: WhatsNewControlState.Hidden,
                TourButton: WhatsNewControlState.Hidden);
        }

        var sourceCards = input.Cards ?? WhatsNewPlan.Cards;
        var cardStates = BuildCardStates(sourceCards, input.CanNavigate);
        var hasCards = cardStates.Count > 0;
        var showFixed = cardStates.Any(c => c.Group == WhatsNewGroup.Fixed);
        var showNew = cardStates.Any(c => c.Group == WhatsNewGroup.New);

        var doneButton = WhatsNewControlState.Active(DoneLabelKey, isPrimary: true);
        var tourButton = input.CanOpenTour
            ? WhatsNewControlState.Active(TourLabelKey, isPrimary: false, tooltipKey: TourTooltipKey)
            : WhatsNewControlState.Disabled(ReasonTourUnavailableKey, TourLabelKey, tooltipKey: TourTooltipKey);

        return new WhatsNewWindowState(
            Kind: hasCards ? WhatsNewStatusKind.Ready : WhatsNewStatusKind.NoHighlights,
            StatusKey: hasCards ? StatusReadyKey : StatusNoHighlightsKey,
            PrimaryAction: WhatsNewPrimaryAction.Done,
            IsVisible: true,
            ShouldOpenWindow: !input.IsOpen,
            ShouldActivateExisting: false,
            ShouldStartFitTimer: true,
            ShouldCenterOnFit: !input.HasCompletedFirstFit,
            ShowFixedGroup: showFixed,
            ShowNewGroup: showNew,
            ShowThanksFooter: hasCards,
            EnterActivatesDone: true,
            EscapeCloses: true,
            Cards: cardStates,
            DoneButton: doneButton,
            TourButton: tourButton);
    }

    private static IReadOnlyList<WhatsNewCardState> BuildCardStates(
        IReadOnlyList<WhatsNewCard> sourceCards,
        bool canNavigate)
    {
        if (sourceCards.Count == 0)
        {
            return [];
        }

        var result = new List<WhatsNewCardState>(sourceCards.Count);
        WhatsNewGroup? previousGroup = null;

        foreach (var card in sourceCards)
        {
            var startsGroup = previousGroup != card.Group;
            previousGroup = card.Group;

            var groupHeaderKey = card.Group == WhatsNewGroup.Fixed
                ? FixedGroupHeaderKey
                : NewGroupHeaderKey;

            var page = string.IsNullOrWhiteSpace(card.Page) ? null : card.Page.Trim();
            WhatsNewControlState showMe;
            if (page is null)
            {
                showMe = WhatsNewControlState.Hidden;
            }
            else if (canNavigate)
            {
                showMe = WhatsNewControlState.Active(ShowMeLabelKey);
            }
            else
            {
                showMe = WhatsNewControlState.Disabled(ReasonNavigationUnavailableKey, ShowMeLabelKey);
            }

            result.Add(new WhatsNewCardState(
                Group: card.Group,
                StartsGroup: startsGroup,
                GroupHeaderKey: groupHeaderKey,
                Key: card.Key,
                TitleKey: card.Key + "_Title",
                BodyKey: card.Key + "_Body",
                Page: page,
                ShowMeButton: showMe));
        }

        return result;
    }
}
