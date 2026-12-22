using System.Xml.Linq;
using DeskPal.Core;

namespace DeskPal.Core.Tests;

public class AutomationPortalPanelStateTests
{
    private static AutomationPortalPanelInput Input(
        bool isChecking = false,
        bool isInstalled = true,
        bool shareEvents = false,
        bool allowControl = false,
        int approvedAppCount = 0,
        int eventsSkippedToday = 0) =>
        new(isChecking, isInstalled, shareEvents, allowControl, approvedAppCount, eventsSkippedToday);

    // The settings file is locked at start: both values are unknown, so the section says so and neither toggle can be used.
    [Theory]
    [InlineData(false, true, AutomationPortalPrimaryAction.OpenPortal)]
    [InlineData(false, false, AutomationPortalPrimaryAction.GetPortal)]
    [InlineData(true, false, AutomationPortalPrimaryAction.None)]
    public void SettingsUnreadable_NamesTheCause_AndDisablesBothToggles(bool checking, bool installed, AutomationPortalPrimaryAction action)
    {
        var state = AutomationPortalPanelState.Evaluate(
            Input(isChecking: checking, isInstalled: installed) with { SettingsUnreadable = true });

        Assert.Equal(AutomationPortalPanelKind.SettingsUnreadable, state.Kind);
        Assert.Equal("Settings_CrashReports_Locked", state.StatusKey);
        Assert.False(state.ShowBusy && !checking);
        Assert.Equal(action, state.PrimaryAction);
        Assert.Equal(action != AutomationPortalPrimaryAction.None, state.PortalActionButton.Visible);
        foreach (var toggle in new[] { state.ShareEventsToggle, state.AllowControlToggle })
        {
            Assert.True(toggle.Visible);
            Assert.False(toggle.Enabled);
            Assert.Equal("Settings_CrashReports_Locked", toggle.DisabledReasonKey);
        }
        Assert.False(state.ShowApprovedApps);
        Assert.False(state.ShowSkippedSummary);
    }

    [Fact]
    public void SettingsReadable_KeepsTheOffState() =>
        Assert.Equal(AutomationPortalPanelKind.Off,
            AutomationPortalPanelState.Evaluate(Input() with { SettingsUnreadable = false }).Kind);

    [Fact]
    public void Checking_ShowsBusy_DisablesShareEventsWithReason_AndHidesPortalButton()
    {
        var state = AutomationPortalPanelState.Evaluate(Input(isChecking: true, isInstalled: false));

        Assert.Equal(AutomationPortalPanelKind.Checking, state.Kind);
        Assert.Equal("Automation_Status_Checking", state.StatusKey);
        Assert.Null(state.StatusFormatArg);
        Assert.True(state.ShowBusy);
        Assert.Equal(AutomationPortalPrimaryAction.None, state.PrimaryAction);
        Assert.True(state.ShareEventsToggle.Visible);
        Assert.False(state.ShareEventsToggle.Enabled);
        Assert.Equal("Automation_Disabled_Checking", state.ShareEventsToggle.DisabledReasonKey);
        Assert.True(state.AllowControlToggle.Enabled);
        Assert.False(state.PortalActionButton.Visible);
        Assert.False(state.ShowSkippedSummary);
    }

    [Fact]
    public void NotInstalled_WhenShareEventsOff_DisablesShareToggle_AndPromptsGetPortal()
    {
        var state = AutomationPortalPanelState.Evaluate(Input(isInstalled: false, shareEvents: false));

        Assert.Equal(AutomationPortalPanelKind.NotInstalled, state.Kind);
        Assert.Equal("Automation_Status_NotInstalled", state.StatusKey);
        Assert.False(state.ShowBusy);
        Assert.Equal(AutomationPortalPrimaryAction.GetPortal, state.PrimaryAction);
        Assert.False(state.ShareEventsToggle.Enabled);
        Assert.Equal("Automation_Disabled_NotInstalled", state.ShareEventsToggle.DisabledReasonKey);
        Assert.True(state.AllowControlToggle.Enabled);
        Assert.True(state.PortalActionButton.Visible);
        Assert.True(state.PortalActionButton.Enabled);
        Assert.True(state.PortalActionButton.IsPrimary);
    }

    [Fact]
    public void NotInstalled_WhenShareEventsAlreadyOn_AllowsTurningItOff()
    {
        var state = AutomationPortalPanelState.Evaluate(Input(isInstalled: false, shareEvents: true));

        Assert.Equal(AutomationPortalPanelKind.NotInstalled, state.Kind);
        Assert.True(state.ShareEventsToggle.Enabled);
        Assert.Null(state.ShareEventsToggle.DisabledReasonKey);
        Assert.Equal(AutomationPortalPrimaryAction.GetPortal, state.PrimaryAction);
    }

    [Fact]
    public void Installed_BothOff_ReportsOff_AndOffersOpenPortal()
    {
        var state = AutomationPortalPanelState.Evaluate(Input(isInstalled: true, shareEvents: false, allowControl: false));

        Assert.Equal(AutomationPortalPanelKind.Off, state.Kind);
        Assert.Equal("Automation_Status_Off", state.StatusKey);
        Assert.Equal(AutomationPortalPrimaryAction.OpenPortal, state.PrimaryAction);
        Assert.True(state.ShareEventsToggle.Enabled);
        Assert.True(state.AllowControlToggle.Enabled);
        Assert.True(state.PortalActionButton.IsPrimary);
        Assert.False(state.ShowApprovedApps);
    }

