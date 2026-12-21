namespace DeskPal.Core;

// The three rooms of the main window, in switcher order.
public enum ShellRoom { Today, Bloop, Garden }

// What can open over the rooms with a Back button: Settings.
public enum ShellSurface { None, Settings }

// Pro and About are right-side panels over the room (Esc or the panel's Close button closes them; the room stays selected).
public enum ShellPanel { None, Pro, About }

// Where the main window's shell puts a destination from the route table.
public enum ShellPlace
{
    // A room in the switcher (Today, Bloop, Garden).
    Room,
    // Opens over the rooms with a Back button (Settings).
    Surface,
    // A right-side panel over the room, closed with Esc or its Close button (Pro, About).
    Panel,
    // A control in the title bar (Pause, the Pro trial chip).
    TitleBar,
    // The "Find or do anything" pill and its flyout.
    Palette,
    // The keyboard shortcut sheet.
    Sheet,
    // Not the main window's job: a pop-up window, a toast, an action, the system, the control pipe.
    Outside,
    // Gone on purpose (only the pane toggle).
    Removed,
}

// A destination as the shell sees it. AutomationId names the element that shows it, so a run (or a test reading the shell's
// source) can find it. View is the page the shell puts in its content area for rooms and surfaces.
public sealed record ShellTarget(ShellPlace Place, string Name, string? Section, string AutomationId, string? View);

public static class ShellRoutes
{
    public static readonly IReadOnlyList<ShellRoom> Rooms = [ShellRoom.Today, ShellRoom.Bloop, ShellRoom.Garden];

    public static string RoomAutomationId(ShellRoom room) => "ShellRoom" + room;
    public static string SurfaceAutomationId(ShellSurface surface) => "ShellSurface" + surface;
    public static string PanelAutomationId(ShellPanel panel) => "ShellPanel" + panel;

    public const string AppMenuId = "ShellAppMenu";
    public const string PaletteId = "ShellTitleBarPalette";
    public const string ProChipId = "ShellTitleBarProChip";
    public const string PauseId = "ShellTitleBarPause";
    public const string GearId = "ShellTitleBarSettings";
    public const string SwitcherId = "ShellRoomSwitcher";
    public const string BackId = "ShellSurfaceBack";
    public const string ShortcutSheetId = "ShellShortcutSheet";
    public const string ContentId = "ShellContent";
    public const string PanelCloseId = "ShellPanelClose";

    // Every element id the shell must declare. The walk test reads the shell's source for each one.
    public static IReadOnlyList<string> ShellElementIds { get; } =
    [
        .. Rooms.Select(RoomAutomationId),
        SurfaceAutomationId(ShellSurface.Settings), PanelAutomationId(ShellPanel.Pro), PanelAutomationId(ShellPanel.About), PanelCloseId,
        AppMenuId, PaletteId, ProChipId, PauseId, GearId, SwitcherId, BackId, ShortcutSheetId, ContentId,
    ];

    public static bool TryRoom(string name, out ShellRoom room)
    {
        foreach (var r in Rooms)
            if (string.Equals(r.ToString(), name, StringComparison.OrdinalIgnoreCase)) { room = r; return true; }
        room = ShellRoom.Today;
        return false;
    }

    public static ShellRoom? RoomOf(ShellTarget target) =>
        target.Place == ShellPlace.Room && TryRoom(target.Name, out var room) ? room : null;

    public static ShellSurface SurfaceOf(ShellTarget target) =>
        target.Place != ShellPlace.Surface ? ShellSurface.None : target.Name switch
        {
            "settings" => ShellSurface.Settings,
            _ => ShellSurface.None,
        };

    public static ShellPanel PanelOf(ShellTarget target) =>
        target.Place != ShellPlace.Panel ? ShellPanel.None : target.Name switch
        {
            "pro" => ShellPanel.Pro,
            "about" => ShellPanel.About,
            _ => ShellPanel.None,
        };

