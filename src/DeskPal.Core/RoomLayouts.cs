namespace DeskPal.Core;

public enum RoomWidth { Narrow, Wide }

// Width classes for the Bloop and Garden rooms, computed in code from the room's width (XAML AdaptiveTriggers do not fire in
// the unpackaged window). The cut is the shell's (RoomSwitcherState.NarrowBelow): the same moment the Today room drops its day
// column, the Bloop room drops its controls column under the stage.
public static class RoomLayouts
{
    public static RoomWidth Classify(double width) => width > 0 && width < RoomSwitcherState.NarrowBelow ? RoomWidth.Narrow : RoomWidth.Wide;
}

// The Bloop room: the stage (live preview and the look tiles) and the controls (Customise, sounds, bond). Wide puts the
// controls in a 400 px column on the right; narrow stacks them under the stage.
public sealed record BloopRoomLayout(RoomWidth Class, bool TwoColumns, double ControlsWidth, double PreviewSize, double Padding)
{
    public const double ControlsColumn = 400;

    // A Customise tile (colour, hat, pot) and a look tile: wide enough for the longest single word of its label at the user's
    // text scale (1 = default, 1.5 = 150 %), never narrower than 112 px. Labels wrap onto more lines; a word never breaks.
    public static double TileWidth(double textScale) => Math.Ceiling(112 * Math.Max(1.0, textScale));

    public static BloopRoomLayout Evaluate(double width)
    {
        var cls = RoomLayouts.Classify(width);
        return cls == RoomWidth.Wide
            ? new(cls, true, ControlsColumn, 220, 24)
            : new(cls, false, 0, width > 0 && width < 560 ? 140 : 180, width > 0 && width < 560 ? 16 : 20);
    }
}

// The Garden room: Sprout's four stages on a shelf. Four across, two by two only in the narrowest window; the shelf does not
// scroll sideways.
public sealed record GardenShelfLayout(RoomWidth Class, int Columns, int Rows, double PotSize, double Padding)
{
    public static GardenShelfLayout Evaluate(double width)
    {
        var cls = RoomLayouts.Classify(width);
        if (width > 0 && width < 620) return new(cls, 2, 2, width < 420 ? 84 : 112, 16);
        return new(cls, 4, 1, cls == RoomWidth.Wide ? 132 : 104, cls == RoomWidth.Wide ? 24 : 20);
    }

    // The stages, in order, with the English-free asset ids the shelf draws; the current stage (1 to 4) is the one marked
    // "you are here". Desk Pal does not track Sprout's growth yet, so the shelf is a gallery: the stored stage is shown as it is
    // and no stage is ever made up.
    public static readonly IReadOnlyList<(int Stage, string Asset, string LabelKey)> Stages =
    [
        (1, "sprout-growth-1-seedling", "Garden_Seedling"),
        (2, "sprout-growth-2-young", "Garden_Young"),
        (3, "sprout-growth-3-bushy", "Garden_Bushy"),
        (4, "sprout-growth-4-bloom", "Garden_Bloom"),
    ];

    public static int CurrentStage(int stored) => Math.Clamp(stored, 1, 4);
}
