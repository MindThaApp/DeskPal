namespace DeskPal.Core;

public enum SettingsPageStatusKind
{
    Loading,
    SearchNoMatches,
    SearchFiltered,
    AllRemindersOff,
    Customised,
    Recommended,
}

public enum SettingsPagePrimaryAction
{
    None,
    ClearSearch,
    ResetRemindersToRecommended,
}

public readonly record struct SettingsControlState(
    bool Visible,
    bool Enabled,
    bool IsPrimary,
    string? LabelKey,
    string? DisabledReasonKey)
{
    public static readonly SettingsControlState Hidden = new(false, false, false, null, null);

    public static SettingsControlState Active(string labelKey, bool isPrimary = false) =>
        new(true, true, isPrimary, labelKey, null);

    public static SettingsControlState Disabled(string reasonKey, string labelKey, bool visible = true) =>
        new(visible, false, false, labelKey, reasonKey);
}

public sealed record SettingsPageInput(
    bool IsLoading,
    string? SearchQuery,
    int MatchingCardCount,
    int TotalCardCount,
    bool MovementEnabled,
    bool EyesEnabled,
    bool WaterEnabled,
    bool WalkEnabled,
    bool SitStandEnabled,
    bool AreRemindersAtRecommended,
    bool WorkingHoursEnabled,
    bool StretchCoachAvailable,
    bool IsDebugRun,
    bool IsProActive,
    bool ShareEventsWithAutomationPortal,
    bool AllowExternalControl,
    double ViewportWidth);