    // Where the shell puts a destination of the route table; null when the shell has no idea (a typo or a new surface).
    public static ShellTarget? ForDestination(DeskPalDestination d)
    {
        ArgumentNullException.ThrowIfNull(d);
        switch (d.Surface)
        {
            case "room" when TryRoom(d.Name, out var room):
                // Home and the old Today page are one room now: the stage on the left, the day column on the right.
                // The section ("stage", "day-column", "ribbon", "dock") says which part the caller wants in view.
                return new(ShellPlace.Room, d.Name, d.Section, RoomAutomationId(room), d.Name);
            case "surface" when d.Name == "settings":
                return new(ShellPlace.Surface, d.Name, d.Section, SurfaceAutomationId(ShellSurface.Settings), "settings");
            case "panel" when d.Name == "pro":
                return new(ShellPlace.Panel, d.Name, d.Section, PanelAutomationId(ShellPanel.Pro), "pro");
            case "panel" when d.Name == "about":
                return new(ShellPlace.Panel, d.Name, d.Section, PanelAutomationId(ShellPanel.About), "about");
            case "titlebar" when d.Name == "pause":
                return new(ShellPlace.TitleBar, d.Name, null, PauseId, null);
            case "titlebar" when d.Name == "pro-chip":
                return new(ShellPlace.TitleBar, d.Name, null, ProChipId, null);
            case "flyout" when d.Name == "palette":
                return new(ShellPlace.Palette, d.Name, null, PaletteId, null);
            case "sheet" when d.Name == "shortcuts":
                return new(ShellPlace.Sheet, d.Name, null, ShortcutSheetId, null);
            case "popup" or "window" or "action" or "os" or "none":
                return DeskPalRoutes.Surfaces.TryGetValue(d.Surface, out var names) && names.Contains(d.Name)
                    ? new(ShellPlace.Outside, d.Name, d.Section, "", null)
                    : null;
            case "removed" when DeskPalRoutes.RemovedOnPurpose.Contains(d.ToString()):
                return new(ShellPlace.Removed, d.Name, null, "", null);
            default:
                return null;
        }
    }

    // The page tags MainWindow.Navigate takes (from links, the palette, the tour, the tray and toasts), each with an optional
    // "#section" (Settings: the section heading to scroll to).
    public static readonly IReadOnlyList<string> NavTags = ["home", "today", "bloop", "garden", "pro", "about", "settings"];

    // Ctrl+1..6 keep the targets they had in the old pane: Home, Today, Bloop, Garden, Pro, About.
    public static readonly IReadOnlyList<string> NumberKeyTags = ["home", "today", "bloop", "garden", "pro", "about"];

    // Where a Navigate tag lands. Unknown tags land on the Today room's stage (the old fallback was Home).
    public static ShellTarget ForNavTag(string? tag)
    {
        var head = tag ?? "";
        string? section = null;
        if (head.IndexOf('#') is var hash and >= 0) { section = head[(hash + 1)..]; head = head[..hash]; }
        var d = DeskPalRoutes.Resolve(DeskPalRouteKind.NavTarget, head);
        var target = d is null ? null : ForDestination(d);
        if (target is null || target.Place is not (ShellPlace.Room or ShellPlace.Surface or ShellPlace.Panel))
            target = ForDestination(DeskPalDestination.Parse("room:today#stage"))!;
        // A Settings section named by the caller is a heading to scroll to, kept as given.
        return section is not null && target.Place == ShellPlace.Surface ? target with { Section = section } : target;
    }

    // The app menu on the title-bar icon, in order (concept section 3). Command ids are run by the shell; Tag is a Navigate tag.
    public sealed record MenuEntry(string Id, string LabelKey, string? Tag, string? Shortcut, bool SeparatorBefore = false);

    public static readonly IReadOnlyList<MenuEntry> AppMenu =
    [
        new("today", "Main_Nav_Today", "home", "Ctrl+1"),
        new("bloop", "Main_Nav_Bloop", "bloop", "Ctrl+3"),
        new("garden", "Main_Nav_Garden", "garden", "Ctrl+4"),
        new("settings", "Settings_Title", "settings", "Ctrl+,", SeparatorBefore: true),
        new("evolution", "Main_Nav_Pro", "pro", "Ctrl+5"),
        new("shortcuts", "Shell_Menu_Shortcuts", null, "F1", SeparatorBefore: true),
        new("whatsNew", "About_WhatsNew", null, null),
        new("tour", "Tour_Open", null, null),
        new("feedback", "SendFeedback", null, null),
        new("about", "Main_Nav_About", "about", "Ctrl+6"),
        new("hide", "Shell_Menu_Hide", null, null, SeparatorBefore: true),
        new("exit", "Shell_Menu_Exit", null, null),
    ];

    // The keyboard shortcut sheet (F1, Ctrl+/ or the app menu), in order. Each key has a Hotkey row in the route table.
    public static readonly IReadOnlyList<(string Keys, string LabelKey)> Shortcuts =
    [
        ("Ctrl+K", "Shell_Palette_Pill"),
        ("Ctrl+1", "Shell_Shortcut_TodayStage"),
        ("Ctrl+2", "Shell_Shortcut_TodayDay"),
        ("Ctrl+3", "Main_Nav_Bloop"),
        ("Ctrl+4", "Main_Nav_Garden"),
        ("Ctrl+5", "Main_Nav_Pro"),
        ("Ctrl+6", "Main_Nav_About"),
        ("Ctrl+,", "Settings_Title"),
        ("Ctrl+F", "Shell_Shortcut_SettingsSearch"),
        ("Esc", "Shell_Shortcut_Back"),
        ("F1", "Shell_Menu_Shortcuts"),
    ];
}
