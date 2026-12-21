using DeskPal.Core.Integration;

namespace DeskPal.Core;

public enum DeskPalRouteKind
{
    NavTarget,
    Page,
    SettingsCard,
    TrayItem,
    Hotkey,
    PaletteCommand,
    DeepLink,
    Toast,
    PopupWindow,
    ControlCommand,
}

// Where something ends up: "surface:name" or "surface:name#section", for example "room:today#day-column".
public sealed record DeskPalDestination(string Surface, string Name, string? Section)
{
    public static DeskPalDestination Parse(string text)
    {
        var hash = text.IndexOf('#');
        var head = hash >= 0 ? text[..hash] : text;
        var colon = head.IndexOf(':');
        if (colon <= 0 || colon == head.Length - 1) throw new FormatException("Destination needs surface:name: " + text);
        return new(head[..colon], head[(colon + 1)..], hash >= 0 ? text[(hash + 1)..] : null);
    }

    public override string ToString() => Section is null ? $"{Surface}:{Name}" : $"{Surface}:{Name}#{Section}";
}

// One thing a person can reach in Desk Pal: how it is reached today (Old), where it lives in the redesigned app
// (Destination), and which row of the concept's old-versus-new table it belongs to (ConceptRow, 1-27).
public sealed record DeskPalRoute(
    string Id, DeskPalRouteKind Kind, string Key, string Old, string Destination, int ConceptRow)
{
    public DeskPalDestination Resolved => DeskPalDestination.Parse(Destination);
}

// The walk table: every nav target, page element, Settings card, tray item, hotkey, palette command, deep link,
// toast action, pop-up window and control command, each with its destination. Nothing may disappear in a redesign:
// the walk test resolves every row, and checks the table against the product code so a new target without a row fails.
// Source of the destinations: the Desk Pal concept's section 6 (old versus new) and its keyboard map.
public static class DeskPalRoutes
{
    // The closed vocabulary of destinations. A row pointing anywhere else is a typo or a feature that went missing.
    public static IReadOnlyDictionary<string, IReadOnlySet<string>> Surfaces { get; } = new Dictionary<string, IReadOnlySet<string>>
    {
        ["room"] = new HashSet<string> { "today", "bloop", "garden" },
        ["surface"] = new HashSet<string> { "settings" },
        ["panel"] = new HashSet<string> { "pro", "about" },
        ["flyout"] = new HashSet<string> { "palette" },
        ["sheet"] = new HashSet<string> { "shortcuts" },
        ["titlebar"] = new HashSet<string> { "pause", "pro-chip" },
        ["popup"] = new HashSet<string> { "quick-panel", "tray-menu", "nudge-card", "eye-pill", "approval-card", "language-keep", "welcome", "tour", "whats-new", "bloop-buddy" },
        ["window"] = new HashSet<string> { "debug-settings" },
        ["action"] = new HashSet<string>
        {
            "stretch-now", "eye-break-now", "pause", "resume", "water-add", "water-undo", "sounds-toggle", "bloop-style",
            "animate-tray-icon", "crash-reports-toggle", "exit", "snooze", "skip", "start", "restore", "retry-tray",
            "retry-save", "dismiss", "confirm", "reorder-tile", "undo-removal",
        },
        ["os"] = new HashSet<string> { "feedback-mail", "data-folder", "store" },
        ["none"] = new HashSet<string> { "control-pipe", "tray-icon" },
        ["removed"] = new HashSet<string> { "pane-toggle" },
    };

    // Sections that exist inside a destination (the part after #).
    public static IReadOnlyDictionary<string, IReadOnlySet<string>> Sections { get; } = new Dictionary<string, IReadOnlySet<string>>
    {
        ["room:today"] = new HashSet<string> { "stage", "dock", "day-column", "ribbon" },
        ["room:bloop"] = new HashSet<string> { "look", "sounds", "customise", "bond", "ways-to-play" },
        ["surface:settings"] = new HashSet<string> { "search", "reminders", "working-hours", "appearance", "language", "portal", "privacy", "pro", "backup", "help" },
        ["panel:about"] = new HashSet<string> { "version", "whats-new", "tour", "feedback", "crash", "privacy", "data-folder" },
        ["popup:quick-panel"] = new HashSet<string> { "edit", "stats", "tiles" },
    };

