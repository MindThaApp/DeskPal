using DeskPal.Core;

namespace DeskPal.Core.Tests;

public class WhatsNewWindowStateTests
{
    private static WhatsNewWindowInput DefaultInput(
        bool isOpen = false,
        bool isAlreadyOpen = false,
        bool isManualOpen = false,
        bool isQuitting = false,
        string? seenVersion = "1.0.0",
        string? currentVersion = "1.1.0",
        bool firstRunShown = true,
        bool canNavigate = true,
        bool canOpenTour = true,
        bool hasCompletedFirstFit = false,
        IReadOnlyList<WhatsNewCard>? cards = null) =>
        new(
            IsOpen: isOpen,
            IsAlreadyOpen: isAlreadyOpen,
            IsManualOpen: isManualOpen,
            IsQuitting: isQuitting,
            SeenVersion: seenVersion,
            CurrentVersion: currentVersion,
            FirstRunShown: firstRunShown,
            CanNavigate: canNavigate,
            CanOpenTour: canOpenTour,
            HasCompletedFirstFit: hasCompletedFirstFit,
            Cards: cards);

    [Fact]
    public void Evaluate_throws_on_null_input()
    {
        Assert.Throws<ArgumentNullException>(() => WhatsNewWindowState.Evaluate(null!));
    }

    [Fact]
    public void Quitting_takes_precedence_and_disables_all_controls()
    {
        var state = WhatsNewWindowState.Evaluate(DefaultInput(
            isOpen: true,
            isAlreadyOpen: true,
            isManualOpen: true,
            isQuitting: true));

        Assert.Equal(WhatsNewStatusKind.Quitting, state.Kind);
        Assert.Equal(WhatsNewWindowState.StatusQuittingKey, state.StatusKey);
        Assert.Equal(WhatsNewPrimaryAction.None, state.PrimaryAction);
        Assert.False(state.IsVisible);
        Assert.False(state.ShouldOpenWindow);
        Assert.False(state.ShouldActivateExisting);
        Assert.False(state.ShouldStartFitTimer);
        Assert.False(state.ShouldCenterOnFit);
        Assert.False(state.EnterActivatesDone);
        Assert.False(state.EscapeCloses);
        Assert.Empty(state.Cards);
        Assert.False(state.DoneButton.Visible);
        Assert.False(state.DoneButton.Enabled);
        Assert.Equal(WhatsNewWindowState.ReasonQuittingKey, state.DoneButton.DisabledReasonKey);
        Assert.Equal(WhatsNewControlState.Hidden, state.TourButton);
    }

    [Fact]
    public void AlreadyOpen_activates_existing_window_without_opening_second()
    {
        var state = WhatsNewWindowState.Evaluate(DefaultInput(
            isOpen: false,
            isAlreadyOpen: true,
            isManualOpen: true));

        Assert.Equal(WhatsNewStatusKind.AlreadyOpen, state.Kind);
        Assert.Equal(WhatsNewWindowState.StatusAlreadyOpenKey, state.StatusKey);
        Assert.Equal(WhatsNewPrimaryAction.ActivateExisting, state.PrimaryAction);
        Assert.True(state.IsVisible);
        Assert.False(state.ShouldOpenWindow);
        Assert.True(state.ShouldActivateExisting);
        Assert.False(state.ShouldStartFitTimer);
        Assert.Empty(state.Cards);
        Assert.Equal(WhatsNewControlState.Hidden, state.DoneButton);
        Assert.Equal(WhatsNewControlState.Hidden, state.TourButton);
    }

    [Theory]
    [InlineData("1.1.0", "1.1.0", true)]
    [InlineData("1.0.0", "1.1.0", false)]
    [InlineData("", "1.1.0", false)]
    public void Hidden_when_not_open_not_manual_and_plan_says_not_to_show(
        string seenVersion,
        string currentVersion,
        bool firstRunShown)
    {
        var state = WhatsNewWindowState.Evaluate(DefaultInput(
            isOpen: false,
            isManualOpen: false,
            seenVersion: seenVersion,
            currentVersion: currentVersion,
            firstRunShown: firstRunShown));

        Assert.Equal(WhatsNewStatusKind.Hidden, state.Kind);
        Assert.Equal(WhatsNewWindowState.StatusHiddenKey, state.StatusKey);
        Assert.Equal(WhatsNewPrimaryAction.None, state.PrimaryAction);
        Assert.False(state.IsVisible);
        Assert.False(state.ShouldOpenWindow);
        Assert.False(state.ShouldStartFitTimer);
        Assert.Empty(state.Cards);
        Assert.Equal(WhatsNewControlState.Hidden, state.DoneButton);
        Assert.Equal(WhatsNewControlState.Hidden, state.TourButton);
    }

