namespace DeskPal.Core;

// The main window's shell in one of these states. Each has its own status line (never shared between two states).
public enum ShellStateKind { Room, Settings, SettingsReadOnly, Pro, About }

public sealed record RoomSwitcherInput(
    ShellRoom Room,
    ShellSurface Surface,
    // Width of the window's content in device-independent pixels.
    double WidthDip,
    // Rooms that cannot be opened right now, each with the resource key of its reason. Today can never be locked.
    IReadOnlyDictionary<ShellRoom, string>? Locked = null,
    // The settings file is from a newer Desk Pal: Settings opens, but nothing is saved.
    bool SettingsReadOnly = false,
    // A right-side panel (Pro or About) open over the room.
    ShellPanel Panel = ShellPanel.None);

public sealed record RoomSegment(
    ShellRoom Room,
    string LabelKey,
    string Glyph,
    string Shortcut,
    bool Selected,
    bool Enabled,
    // Tooltip and automation help text: what the room holds, or why it is locked.
    string TooltipKey);

public sealed record PalettePillLayout(bool ShowBadge, bool UseShortText);

// The room switcher and the title bar in one model: which segment is selected, which work, whether the window is narrow,
// whether Settings is open over the rooms with a Back button or a Pro/About panel is open beside the room, and the one status line.
public sealed record RoomSwitcherState(
    ShellStateKind Kind,
    bool Narrow,
    IReadOnlyList<RoomSegment> Segments,
    // The room the switcher shows as selected; null while a surface is open (no room is on screen then).
    ShellRoom? Selected,
    // The room underneath: where Back (Esc) returns to.
    ShellRoom Room,
    ShellSurface Surface,
    // The panel open beside the room; the room stays selected under it.
    ShellPanel Panel,
    bool BackVisible,
    string StatusKey,
    // Wide windows show the Pro trial chip in the title bar; narrow ones keep it in the app menu (Desk Pal Evolution).
    bool ProChipInTitleBar,
    double PalettePillWidth,
    double SegmentMinWidth,
    double SegmentPadding)
{
    // Below this width the day column drops under the stage, the switcher tightens and the title bar drops the Pro chip.
    public const double NarrowBelow = 900;

    public static readonly IReadOnlyDictionary<ShellRoom, (string LabelKey, string Glyph, string Shortcut, string TipKey)> RoomInfo =
        new Dictionary<ShellRoom, (string, string, string, string)>
        {
            [ShellRoom.Today] = ("Main_Nav_Today", "\uE706", "Ctrl+1", "Shell_Room_Today_Tip"),
            [ShellRoom.Bloop] = ("Main_Nav_Bloop", "\uE76E", "Ctrl+3", "Shell_Room_Bloop_Tip"),
            [ShellRoom.Garden] = ("Main_Nav_Garden", "\uE734", "Ctrl+4", "Shell_Room_Garden_Tip"),
        };

    public static RoomSwitcherState Evaluate(RoomSwitcherInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var locked = input.Locked ?? new Dictionary<ShellRoom, string>();
        bool IsLocked(ShellRoom r) => r != ShellRoom.Today && locked.ContainsKey(r);
        // A locked room is never on screen: asking for it shows Today.
        var room = IsLocked(input.Room) ? ShellRoom.Today : input.Room;
        var surface = input.Surface;
        var narrow = input.WidthDip > 0 && input.WidthDip < NarrowBelow;

        // Settings covers the room; a panel sits beside it. Settings wins if both are asked for.
        var panel = surface == ShellSurface.None ? input.Panel : ShellPanel.None;
        var kind = surface switch
        {
            ShellSurface.Settings => input.SettingsReadOnly ? ShellStateKind.SettingsReadOnly : ShellStateKind.Settings,
            _ => panel switch { ShellPanel.Pro => ShellStateKind.Pro, ShellPanel.About => ShellStateKind.About, _ => ShellStateKind.Room },
        };
        var statusKey = kind switch
        {
            ShellStateKind.Settings => "Shell_Status_Settings",
            ShellStateKind.SettingsReadOnly => "Shell_Status_SettingsReadOnly",
            ShellStateKind.Pro => "Shell_Status_Pro",
            ShellStateKind.About => "Shell_Status_About",
            _ => "Shell_Status_Room",
        };
        // A panel leaves the room on screen and selected; only Settings hides the rooms.
        ShellRoom? selected = surface == ShellSurface.None ? room : null;

        var segments = ShellRoutes.Rooms.Select(r =>
        {
            var info = RoomInfo[r];
            var isLocked = IsLocked(r);
            return new RoomSegment(r, info.LabelKey, info.Glyph, info.Shortcut,
                Selected: selected == r,
                Enabled: !isLocked,
                TooltipKey: isLocked ? locked[r] : info.TipKey);
        }).ToList();

        return new RoomSwitcherState(
            Kind: kind,
            Narrow: narrow,
            Segments: segments,
            Selected: selected,
            Room: room,
            Surface: surface,
            Panel: panel,
            BackVisible: surface != ShellSurface.None,
            StatusKey: statusKey,
            ProChipInTitleBar: !narrow,
            PalettePillWidth: narrow ? 240 : 420,
            SegmentMinWidth: narrow ? 0 : 88,
            SegmentPadding: narrow ? 10 : 14);
    }

    // Hides the "Ctrl K" badge first when the title-bar pill gets tight, then shortens the placeholder so neither clips.
    public static PalettePillLayout EvaluatePalettePill(double availableWidth, double fullTextWidth, double badgeWidth, double chromeWidth, double spacing = 8)
    {
        if (availableWidth <= 0 || chromeWidth + fullTextWidth + spacing + badgeWidth <= availableWidth + 0.5)
            return new(ShowBadge: true, UseShortText: false);
        if (chromeWidth + fullTextWidth <= availableWidth + 0.5)
            return new(ShowBadge: false, UseShortText: false);
        return new(ShowBadge: false, UseShortText: true);
    }

    // Moves the surface bar (Back + page title) onto its own full-width row when the left third cannot hold both without trimming.
    public static bool ShouldStackSurfaceBar(double rowWidth, double switcherWidth, double surfaceBarWidth)
    {
        if (rowWidth <= 0 || switcherWidth <= 0 || surfaceBarWidth <= 0)
            return false;

        var leftThird = Math.Max(0, (rowWidth - switcherWidth) / 2.0);
        return surfaceBarWidth > leftThird + 0.5;
    }
}