    // Rows that are allowed to have no home because the redesign removes them on purpose (concept section 6).
    public static IReadOnlySet<string> RemovedOnPurpose { get; } = new HashSet<string> { "removed:pane-toggle" };

    public static IReadOnlyList<DeskPalRoute> All { get; } = Build();

    public static DeskPalRoute? Find(DeskPalRouteKind kind, string key) =>
        All.FirstOrDefault(r => r.Kind == kind && string.Equals(r.Key, key, StringComparison.OrdinalIgnoreCase));

    // Where a thing of this kind and key lands, or null when the table has no row for it.
    public static DeskPalDestination? Resolve(DeskPalRouteKind kind, string key) => Find(kind, key)?.Resolved;

    // A deskpal: link resolved through the real parser: page and section, then the table.
    public static DeskPalDestination? ResolveLink(string? uri)
    {
        var link = DeskPalLink.Parse(uri);
        var found = Find(DeskPalRouteKind.DeepLink, link.Section is null ? link.Page : link.Page + "#" + link.Section);
        return (found ?? Find(DeskPalRouteKind.DeepLink, link.Page))?.Resolved;
    }

    // Problems in the table itself (empty when it is sound): duplicate ids, unknown surfaces, unknown sections, empty text.
    public static IReadOnlyList<string> Validate(IEnumerable<DeskPalRoute>? rows = null)
    {
        var problems = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in rows ?? All)
        {
            if (!seen.Add(r.Id)) problems.Add("duplicate id " + r.Id);
            if (r.Id != $"{r.Kind}:{r.Key}") problems.Add($"{r.Id}: id must be Kind:Key");
            if (string.IsNullOrWhiteSpace(r.Old)) problems.Add($"{r.Id}: no description of where it is today");
            if (r.ConceptRow is < 1 or > ConceptRowCount) problems.Add($"{r.Id}: concept row {r.ConceptRow} out of range");
            DeskPalDestination d;
            try { d = r.Resolved; }
            catch (FormatException ex) { problems.Add($"{r.Id}: {ex.Message}"); continue; }
            if (!Surfaces.TryGetValue(d.Surface, out var names) || !names.Contains(d.Name)) { problems.Add($"{r.Id}: unknown destination {d.Surface}:{d.Name}"); continue; }
            if (d.Section is not null && !(Sections.TryGetValue($"{d.Surface}:{d.Name}", out var secs) && secs.Contains(d.Section)))
                problems.Add($"{r.Id}: unknown section {d}");
            if (d.Surface == "removed" && !RemovedOnPurpose.Contains($"{d.Surface}:{d.Name}")) problems.Add($"{r.Id}: removed without a decision");
        }
        return problems;
    }

    // The concept's section 6 has this many rows; every one must own at least one table row.
    public const int ConceptRowCount = 27;

    private static List<DeskPalRoute> Build()
    {
        var rows = new List<DeskPalRoute>();
        void R(DeskPalRouteKind kind, string key, string old, string dest, int row) =>
            rows.Add(new DeskPalRoute($"{kind}:{key}", kind, key, old, dest, row));
        const DeskPalRouteKind Nav = DeskPalRouteKind.NavTarget, Pg = DeskPalRouteKind.Page, Card = DeskPalRouteKind.SettingsCard,
            Tray = DeskPalRouteKind.TrayItem, Key = DeskPalRouteKind.Hotkey, Pal = DeskPalRouteKind.PaletteCommand,
            Link = DeskPalRouteKind.DeepLink, Toast = DeskPalRouteKind.Toast, Win = DeskPalRouteKind.PopupWindow, Pipe = DeskPalRouteKind.ControlCommand;

        // Rows 1-6: the navigation pane.
        R(Nav, "search", "Nav: Search item (opens the palette)", "flyout:palette", 1);
        R(Nav, "home", "Nav: Home", "room:today#stage", 2);
        R(Nav, "today", "Nav: Today page (next up, holds, counts, empty state)", "room:today#day-column", 3);
        R(Nav, "bloop", "Nav: Bloop", "room:bloop", 4);
        R(Nav, "garden", "Nav: Garden", "room:garden", 4);
        R(Nav, "pro", "Nav footer: Desk Pal Evolution (Pro)", "panel:pro", 5);
        R(Nav, "about", "Nav footer: About", "panel:about", 5);
        R(Nav, "settings", "Nav footer: Settings", "surface:settings", 5);
        R(Nav, "trial-chip", "Nav footer: trial chip", "titlebar:pro-chip", 5);
        R(Nav, "pane-toggle", "Hamburger that opens and closes the pane", "removed:pane-toggle", 6);

        // Rows 7-11: Home.
        R(Pg, "home.stage", "Home: 3D or 2D stage", "room:today#stage", 7);
        R(Pg, "home.gestures", "Home: pat, tickle and wave Bloop", "room:today#stage", 7);
        R(Pg, "home.sprout-tap", "Home: tap Sprout", "room:today#stage", 7);
        R(Pg, "home.eyes-follow", "Home: Bloop's eyes follow the pointer", "room:today#stage", 7);
        R(Pg, "home.sounds", "Home: Sounds button", "room:today#dock", 8);
        R(Pg, "home.greeting", "Home: greeting", "room:today#stage", 9);
        R(Pg, "home.tip-bar", "Home: tip bar", "room:today#day-column", 9);
        R(Pg, "home.crash-notice", "Home: crash notice", "room:today#day-column", 9);
        R(Pg, "home.stretch-now", "Home: Stretch now", "room:today#dock", 10);
        R(Pg, "home.eye-break-now", "Home: Eye break now", "room:today#dock", 10);
        R(Pg, "home.pause", "Home: Pause 30 min or Resume", "titlebar:pause", 10);
        R(Pg, "home.pause-menu", "Home: pause menu (30 min, 1 h, tomorrow)", "titlebar:pause", 10);
        R(Pg, "home.open-settings", "Home: Open settings", "surface:settings", 10);
        R(Pg, "home.recap", "Home: weekly recap card and its dismiss", "room:today#day-column", 11);
        R(Pg, "home.next-up", "Home: next up", "room:today#day-column", 11);
        R(Pg, "home.counts", "Home: counts and daily score", "room:today#day-column", 11);
        R(Pg, "home.water", "Home: water card with add and Undo", "room:today#day-column", 11);
        R(Pg, "home.streaks", "Home: streaks and Last week", "room:today#day-column", 11);
        R(Pg, "today.next-up", "Today page: next up and holds", "room:today#day-column", 3);
        R(Pg, "today.counts", "Today page: counts", "room:today#day-column", 3);
        R(Pg, "today.empty-state", "Today page: empty state with Start stretch", "room:today#ribbon", 3);
        R(Pg, "today.weekly-trends", "Today page: weekly trends", "room:today#day-column", 3);

        // Row 12-13: Bloop and Garden.
        R(Pg, "bloop.look-picker", "Bloop page: look picker (Flat, Soft 3D, 3D)", "room:bloop#look", 12);
        R(Pg, "bloop.sounds", "Bloop page: sounds", "room:bloop#sounds", 12);
        R(Pg, "bloop.play-text", "Bloop page: how to play text", "room:bloop#ways-to-play", 12);
        R(Pg, "bloop.customise", "Bloop page: colour, hat, pot, keep, Pro pill", "room:bloop#customise", 12);
        R(Pg, "bloop.bond", "Bloop page: bond", "room:bloop#bond", 12);
        R(Pg, "bloop.evolution", "Bloop page: evolution", "room:bloop#bond", 12);
        R(Pg, "garden.stages", "Garden page: the four stages", "room:garden", 13);

        // Rows 14-15: About and Pro.
        R(Pg, "about.version", "About: tagline, version, licence", "panel:about#version", 14);
        R(Pg, "about.whats-new", "About: What's new", "panel:about#whats-new", 14);
        R(Pg, "about.tour", "About: tour", "panel:about#tour", 14);
        R(Pg, "about.feedback", "About: feedback", "panel:about#feedback", 14);
        R(Pg, "about.crash-link", "About: crash setting link", "panel:about#crash", 14);
        R(Pg, "about.privacy", "About: privacy", "panel:about#privacy", 14);
        R(Pg, "about.data-folder", "About: data folder", "panel:about#data-folder", 14);
        R(Pg, "pro.status", "Pro page: status, includes, always free", "panel:pro", 15);
        R(Pg, "pro.try-free", "Pro page: Try free", "panel:pro", 15);
        R(Pg, "pro.buy", "Pro page: Buy with price", "panel:pro", 15);
        R(Pg, "pro.restore", "Pro page: Restore", "panel:pro", 15);
        R(Pg, "pro.expiry-summary", "Pro page: expiry summary", "panel:pro", 15);
        R(Pg, "pro.store-messages", "Pro page: Store messages", "panel:pro", 15);

        // Row 16: Settings (the keys are the section header string keys).
        R(Card, "Settings_Section_Reminders", "Settings: Reminders (five, water goal, reset all)", "surface:settings#reminders", 16);
        R(Card, "Settings_Section_WorkingHours", "Settings: Working hours (and reset)", "surface:settings#working-hours", 16);
        R(Card, "Settings_Section_Appearance", "Settings: Appearance (theme, accent, material, corners, density, text, motion, nudge, avatar, tray icon, sounds)", "surface:settings#appearance", 16);
        R(Card, "Settings_Section_Language", "Settings: Language (and restart prompt)", "surface:settings#language", 16);
        R(Card, "Settings_Section_Portal", "Settings: Automation Portal (share, allow control, allowed apps)", "surface:settings#portal", 16);
        R(Card, "Settings_Section_Privacy", "Settings: Privacy (crash reports)", "surface:settings#privacy", 16);
        R(Card, "Pro_Title", "Settings: Pro card", "surface:settings#pro", 16);
        R(Card, "Settings_Section_Backup", "Settings: Backup (export, import)", "surface:settings#backup", 16);
        R(Card, "Settings_Section_Help", "Settings: Help (tour)", "surface:settings#help", 16);
        R(Card, "Settings_Search", "Settings: search box and section list", "surface:settings#search", 16);

        // Rows 17-19: the tray.
        R(Tray, "left-click", "Tray left click", "popup:quick-panel", 17);
        R(Tray, "right-click", "Tray right click menu", "popup:tray-menu", 18);
        R(Tray, "double-click", "Tray double click", "room:today", 19);
        R(Tray, "icon-animation", "Tray icon animation", "none:tray-icon", 19);
        R(Tray, "tooltip", "Tray tooltip", "none:tray-icon", 19);
        R(Tray, "quick.status", "Quick panel: status line and its action", "popup:quick-panel#stats", 17);
        R(Tray, "quick.sound-button", "Quick panel: sound button", "action:sounds-toggle", 17);
        R(Tray, "quick.stats", "Quick panel: four stats", "popup:quick-panel#stats", 17);
        R(Tray, "quick.water-ring", "Quick panel: water ring with add and Undo", "action:water-add", 17);
        R(Tray, "quick.water-undo", "Quick panel: water Undo", "action:water-undo", 17);
        R(Tray, "quick.edit-mode", "Quick panel: edit mode (hide, show, earlier, later, columns, rows)", "popup:quick-panel#edit", 17);
        R(Tray, "quick.reorder", "Quick panel: Ctrl+arrows reorder a tile", "action:reorder-tile", 17);
        R(Tray, "quick.open-link", "Quick panel: Open link", "room:today", 17);
        R(Tray, "quick.tile-stretch", "Quick panel tile: Stretch", "action:stretch-now", 17);
        R(Tray, "quick.tile-eye", "Quick panel tile: Eye", "action:eye-break-now", 17);
        R(Tray, "quick.tile-pause", "Quick panel tile: Pause", "action:pause", 17);
        R(Tray, "quick.tile-water", "Quick panel tile: Water", "action:water-add", 17);
        R(Tray, "menu.OpenMainButton", "Tray menu: Open", "room:today", 18);
        R(Tray, "menu.StretchNowButton", "Tray menu: Stretch now", "action:stretch-now", 18);
        R(Tray, "menu.PauseExpander", "Tray menu: Pause (30 min, 1 h, tomorrow)", "action:pause", 18);
        R(Tray, "menu.ResumeButton", "Tray menu: Resume", "action:resume", 18);
        R(Tray, "menu.StyleExpander", "Tray menu: Bloop style (three looks)", "action:bloop-style", 18);
        R(Tray, "menu.AnimateIconToggle", "Tray menu: Animate icon", "action:animate-tray-icon", 18);
        R(Tray, "menu.CrashReportsToggle", "Tray menu: Crash reports", "action:crash-reports-toggle", 18);
        R(Tray, "menu.SendFeedbackButton", "Tray menu: Send feedback", "os:feedback-mail", 18);
        R(Tray, "menu.SettingsButton", "Tray menu: Settings", "surface:settings", 18);
        R(Tray, "menu.ExitButton", "Tray menu: Exit", "action:exit", 18);

        // Row 20: keys.
        R(Key, "Ctrl+1", "Ctrl+1 (Home)", "room:today#stage", 20);
        R(Key, "Ctrl+2", "Ctrl+2 (Today)", "room:today#day-column", 20);
        R(Key, "Ctrl+3", "Ctrl+3 (Bloop)", "room:bloop", 20);
        R(Key, "Ctrl+4", "Ctrl+4 (Garden)", "room:garden", 20);
        R(Key, "Ctrl+5", "Ctrl+5 (Pro)", "panel:pro", 20);
        R(Key, "Ctrl+6", "Ctrl+6 (About)", "panel:about", 20);
        R(Key, "Ctrl+,", "Ctrl+, (Settings)", "surface:settings", 20);
        R(Key, "Ctrl+K", "Ctrl+K (palette)", "flyout:palette", 20);
        R(Key, "Ctrl+Shift+P", "Ctrl+Shift+P (palette)", "flyout:palette", 20);
        R(Key, "Ctrl+F", "Ctrl+F (Settings search)", "surface:settings#search", 20);
        R(Key, "Ctrl+Left", "Ctrl+Left (quick panel: tile earlier)", "action:reorder-tile", 20);
        R(Key, "Ctrl+Right", "Ctrl+Right (quick panel: tile later)", "action:reorder-tile", 20);
        R(Key, "Ctrl+Z", "Ctrl+Z (Settings: undo a removal while its toast shows)", "action:undo-removal", 20);
        R(Key, "Esc", "Esc on pop-ups", "action:dismiss", 20);
        R(Key, "Enter", "Enter on pop-ups", "action:confirm", 20);
        R(Key, "F1", "New: shortcut sheet", "sheet:shortcuts", 20);
        R(Key, "Ctrl+/", "New: shortcut sheet", "sheet:shortcuts", 20);

        // Row 21: palette commands (ids as in the palette).
        R(Pal, "go:home", "Palette: Go to Home", "room:today#stage", 21);
        R(Pal, "go:today", "Palette: Go to Today", "room:today#day-column", 21);
        R(Pal, "weeklyTrends", "Palette: Weekly trends", "room:today#day-column", 21);
        R(Pal, "go:bloop", "Palette: Go to Bloop", "room:bloop", 21);
        R(Pal, "go:garden", "Palette: Go to Garden", "room:garden", 21);
        R(Pal, "go:pro", "Palette: Go to Pro", "panel:pro", 21);
        R(Pal, "go:about", "Palette: Go to About", "panel:about", 21);
        R(Pal, "go:settings", "Palette: Go to Settings", "surface:settings", 21);
        R(Pal, "go:settings#Settings_Section_Reminders", "Palette: Settings, Reminders", "surface:settings#reminders", 21);
        R(Pal, "go:settings#Settings_Section_WorkingHours", "Palette: Settings, Working hours", "surface:settings#working-hours", 21);
        R(Pal, "go:settings#Settings_Section_Appearance", "Palette: Settings, Appearance", "surface:settings#appearance", 21);
        R(Pal, "go:settings#Settings_Section_Language", "Palette: Settings, Language", "surface:settings#language", 21);
        R(Pal, "go:settings#Settings_Section_Portal", "Palette: Settings, Automation Portal", "surface:settings#portal", 21);
        R(Pal, "go:settings#Settings_Section_Privacy", "Palette: Settings, Privacy", "surface:settings#privacy", 21);
        R(Pal, "go:settings#Settings_Section_Backup", "Palette: Settings, Backup", "surface:settings#backup", 21);
        R(Pal, "stretch", "Palette: Stretch now", "action:stretch-now", 21);
        R(Pal, "eye", "Palette: Eye break now", "action:eye-break-now", 21);
        R(Pal, "pause", "Palette: Pause 30 min / Resume", "action:pause", 21);
        R(Pal, "water", "Palette: Log a glass of water", "action:water-add", 21);
        R(Pal, "pause1h", "Palette: Pause for 1 hour", "action:pause", 21);
        R(Pal, "pauseTomorrow", "Palette: Pause until tomorrow", "action:pause", 21);
        R(Pal, "sounds", "Palette: Sounds on or off", "action:sounds-toggle", 21);
        R(Pal, "tour", "Palette: Take the tour", "popup:tour", 21);
        R(Pal, "whatsNew", "Palette: What's new", "popup:whats-new", 21);
        R(Pal, "feedback", "Palette: Send feedback", "os:feedback-mail", 21);

        // Row 22: deep links (page, then page#section).
        foreach (var page in DeskPalLink.Pages)
        {
            var dest = page switch
            {
                "home" => "room:today#stage",
                "today" => "room:today#day-column",
                "bloop" => "room:bloop",
                "garden" => "room:garden",
                "settings" => "surface:settings",
                "about" => "panel:about",
                _ => throw new InvalidOperationException("Add a destination for the new deep link page " + page),
            };
            R(Link, page, $"deskpal:open?page={page}", dest, 22);
        }
        R(Link, "settings#automation", "deskpal:open?page=settings&section=automation", "surface:settings#portal", 22);

        // Row 23: toasts, by action argument.
        R(Toast, "open", "Nudge toast: body click", "popup:nudge-card", 23);
        R(Toast, "start", "Nudge toast: Start", "popup:nudge-card", 23);
        R(Toast, "snooze", "Nudge toast: Snooze 10", "action:snooze", 23);
        R(Toast, "skip", "Nudge toast: Skip", "action:skip", 23);
        R(Toast, "pro", "Trial notice toast", "panel:pro", 23);
        R(Toast, "restore", "Restore offer toast", "action:restore", 23);
        R(Toast, "retry-tray", "Tray failed toast: Retry", "action:retry-tray", 23);
        R(Toast, "retry-save", "Save failed toast: Retry", "action:retry-save", 23);
        R(Toast, "open-data-folder", "Save failed toast: data folder", "os:data-folder", 23);
        R(Toast, "open-main", "Still-here and tray failed toasts: Open", "room:today", 23);

        // Rows 24-25 and 27: pop-up windows (class names).
        R(Win, "MainWindow", "Main window", "room:today", 24);
        R(Win, "QuickPanelWindow", "Tray quick panel", "popup:quick-panel", 17);
        R(Win, "TrayMenuWindow", "Tray right-click menu", "popup:tray-menu", 18);
        R(Win, "NudgeCardWindow", "Nudge card", "popup:nudge-card", 24);
        R(Win, "EyeCuePillWindow", "Eye cue pill", "popup:eye-pill", 24);
        R(Win, "ApprovalCardWindow", "Approval card (Allow, Not now)", "popup:approval-card", 24);
        R(Win, "LanguageKeepWindow", "Language keep window", "popup:language-keep", 24);
        R(Win, "BloopBuddyWindow", "Bloop buddy (drag out of the panel)", "popup:bloop-buddy", 24);
        R(Win, "WelcomeWizardWindow", "Welcome (three steps)", "popup:welcome", 25);
        R(Win, "TourWindow", "Tour (thirteen stops)", "popup:tour", 25);
        R(Win, "WhatsNewWindow", "What's new", "popup:whats-new", 25);
        R(Win, "SettingsWindow", "Debug-only Settings window", "window:debug-settings", 27);

        // Row 26: the control pipe has no screen.
        foreach (var cmd in ControlCommands.All)
            R(Pipe, cmd, $"Control pipe command {cmd} from Automation Portal", "none:control-pipe", 26);

        return rows;
    }
}