public sealed record SettingsPageState(
    SettingsPageStatusKind Kind,
    string StatusKey,
    SettingsPagePrimaryAction PrimaryAction,
    string EffectiveSearchQuery,
    int MatchingCardCount,
    bool ShowNoMatchesPanel,
    bool IsNarrowLayout,
    bool ShowSectionSidebar,
    bool ShowSectionPicker,
    bool ShowStretchCoachSection,
    bool AreWorkingHoursControlsEnabled,
    bool AreAutomationControlsActive,
    SettingsControlState ClearSearchButton,
    SettingsControlState ResetRemindersButton,
    SettingsControlState WorkingHoursScheduleControls,
    SettingsControlState StretchCoachControls,
    SettingsControlState ProUpgradeButton)
{
    public const double NarrowLayoutBreakpoint = 680;

    public const string ClearSearchLabelKey = "Settings_ClearSearch";
    public const string ResetRemindersLabelKey = "Settings_ResetAll";
    public const string WorkingHoursScheduleLabelKey = "Settings_Section_WorkingHours";
    public const string StretchCoachLabelKey = "Settings_Section_Stretch";
    public const string ProUpgradeLabelKey = "Pro_Upgrade";

    public static SettingsPageState Evaluate(SettingsPageInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        var query = string.IsNullOrWhiteSpace(input.SearchQuery)
            ? string.Empty
            : input.SearchQuery.Trim();
        var hasQuery = query.Length > 0;
        var matched = Math.Max(0, input.MatchingCardCount);
        var isNarrow = input.ViewportWidth > 0 && input.ViewportWidth < NarrowLayoutBreakpoint;
        var showStretch = input.StretchCoachAvailable || input.IsDebugRun;

        if (input.IsLoading)
        {
            return new SettingsPageState(
                Kind: SettingsPageStatusKind.Loading,
                StatusKey: "Settings_Status_Loading",
                PrimaryAction: SettingsPagePrimaryAction.None,
                EffectiveSearchQuery: query,
                MatchingCardCount: matched,
                ShowNoMatchesPanel: false,
                IsNarrowLayout: isNarrow,
                ShowSectionSidebar: !isNarrow,
                ShowSectionPicker: isNarrow,
                ShowStretchCoachSection: showStretch,
                AreWorkingHoursControlsEnabled: false,
                AreAutomationControlsActive: false,
                ClearSearchButton: hasQuery
                    ? SettingsControlState.Disabled("Settings_Disabled_Loading", ClearSearchLabelKey)
                    : SettingsControlState.Hidden,
                ResetRemindersButton: SettingsControlState.Disabled("Settings_Disabled_Loading", ResetRemindersLabelKey),
                WorkingHoursScheduleControls: SettingsControlState.Disabled("Settings_Disabled_Loading", WorkingHoursScheduleLabelKey),
                StretchCoachControls: showStretch
                    ? SettingsControlState.Disabled("Settings_Disabled_Loading", StretchCoachLabelKey)
                    : SettingsControlState.Hidden,
                ProUpgradeButton: input.IsProActive
                    ? SettingsControlState.Hidden
                    : SettingsControlState.Disabled("Settings_Disabled_Loading", ProUpgradeLabelKey));
        }

        var workingHoursControl = input.WorkingHoursEnabled
            ? SettingsControlState.Active(WorkingHoursScheduleLabelKey)
            : SettingsControlState.Disabled("Settings_Disabled_WorkingHoursOff", WorkingHoursScheduleLabelKey);

        var stretchControl = showStretch
            ? SettingsControlState.Active(StretchCoachLabelKey)
            : SettingsControlState.Hidden;

        var proControl = input.IsProActive
            ? SettingsControlState.Hidden
            : SettingsControlState.Active(ProUpgradeLabelKey);

        var automationActive = input.ShareEventsWithAutomationPortal || input.AllowExternalControl;

        if (hasQuery && matched == 0)
        {
            return new SettingsPageState(
                Kind: SettingsPageStatusKind.SearchNoMatches,
                StatusKey: "Settings_Status_SearchNoMatches",
                PrimaryAction: SettingsPagePrimaryAction.ClearSearch,
                EffectiveSearchQuery: query,
                MatchingCardCount: 0,
                ShowNoMatchesPanel: true,
                IsNarrowLayout: isNarrow,
                ShowSectionSidebar: !isNarrow,
                ShowSectionPicker: isNarrow,
                ShowStretchCoachSection: showStretch,
                AreWorkingHoursControlsEnabled: input.WorkingHoursEnabled,
                AreAutomationControlsActive: automationActive,
                ClearSearchButton: SettingsControlState.Active(ClearSearchLabelKey, isPrimary: true),
                ResetRemindersButton: input.AreRemindersAtRecommended
                    ? SettingsControlState.Disabled("Settings_Disabled_AlreadyRecommended", ResetRemindersLabelKey)
                    : SettingsControlState.Active(ResetRemindersLabelKey),
                WorkingHoursScheduleControls: workingHoursControl,
                StretchCoachControls: stretchControl,
                ProUpgradeButton: proControl);
        }

        if (hasQuery)
        {
            return new SettingsPageState(
                Kind: SettingsPageStatusKind.SearchFiltered,
                StatusKey: "Settings_Status_SearchFiltered",
                PrimaryAction: SettingsPagePrimaryAction.ClearSearch,
                EffectiveSearchQuery: query,
                MatchingCardCount: matched,
                ShowNoMatchesPanel: false,
                IsNarrowLayout: isNarrow,
                ShowSectionSidebar: !isNarrow,
                ShowSectionPicker: isNarrow,
                ShowStretchCoachSection: showStretch,
                AreWorkingHoursControlsEnabled: input.WorkingHoursEnabled,
                AreAutomationControlsActive: automationActive,
                ClearSearchButton: SettingsControlState.Active(ClearSearchLabelKey, isPrimary: true),
                ResetRemindersButton: input.AreRemindersAtRecommended
                    ? SettingsControlState.Disabled("Settings_Disabled_AlreadyRecommended", ResetRemindersLabelKey)
                    : SettingsControlState.Active(ResetRemindersLabelKey),
                WorkingHoursScheduleControls: workingHoursControl,
                StretchCoachControls: stretchControl,
                ProUpgradeButton: proControl);
        }

        var anyReminderOn = input.MovementEnabled
            || input.EyesEnabled
            || input.WaterEnabled
            || input.WalkEnabled
            || input.SitStandEnabled;

        if (!anyReminderOn)
        {
            return new SettingsPageState(
                Kind: SettingsPageStatusKind.AllRemindersOff,
                StatusKey: "Settings_Status_AllRemindersOff",
                PrimaryAction: SettingsPagePrimaryAction.ResetRemindersToRecommended,
                EffectiveSearchQuery: string.Empty,
                MatchingCardCount: matched,
                ShowNoMatchesPanel: false,
                IsNarrowLayout: isNarrow,
                ShowSectionSidebar: !isNarrow,
                ShowSectionPicker: isNarrow,
                ShowStretchCoachSection: showStretch,
                AreWorkingHoursControlsEnabled: input.WorkingHoursEnabled,
                AreAutomationControlsActive: automationActive,
                ClearSearchButton: SettingsControlState.Hidden,
                ResetRemindersButton: SettingsControlState.Active(ResetRemindersLabelKey, isPrimary: true),
                WorkingHoursScheduleControls: workingHoursControl,
                StretchCoachControls: stretchControl,
                ProUpgradeButton: proControl);
        }

        if (!input.AreRemindersAtRecommended)
        {
            return new SettingsPageState(
                Kind: SettingsPageStatusKind.Customised,
                StatusKey: "Settings_Status_Customised",
                PrimaryAction: SettingsPagePrimaryAction.ResetRemindersToRecommended,
                EffectiveSearchQuery: string.Empty,
                MatchingCardCount: matched,
                ShowNoMatchesPanel: false,
                IsNarrowLayout: isNarrow,
                ShowSectionSidebar: !isNarrow,
                ShowSectionPicker: isNarrow,
                ShowStretchCoachSection: showStretch,
                AreWorkingHoursControlsEnabled: input.WorkingHoursEnabled,
                AreAutomationControlsActive: automationActive,
                ClearSearchButton: SettingsControlState.Hidden,
                ResetRemindersButton: SettingsControlState.Active(ResetRemindersLabelKey, isPrimary: true),
                WorkingHoursScheduleControls: workingHoursControl,
                StretchCoachControls: stretchControl,
                ProUpgradeButton: proControl);
        }

        return new SettingsPageState(
            Kind: SettingsPageStatusKind.Recommended,
            StatusKey: "Settings_Status_Recommended",
            PrimaryAction: SettingsPagePrimaryAction.None,
            EffectiveSearchQuery: string.Empty,
            MatchingCardCount: matched,
            ShowNoMatchesPanel: false,
            IsNarrowLayout: isNarrow,
            ShowSectionSidebar: !isNarrow,
            ShowSectionPicker: isNarrow,
            ShowStretchCoachSection: showStretch,
            AreWorkingHoursControlsEnabled: input.WorkingHoursEnabled,
            AreAutomationControlsActive: automationActive,
            ClearSearchButton: SettingsControlState.Hidden,
            ResetRemindersButton: SettingsControlState.Disabled("Settings_Disabled_AlreadyRecommended", ResetRemindersLabelKey),
            WorkingHoursScheduleControls: workingHoursControl,
            StretchCoachControls: stretchControl,
            ProUpgradeButton: proControl);
    }
}