    [Fact]
    public void Ready_on_new_version_after_first_run_uses_default_plan_cards()
    {
        var state = WhatsNewWindowState.Evaluate(DefaultInput(
            isOpen: false,
            seenVersion: "1.0.0",
            currentVersion: "1.1.0",
            firstRunShown: true));

        Assert.Equal(WhatsNewStatusKind.Ready, state.Kind);
        Assert.Equal(WhatsNewWindowState.StatusReadyKey, state.StatusKey);
        Assert.Equal(WhatsNewPrimaryAction.Done, state.PrimaryAction);
        Assert.True(state.IsVisible);
        Assert.True(state.ShouldOpenWindow);
        Assert.False(state.ShouldActivateExisting);
        Assert.True(state.ShouldStartFitTimer);
        Assert.True(state.ShouldCenterOnFit);
        Assert.True(state.ShowFixedGroup);
        Assert.True(state.ShowNewGroup);
        Assert.True(state.ShowThanksFooter);
        Assert.True(state.EnterActivatesDone);
        Assert.True(state.EscapeCloses);
        Assert.Equal(WhatsNewPlan.Cards.Count, state.Cards.Count);

        Assert.True(state.DoneButton.Visible);
        Assert.True(state.DoneButton.Enabled);
        Assert.True(state.DoneButton.IsPrimary);
        Assert.Equal(WhatsNewWindowState.DoneLabelKey, state.DoneButton.LabelKey);

        Assert.True(state.TourButton.Visible);
        Assert.True(state.TourButton.Enabled);
        Assert.False(state.TourButton.IsPrimary);
        Assert.Equal(WhatsNewWindowState.TourLabelKey, state.TourButton.LabelKey);
        Assert.Equal(WhatsNewWindowState.TourTooltipKey, state.TourButton.TooltipKey);
    }

    [Fact]
    public void Manual_open_shows_even_when_version_already_seen_or_first_run_incomplete()
    {
        var state = WhatsNewWindowState.Evaluate(DefaultInput(
            isOpen: false,
            isManualOpen: true,
            seenVersion: "1.1.0",
            currentVersion: "1.1.0",
            firstRunShown: false));

        Assert.Equal(WhatsNewStatusKind.Ready, state.Kind);
        Assert.True(state.IsVisible);
        Assert.True(state.ShouldOpenWindow);
    }

    [Fact]
    public void Open_window_does_not_request_opening_again_and_stops_centering_after_first_fit()
    {
        var state = WhatsNewWindowState.Evaluate(DefaultInput(
            isOpen: true,
            hasCompletedFirstFit: true));

        Assert.Equal(WhatsNewStatusKind.Ready, state.Kind);
        Assert.False(state.ShouldOpenWindow);
        Assert.False(state.ShouldCenterOnFit);
    }

    [Fact]
    public void NoHighlights_when_cards_empty_still_allows_done_and_tour()
    {
        var state = WhatsNewWindowState.Evaluate(DefaultInput(
            isOpen: true,
            canOpenTour: true,
            cards: []));

        Assert.Equal(WhatsNewStatusKind.NoHighlights, state.Kind);
        Assert.Equal(WhatsNewWindowState.StatusNoHighlightsKey, state.StatusKey);
        Assert.Equal(WhatsNewPrimaryAction.Done, state.PrimaryAction);
        Assert.True(state.IsVisible);
        Assert.False(state.ShowFixedGroup);
        Assert.False(state.ShowNewGroup);
        Assert.False(state.ShowThanksFooter);
        Assert.Empty(state.Cards);
        Assert.True(state.DoneButton.Enabled);
        Assert.True(state.TourButton.Enabled);
    }

