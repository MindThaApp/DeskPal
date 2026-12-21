namespace DeskPal.Core;

public enum SkyPhase { Day, Evening, Night }

// The Today stage's desk scene: what the window shows and where the wall clock's hands point, from the time of day.
public static class DeskScene
{
    // Morning to late afternoon is day (sun), early evening is sunset (low sun), the rest is night (moon).
    public static SkyPhase Phase(int hour) => hour switch
    {
        >= 6 and < 17 => SkyPhase.Day,
        >= 17 and < 20 => SkyPhase.Evening,
        _ => SkyPhase.Night,
    };

    // Angles in degrees clockwise from 12 o'clock.
    public static (double Hour, double Minute) ClockAngles(TimeOnly time) =>
        ((time.Hour % 12 + time.Minute / 60.0) * 30, time.Minute * 6.0 + time.Second / 10.0);
}

// The quick-action dock under the greeting: a row of four equal buttons when each label fits whole on one line, a 2 x 2 block
// when it does not, and always 2 x 2 in a narrow window (concept section 3).
public static class DockLayout
{
    public const double Gap = 8;

    public static int Columns(bool narrow, double availableWidth, IReadOnlyList<double> naturalWidths)
    {
        if (narrow || naturalWidths.Count == 0) return 2;
        var cell = (availableWidth - 3 * Gap) / 4;
        return naturalWidths.All(w => w <= cell) ? 4 : 2;
    }

    // The width a cell gets for a label's text, after the button's padding and the 14 px icon with its 6 px gap.
    public static double LabelWidth(double availableWidth, int columns, double iconAndPadding)
    {
        var cell = (availableWidth - (columns - 1) * Gap) / columns;
        return cell - iconAndPadding;
    }
}
