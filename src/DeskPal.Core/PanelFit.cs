namespace DeskPal.Core;

// Vertical size and position of a tray panel inside its monitor's work area, in physical pixels.
// Scrolls is true when the content is taller than the room: the panel then takes all the room and its middle scrolls,
// while the pinned rows (Exit) stay whole.
public readonly record struct PanelFit(int Top, int Height, bool Scrolls)
{
    public static PanelFit Vertical(double contentDip, double scale, int workTop, int workBottom, int gapPx, int preferredTop) =>
        Vertical((int)Math.Ceiling(contentDip * scale), workTop, workBottom, gapPx, preferredTop);

    public static PanelFit Vertical(int wanted, int workTop, int workBottom, int gapPx, int preferredTop)
    {
        var room = Math.Max(1, workBottom - workTop - 2 * gapPx);
        var height = Math.Min(wanted, room);
        var top = Math.Max(workTop + gapPx, Math.Min(preferredTop, workBottom - height - gapPx));
        return new PanelFit(top, height, wanted > room);
    }
}

// How a tray panel arrives at its window size. The frame (outer size minus client area) is known only after the window
// was sized, so one layout sizes it, reads the result back and sizes it again when that taught something new.
public sealed class PanelSizing
{
    public const int MaxPasses = 3;

    private int _passes;

    public int FrameWidth { get; private set; }
    public int FrameHeight { get; private set; }

    // A new opening: the window may be on another monitor, so its frame is learned again.
    public void Open() => FrameWidth = FrameHeight = 0;

    public void BeginLayout() => _passes = 0;

    // After the window was asked for one outer size and got another (or the same). True: measure and size it again.
    public bool AnotherPass(int askedWidth, int askedHeight, int outerWidth, int outerHeight, int clientWidth, int clientHeight)
    {
        _passes++;
        if (clientWidth <= 0) return false;
        var settled = outerWidth == askedWidth && outerHeight == askedHeight
            && outerWidth - clientWidth == FrameWidth && outerHeight - clientHeight == FrameHeight;
        // Out of passes: whatever the window is now is accepted, or two answers that take turns would keep it going for ever.
        if (settled || _passes >= MaxPasses) return false;
        FrameWidth = outerWidth - clientWidth;
        FrameHeight = outerHeight - clientHeight;
        return true;
    }
}
