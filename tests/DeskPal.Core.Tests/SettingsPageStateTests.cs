using DeskPal.Core;

namespace DeskPal.Core.Tests;

public sealed class SettingsPageStateTests
{
    private static SettingsPageInput BaseInput(
        bool isLoading = false,
        string? searchQuery = null,
        int matchingCardCount = 12,
        int totalCardCount = 12,
        bool movementEnabled = true,
        bool eyesEnabled = true,
        bool waterEnabled = true,
        bool walkEnabled = true,
        bool sitStandEnabled = false,
        bool areRemindersAtRecommended = true,
        bool workingHoursEnabled = true,
        bool stretchCoachAvailable = false,
        bool isDebugRun = false,
        bool isProActive = false,
        bool shareEventsWithAutomationPortal = false,
        bool allowExternalControl = false,
        double viewportWidth = 900) =>
        new(
            IsLoading: isLoading,
            SearchQuery: searchQuery,
            MatchingCardCount: matchingCardCount,
            TotalCardCount: totalCardCount,
            MovementEnabled: movementEnabled,
            EyesEnabled: eyesEnabled,
            WaterEnabled: waterEnabled,
            WalkEnabled: walkEnabled,
            SitStandEnabled: sitStandEnabled,
            AreRemindersAtRecommended: areRemindersAtRecommended,
            WorkingHoursEnabled: workingHoursEnabled,
            StretchCoachAvailable: stretchCoachAvailable,
            IsDebugRun: isDebugRun,
            IsProActive: isProActive,
            ShareEventsWithAutomationPortal: shareEventsWithAutomationPortal,
            AllowExternalControl: allowExternalControl,
            ViewportWidth: viewportWidth);

    [Fact]
    public void Evaluate_ThrowsOnNullInput()
    {
        Assert.Throws<ArgumentNullException>(() => SettingsPageState.Evaluate(null!));
    }

    [Fact]
    public void Evaluate_Loading_DisablesControlsAndHasNoPrimaryAction()
    {
        var state = SettingsPageState.Evaluate(BaseInput(
            isLoading: true,
            searchQuery: "eyes",
            stretchCoachAvailable: true,
            shareEventsWithAutomationPortal: true));

        Assert.Equal(SettingsPageStatusKind.Loading, state.Kind);
        Assert.Equal("Settings_Status_Loading", state.StatusKey);
        Assert.Equal(SettingsPagePrimaryAction.None, state.PrimaryAction);
        Assert.False(state.ShowNoMatchesPanel);
        Assert.False(state.AreWorkingHoursControlsEnabled);
        Assert.False(state.AreAutomationControlsActive);

        Assert.True(state.ClearSearchButton.Visible);
        Assert.False(state.ClearSearchButton.Enabled);
        Assert.Equal("Settings_Disabled_Loading", state.ClearSearchButton.DisabledReasonKey);

        Assert.False(state.ResetRemindersButton.Enabled);
        Assert.Equal("Settings_Disabled_Loading", state.ResetRemindersButton.DisabledReasonKey);

        Assert.False(state.WorkingHoursScheduleControls.Enabled);
        Assert.Equal("Settings_Disabled_Loading", state.WorkingHoursScheduleControls.DisabledReasonKey);

        Assert.True(state.StretchCoachControls.Visible);
        Assert.False(state.StretchCoachControls.Enabled);
        Assert.Equal("Settings_Disabled_Loading", state.StretchCoachControls.DisabledReasonKey);

        Assert.True(state.ProUpgradeButton.Visible);
        Assert.False(state.ProUpgradeButton.Enabled);
        Assert.Equal("Settings_Disabled_Loading", state.ProUpgradeButton.DisabledReasonKey);
    }

    [Fact]
    public void Evaluate_SearchNoMatches_ShowsEmptyPanelAndPrimaryClearSearch()
    {
        var state = SettingsPageState.Evaluate(BaseInput(
            searchQuery: "  zzzz  ",
            matchingCardCount: 0));

        Assert.Equal(SettingsPageStatusKind.SearchNoMatches, state.Kind);
        Assert.Equal("Settings_Status_SearchNoMatches", state.StatusKey);
        Assert.Equal(SettingsPagePrimaryAction.ClearSearch, state.PrimaryAction);
        Assert.Equal("zzzz", state.EffectiveSearchQuery);
        Assert.Equal(0, state.MatchingCardCount);
        Assert.True(state.ShowNoMatchesPanel);

        Assert.True(state.ClearSearchButton.Visible);
        Assert.True(state.ClearSearchButton.Enabled);
        Assert.True(state.ClearSearchButton.IsPrimary);
        Assert.Equal(SettingsPageState.ClearSearchLabelKey, state.ClearSearchButton.LabelKey);
    }

