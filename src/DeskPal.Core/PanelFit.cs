namespace DeskPal.Core;

// Vertical size and position of a tray panel inside its monitor's work area, in physical pixels.
// Scrolls is true when the content is taller than the room: the panel then takes all the room and its middle scrolls,
// while the pinned rows (Exit) stay whole.
public readonly record struct PanelFit(int Top, int Height, bool Scrolls)
{
    public static PanelFit Vertical(double contentDip, double scale, int workTop, int workBottom, int gapPx, int preferredTop)
    {
        var room = Math.Max(1, workBottom - workTop - 2 * gapPx);
        var wanted = (int)Math.Ceiling(contentDip * scale);
        var height = Math.Min(wanted, room);
        var top = Math.Max(workTop + gapPx, Math.Min(preferredTop, workBottom - height - gapPx));
        return new PanelFit(top, height, wanted > room);
    }
}