    [Fact]
    public void Tour_button_is_disabled_with_reason_when_tour_unavailable()
    {
        var state = WhatsNewWindowState.Evaluate(DefaultInput(
            isOpen: true,
            canOpenTour: false));

        Assert.True(state.TourButton.Visible);
        Assert.False(state.TourButton.Enabled);
        Assert.Equal(WhatsNewWindowState.TourLabelKey, state.TourButton.LabelKey);
        Assert.Equal(WhatsNewWindowState.TourTooltipKey, state.TourButton.TooltipKey);
        Assert.Equal(WhatsNewWindowState.ReasonTourUnavailableKey, state.TourButton.DisabledReasonKey);
    }

    [Fact]
    public void Card_group_headers_and_show_me_buttons_follow_navigation_availability()
    {
        var customCards = new List<WhatsNewCard>
        {
            new(WhatsNewGroup.Fixed, "Fix_A", null),
            new(WhatsNewGroup.Fixed, "Fix_B", "   "),
            new(WhatsNewGroup.New, "New_A", " settings "),
            new(WhatsNewGroup.New, "New_B", "pro"),
        };

        var navigable = WhatsNewWindowState.Evaluate(DefaultInput(
            isOpen: true,
            canNavigate: true,
            cards: customCards));

        Assert.Equal(4, navigable.Cards.Count);
        Assert.True(navigable.Cards[0].StartsGroup);
        Assert.Equal(WhatsNewWindowState.FixedGroupHeaderKey, navigable.Cards[0].GroupHeaderKey);
        Assert.Equal("Fix_A_Title", navigable.Cards[0].TitleKey);
        Assert.Equal("Fix_A_Body", navigable.Cards[0].BodyKey);
        Assert.Null(navigable.Cards[0].Page);
        Assert.Equal(WhatsNewControlState.Hidden, navigable.Cards[0].ShowMeButton);

        Assert.False(navigable.Cards[1].StartsGroup);
        Assert.Null(navigable.Cards[1].Page);
        Assert.Equal(WhatsNewControlState.Hidden, navigable.Cards[1].ShowMeButton);

        Assert.True(navigable.Cards[2].StartsGroup);
        Assert.Equal(WhatsNewWindowState.NewGroupHeaderKey, navigable.Cards[2].GroupHeaderKey);
        Assert.Equal("settings", navigable.Cards[2].Page);
        Assert.True(navigable.Cards[2].ShowMeButton.Visible);
        Assert.True(navigable.Cards[2].ShowMeButton.Enabled);
        Assert.Equal(WhatsNewWindowState.ShowMeLabelKey, navigable.Cards[2].ShowMeButton.LabelKey);

        Assert.False(navigable.Cards[3].StartsGroup);
        Assert.True(navigable.Cards[3].ShowMeButton.Enabled);

        var nonNavigable = WhatsNewWindowState.Evaluate(DefaultInput(
            isOpen: true,
            canNavigate: false,
            cards: customCards));

        Assert.Equal(WhatsNewControlState.Hidden, nonNavigable.Cards[0].ShowMeButton);
        Assert.True(nonNavigable.Cards[2].ShowMeButton.Visible);
        Assert.False(nonNavigable.Cards[2].ShowMeButton.Enabled);
        Assert.Equal(WhatsNewWindowState.ReasonNavigationUnavailableKey, nonNavigable.Cards[2].ShowMeButton.DisabledReasonKey);
    }

    [Fact]
    public void Every_status_kind_uses_a_unique_status_key()
    {
        var states = new[]
        {
            WhatsNewWindowState.Evaluate(DefaultInput(isOpen: false, seenVersion: "1.1.0", currentVersion: "1.1.0")),
            WhatsNewWindowState.Evaluate(DefaultInput(isAlreadyOpen: true)),
            WhatsNewWindowState.Evaluate(DefaultInput(isQuitting: true)),
            WhatsNewWindowState.Evaluate(DefaultInput(isOpen: true, cards: [])),
            WhatsNewWindowState.Evaluate(DefaultInput(isOpen: true)),
        };

        Assert.Equal(5, states.Select(s => s.Kind).Distinct().Count());
        Assert.Equal(5, states.Select(s => s.StatusKey).Distinct().Count());
    }
}
