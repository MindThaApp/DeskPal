namespace DeskPal.Core;

public enum AutomationPortalPanelKind
{
    Checking,
    NotInstalled,
    Off,
    EventsSkipped,
    SharingActive,
    ControlOnlyWaiting,
    ControlOnlyActive,
    SettingsUnreadable,
}

public enum AutomationPortalPrimaryAction
{
    None,
    GetPortal,
    OpenPortal,
}

public readonly record struct AutomationPortalControlState(
    bool Visible,
    bool Enabled,
    bool IsPrimary,
    string? DisabledReasonKey)
{
    public static readonly AutomationPortalControlState Hidden = new(false, false, false, null);

    public static AutomationPortalControlState Active(bool isPrimary = false) =>
        new(true, true, isPrimary, null);

    public static AutomationPortalControlState Disabled(string reasonKey, bool visible = true) =>
        new(visible, false, false, reasonKey);
}

public sealed record AutomationPortalPanelInput(
    bool IsChecking,
    bool IsInstalled,
    bool ShareEvents,
    bool AllowControl,
    int ApprovedAppCount,
    int EventsSkippedToday)
{
    // The settings file could not be read yet: both values shown are defaults, not the user's choice.
    public bool SettingsUnreadable { get; init; }
}

public sealed record AutomationPortalPanelState(
    AutomationPortalPanelKind Kind,
    string StatusKey,
    int? StatusFormatArg,
    bool ShowBusy,
    AutomationPortalPrimaryAction PrimaryAction,
    AutomationPortalControlState ShareEventsToggle,
    AutomationPortalControlState AllowControlToggle,
    AutomationPortalControlState PortalActionButton,
    bool ShowApprovedApps,
    bool ShowSkippedSummary)
{
    public static AutomationPortalPanelState Evaluate(AutomationPortalPanelInput input)
    {
        var approved = Math.Max(0, input.ApprovedAppCount);
        var skipped = Math.Max(0, input.EventsSkippedToday);
        var showApproved = input.AllowControl || approved > 0;

        // Same line as the crash reports choice: nothing here is known until the file opens, so nothing can be changed.
        if (input.SettingsUnreadable)
        {
            const string locked = "Settings_CrashReports_Locked";
            var action = input.IsChecking ? AutomationPortalPrimaryAction.None
                : input.IsInstalled ? AutomationPortalPrimaryAction.OpenPortal
                : AutomationPortalPrimaryAction.GetPortal;
            return new AutomationPortalPanelState(
                Kind: AutomationPortalPanelKind.SettingsUnreadable,
                StatusKey: locked,
                StatusFormatArg: null,
                ShowBusy: false,
                PrimaryAction: action,
                ShareEventsToggle: AutomationPortalControlState.Disabled(locked),
                AllowControlToggle: AutomationPortalControlState.Disabled(locked),
                PortalActionButton: action == AutomationPortalPrimaryAction.None
                    ? AutomationPortalControlState.Hidden
                    : AutomationPortalControlState.Active(isPrimary: true),
                ShowApprovedApps: false,
                ShowSkippedSummary: false);
        }

        if (input.IsChecking)
        {
            return new AutomationPortalPanelState(
                Kind: AutomationPortalPanelKind.Checking,
                StatusKey: "Automation_Status_Checking",
                StatusFormatArg: null,
                ShowBusy: true,
                PrimaryAction: AutomationPortalPrimaryAction.None,
                ShareEventsToggle: AutomationPortalControlState.Disabled("Automation_Disabled_Checking"),
                AllowControlToggle: AutomationPortalControlState.Active(),
                PortalActionButton: AutomationPortalControlState.Hidden,
                ShowApprovedApps: showApproved,
                ShowSkippedSummary: false);
        }

        if (!input.IsInstalled)
        {
            return new AutomationPortalPanelState(
                Kind: AutomationPortalPanelKind.NotInstalled,
                StatusKey: "Automation_Status_NotInstalled",
                StatusFormatArg: null,
                ShowBusy: false,
                PrimaryAction: AutomationPortalPrimaryAction.GetPortal,
                ShareEventsToggle: input.ShareEvents
                    ? AutomationPortalControlState.Active()
                    : AutomationPortalControlState.Disabled("Automation_Disabled_NotInstalled"),
                AllowControlToggle: AutomationPortalControlState.Active(),
                PortalActionButton: AutomationPortalControlState.Active(isPrimary: true),
                ShowApprovedApps: showApproved,
                ShowSkippedSummary: skipped > 0);
        }

        if (input.ShareEvents && skipped > 0)
        {
            return new AutomationPortalPanelState(
                Kind: AutomationPortalPanelKind.EventsSkipped,
                StatusKey: skipped == 1 ? "Settings_SkippedOne" : "Settings_SkippedMany",
                StatusFormatArg: skipped == 1 ? null : skipped,
                ShowBusy: false,
                PrimaryAction: AutomationPortalPrimaryAction.OpenPortal,
                ShareEventsToggle: AutomationPortalControlState.Active(),
                AllowControlToggle: AutomationPortalControlState.Active(),
                PortalActionButton: AutomationPortalControlState.Active(isPrimary: true),
                ShowApprovedApps: showApproved,
                ShowSkippedSummary: false);
        }

        if (!input.ShareEvents && !input.AllowControl)
        {
            return new AutomationPortalPanelState(
                Kind: AutomationPortalPanelKind.Off,
                StatusKey: "Automation_Status_Off",
                StatusFormatArg: null,
                ShowBusy: false,
                PrimaryAction: AutomationPortalPrimaryAction.OpenPortal,
                ShareEventsToggle: AutomationPortalControlState.Active(),
                AllowControlToggle: AutomationPortalControlState.Active(),
                PortalActionButton: AutomationPortalControlState.Active(isPrimary: true),
                ShowApprovedApps: approved > 0,
                ShowSkippedSummary: skipped > 0);
        }

        if (input.ShareEvents)
        {
            return new AutomationPortalPanelState(
                Kind: AutomationPortalPanelKind.SharingActive,
                StatusKey: "Automation_Status_SharingActive",
                StatusFormatArg: null,
                ShowBusy: false,
                PrimaryAction: AutomationPortalPrimaryAction.OpenPortal,
                ShareEventsToggle: AutomationPortalControlState.Active(),
                AllowControlToggle: AutomationPortalControlState.Active(),
                PortalActionButton: AutomationPortalControlState.Active(isPrimary: true),
                ShowApprovedApps: showApproved,
                ShowSkippedSummary: false);
        }

        if (approved == 0)
        {
            return new AutomationPortalPanelState(
                Kind: AutomationPortalPanelKind.ControlOnlyWaiting,
                StatusKey: "Automation_Status_ControlWaiting",
                StatusFormatArg: null,
                ShowBusy: false,
                PrimaryAction: AutomationPortalPrimaryAction.OpenPortal,
                ShareEventsToggle: AutomationPortalControlState.Active(),
                AllowControlToggle: AutomationPortalControlState.Active(),
                PortalActionButton: AutomationPortalControlState.Active(isPrimary: true),
                ShowApprovedApps: true,
                ShowSkippedSummary: skipped > 0);
        }

        return new AutomationPortalPanelState(
            Kind: AutomationPortalPanelKind.ControlOnlyActive,
            StatusKey: approved == 1 ? "Automation_Status_ControlActiveOne" : "Automation_Status_ControlActiveMany",
            StatusFormatArg: approved == 1 ? null : approved,
            ShowBusy: false,
            PrimaryAction: AutomationPortalPrimaryAction.OpenPortal,
            ShareEventsToggle: AutomationPortalControlState.Active(),
            AllowControlToggle: AutomationPortalControlState.Active(),
            PortalActionButton: AutomationPortalControlState.Active(isPrimary: true),
            ShowApprovedApps: true,
            ShowSkippedSummary: skipped > 0);
    }
}