    [Fact]
    public void Installed_ShareEventsOn_NoSkipped_ReportsSharingActive()
    {
        var state = AutomationPortalPanelState.Evaluate(Input(isInstalled: true, shareEvents: true, eventsSkippedToday: 0));

        Assert.Equal(AutomationPortalPanelKind.SharingActive, state.Kind);
        Assert.Equal("Automation_Status_SharingActive", state.StatusKey);
        Assert.Null(state.StatusFormatArg);
        Assert.Equal(AutomationPortalPrimaryAction.OpenPortal, state.PrimaryAction);
        Assert.False(state.ShowSkippedSummary);
    }

    [Fact]
    public void Installed_ShareEventsOn_OneSkipped_UsesSingularSkippedStatus()
    {
        var state = AutomationPortalPanelState.Evaluate(Input(isInstalled: true, shareEvents: true, eventsSkippedToday: 1));

        Assert.Equal(AutomationPortalPanelKind.EventsSkipped, state.Kind);
        Assert.Equal("Settings_SkippedOne", state.StatusKey);
        Assert.Null(state.StatusFormatArg);
        Assert.False(state.ShowSkippedSummary);
        Assert.Equal(AutomationPortalPrimaryAction.OpenPortal, state.PrimaryAction);
    }

    [Fact]
    public void Installed_ShareEventsOn_ManySkipped_UsesPluralSkippedStatusWithCount()
    {
        var state = AutomationPortalPanelState.Evaluate(Input(isInstalled: true, shareEvents: true, eventsSkippedToday: 4));

        Assert.Equal(AutomationPortalPanelKind.EventsSkipped, state.Kind);
        Assert.Equal("Settings_SkippedMany", state.StatusKey);
        Assert.Equal(4, state.StatusFormatArg);
        Assert.False(state.ShowSkippedSummary);
    }

    [Fact]
    public void Installed_ControlOnly_NoApprovedApps_ReportsWaiting()
    {
        var state = AutomationPortalPanelState.Evaluate(Input(isInstalled: true, allowControl: true, approvedAppCount: 0));

        Assert.Equal(AutomationPortalPanelKind.ControlOnlyWaiting, state.Kind);
        Assert.Equal("Automation_Status_ControlWaiting", state.StatusKey);
        Assert.Null(state.StatusFormatArg);
        Assert.True(state.ShowApprovedApps);
    }

    [Fact]
    public void Installed_ControlOnly_OneApprovedApp_UsesSingularKey()
    {
        var state = AutomationPortalPanelState.Evaluate(Input(isInstalled: true, allowControl: true, approvedAppCount: 1));

        Assert.Equal(AutomationPortalPanelKind.ControlOnlyActive, state.Kind);
        Assert.Equal("Automation_Status_ControlActiveOne", state.StatusKey);
        Assert.Null(state.StatusFormatArg);
        Assert.True(state.ShowApprovedApps);
    }

    [Fact]
    public void Installed_ControlOnly_ManyApprovedApps_UsesPluralKeyWithCount()
    {
        var state = AutomationPortalPanelState.Evaluate(Input(isInstalled: true, allowControl: true, approvedAppCount: 3));

        Assert.Equal(AutomationPortalPanelKind.ControlOnlyActive, state.Kind);
        Assert.Equal("Automation_Status_ControlActiveMany", state.StatusKey);
        Assert.Equal(3, state.StatusFormatArg);
        Assert.True(state.ShowApprovedApps);
    }

    [Fact]
    public void NegativeCounts_AreClampedSafely()
    {
        var state = AutomationPortalPanelState.Evaluate(
            Input(isInstalled: true, allowControl: true, approvedAppCount: -2, eventsSkippedToday: -5));

        Assert.Equal(AutomationPortalPanelKind.ControlOnlyWaiting, state.Kind);
        Assert.False(state.ShowSkippedSummary);
    }

    [Fact]
    public void EveryState_HasDistinctStatusKey_ValidDisabledReasons_AndExistingResources()
    {
        var cases = new[]
        {
            Input(isChecking: true),
            Input(isInstalled: false, shareEvents: false),
            Input(isInstalled: true, shareEvents: false, allowControl: false),
            Input(isInstalled: true, shareEvents: true, eventsSkippedToday: 1),
            Input(isInstalled: true, shareEvents: true, eventsSkippedToday: 3),
            Input(isInstalled: true, shareEvents: true, eventsSkippedToday: 0),
            Input(isInstalled: true, allowControl: true, approvedAppCount: 0),
            Input(isInstalled: true, allowControl: true, approvedAppCount: 1),
            Input(isInstalled: true, allowControl: true, approvedAppCount: 2),
        };

        var root = RepoRoot();
        var enPath = Path.Combine(root, "src", "DeskPal", "Strings", "en-US", "Resources.resw");
        var keys = XDocument.Load(enPath).Root!.Elements("data")
            .Select(d => (string)d.Attribute("name")!)
            .ToHashSet(StringComparer.Ordinal);

        var seenStatusKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var input in cases)
        {
            var state = AutomationPortalPanelState.Evaluate(input);
            Assert.False(string.IsNullOrWhiteSpace(state.StatusKey));
            Assert.True(seenStatusKeys.Add(state.StatusKey), $"Duplicate status key {state.StatusKey}");
            Assert.Contains(state.StatusKey, keys);

            foreach (var ctrl in new[] { state.ShareEventsToggle, state.AllowControlToggle, state.PortalActionButton })
            {
                if (ctrl.Visible && !ctrl.Enabled)
                {
                    Assert.False(string.IsNullOrWhiteSpace(ctrl.DisabledReasonKey));
                    Assert.Contains(ctrl.DisabledReasonKey!, keys);
                }
            }
        }
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "DeskPal.sln"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("DeskPal.sln not found.");
    }
}