    [Fact]
    public void Evaluate_SearchFiltered_HidesEmptyPanelAndOffersClearSearchPrimary()
    {
        var state = SettingsPageState.Evaluate(BaseInput(
            searchQuery: "water",
            matchingCardCount: 2,
            areRemindersAtRecommended: false));

        Assert.Equal(SettingsPageStatusKind.SearchFiltered, state.Kind);
        Assert.Equal("Settings_Status_SearchFiltered", state.StatusKey);
        Assert.Equal(SettingsPagePrimaryAction.ClearSearch, state.PrimaryAction);
        Assert.Equal("water", state.EffectiveSearchQuery);
        Assert.Equal(2, state.MatchingCardCount);
        Assert.False(state.ShowNoMatchesPanel);

        Assert.True(state.ClearSearchButton.Enabled);
        Assert.True(state.ClearSearchButton.IsPrimary);
        Assert.True(state.ResetRemindersButton.Enabled);
        Assert.False(state.ResetRemindersButton.IsPrimary);
    }

    [Fact]
    public void Evaluate_AllRemindersOff_PromptsResetToRecommended()
    {
        var state = SettingsPageState.Evaluate(BaseInput(
            movementEnabled: false,
            eyesEnabled: false,
            waterEnabled: false,
            walkEnabled: false,
            sitStandEnabled: false,
            areRemindersAtRecommended: false));

        Assert.Equal(SettingsPageStatusKind.AllRemindersOff, state.Kind);
        Assert.Equal("Settings_Status_AllRemindersOff", state.StatusKey);
        Assert.Equal(SettingsPagePrimaryAction.ResetRemindersToRecommended, state.PrimaryAction);
        Assert.False(state.ClearSearchButton.Visible);

        Assert.True(state.ResetRemindersButton.Visible);
        Assert.True(state.ResetRemindersButton.Enabled);
        Assert.True(state.ResetRemindersButton.IsPrimary);
    }

    [Fact]
    public void Evaluate_Customised_PromptsResetToRecommended()
    {
        var state = SettingsPageState.Evaluate(BaseInput(
            movementEnabled: true,
            areRemindersAtRecommended: false));

        Assert.Equal(SettingsPageStatusKind.Customised, state.Kind);
        Assert.Equal("Settings_Status_Customised", state.StatusKey);
        Assert.Equal(SettingsPagePrimaryAction.ResetRemindersToRecommended, state.PrimaryAction);
        Assert.True(state.ResetRemindersButton.Enabled);
        Assert.True(state.ResetRemindersButton.IsPrimary);
    }

    [Fact]
    public void Evaluate_Recommended_DisablesResetWithReason()
    {
        var state = SettingsPageState.Evaluate(BaseInput(
            areRemindersAtRecommended: true));

        Assert.Equal(SettingsPageStatusKind.Recommended, state.Kind);
        Assert.Equal("Settings_Status_Recommended", state.StatusKey);
        Assert.Equal(SettingsPagePrimaryAction.None, state.PrimaryAction);
        Assert.False(state.ClearSearchButton.Visible);

        Assert.True(state.ResetRemindersButton.Visible);
        Assert.False(state.ResetRemindersButton.Enabled);
        Assert.Equal("Settings_Disabled_AlreadyRecommended", state.ResetRemindersButton.DisabledReasonKey);
    }

    [Fact]
    public void Evaluate_WhitespaceSearchQuery_TreatedAsEmpty()
    {
        var state = SettingsPageState.Evaluate(BaseInput(
            searchQuery: "   \t  ",
            matchingCardCount: 0));

        Assert.Equal(SettingsPageStatusKind.Recommended, state.Kind);
        Assert.Equal(string.Empty, state.EffectiveSearchQuery);
        Assert.False(state.ShowNoMatchesPanel);
        Assert.False(state.ClearSearchButton.Visible);
    }

    [Fact]
    public void Evaluate_NegativeMatchingCardCount_ClampedToZero()
    {
        var state = SettingsPageState.Evaluate(BaseInput(
            searchQuery: "test",
            matchingCardCount: -5));

        Assert.Equal(SettingsPageStatusKind.SearchNoMatches, state.Kind);
        Assert.Equal(0, state.MatchingCardCount);
    }

    [Theory]
    [InlineData(500, true)]
    [InlineData(679.9, true)]
    [InlineData(680, false)]
    [InlineData(1024, false)]
    [InlineData(0, false)]
    public void Evaluate_ResponsiveLayout_SwitchesSidebarAndPickerAtBreakpoint(double width, bool expectedNarrow)
    {
        var state = SettingsPageState.Evaluate(BaseInput(viewportWidth: width));

        Assert.Equal(expectedNarrow, state.IsNarrowLayout);
        Assert.Equal(!expectedNarrow, state.ShowSectionSidebar);
        Assert.Equal(expectedNarrow, state.ShowSectionPicker);
    }

    [Fact]
    public void Evaluate_WorkingHoursOff_DisablesScheduleControlsWithReason()
    {
        var state = SettingsPageState.Evaluate(BaseInput(workingHoursEnabled: false));

        Assert.False(state.AreWorkingHoursControlsEnabled);
        Assert.True(state.WorkingHoursScheduleControls.Visible);
        Assert.False(state.WorkingHoursScheduleControls.Enabled);
        Assert.Equal("Settings_Disabled_WorkingHoursOff", state.WorkingHoursScheduleControls.DisabledReasonKey);
    }

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(false, false, false)]
    public void Evaluate_StretchCoachVisibility_MatchesAvailabilityOrDebug(
        bool available,
        bool isDebug,
        bool expectedVisible)
    {
        var state = SettingsPageState.Evaluate(BaseInput(
            stretchCoachAvailable: available,
            isDebugRun: isDebug));

        Assert.Equal(expectedVisible, state.ShowStretchCoachSection);
        Assert.Equal(expectedVisible, state.StretchCoachControls.Visible);
        Assert.Equal(expectedVisible, state.StretchCoachControls.Enabled);
    }

    [Fact]
    public void Evaluate_ProActive_HidesUpgradeButton()
    {
        var proState = SettingsPageState.Evaluate(BaseInput(isProActive: true));
        var freeState = SettingsPageState.Evaluate(BaseInput(isProActive: false));

        Assert.False(proState.ProUpgradeButton.Visible);
        Assert.True(freeState.ProUpgradeButton.Visible);
        Assert.True(freeState.ProUpgradeButton.Enabled);
    }

    [Fact]
    public void Evaluate_AutomationControlsActive_ReflectsEitherFlag()
    {
        Assert.False(SettingsPageState.Evaluate(BaseInput(shareEventsWithAutomationPortal: false, allowExternalControl: false)).AreAutomationControlsActive);
        Assert.True(SettingsPageState.Evaluate(BaseInput(shareEventsWithAutomationPortal: true, allowExternalControl: false)).AreAutomationControlsActive);
        Assert.True(SettingsPageState.Evaluate(BaseInput(shareEventsWithAutomationPortal: false, allowExternalControl: true)).AreAutomationControlsActive);
    }

    [Fact]
    public void Evaluate_EveryStatusKindHasDistinctHonestStatusKey()
    {
        var states = new[]
        {
            SettingsPageState.Evaluate(BaseInput(isLoading: true)),
            SettingsPageState.Evaluate(BaseInput(searchQuery: "none", matchingCardCount: 0)),
            SettingsPageState.Evaluate(BaseInput(searchQuery: "eyes", matchingCardCount: 1)),
            SettingsPageState.Evaluate(BaseInput(movementEnabled: false, eyesEnabled: false, waterEnabled: false, walkEnabled: false, sitStandEnabled: false, areRemindersAtRecommended: false)),
            SettingsPageState.Evaluate(BaseInput(areRemindersAtRecommended: false)),
            SettingsPageState.Evaluate(BaseInput(areRemindersAtRecommended: true)),
        };

        var kinds = states.Select(s => s.Kind).ToHashSet();
        var keys = states.Select(s => s.StatusKey).ToHashSet();

        Assert.Equal(Enum.GetValues<SettingsPageStatusKind>().Length, kinds.Count);
        Assert.Equal(kinds.Count, keys.Count);
    }
}
