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

// The height a panel's content wants by itself, in DIPs, read from a finished layout. XAML limits DesiredSize to the client
// area, so content that grew shows up as an actual size beyond it or as rows a scroller had to hide.
public static class PanelContent
{
    public static double OwnHeight(double desired, double actual, double client, double hiddenByScroller) =>
        (actual > client + 0.5 ? Math.Max(desired, actual) : desired) + hiddenByScroller;
}

// How a tray panel arrives at its window size. The frame (outer size minus client area) is known only after the window
// was sized, so one layout sizes it, reads the result back and sizes it again when that taught something new.
public sealed class PanelSizing
{
    public const int MaxPasses = 3;

    // Corrections in a row while a panel is open and its content changes by itself.
    public const int MaxCorrections = 3;

    private int _passes;
    private int _corrections;

    public int FrameWidth { get; private set; }
    public int FrameHeight { get; private set; }

    // A new opening: the window may be on another monitor, so its frame is learned again.
    public void Open()
    {
        FrameWidth = FrameHeight = 0;
        _corrections = 0;
    }

    // The panel itself says that its content changed.
    public void Relayout() => _corrections = 0;

    // After a layout of an open panel. True: the window does not match its content (in pixels) any more, size it again.
    public bool NeedsCorrection(int needed, int room, int outerWidth, int outerHeight, int clientWidth, int clientHeight)
    {
        // Content taller than the room keeps the full height; once it is shorter, the window follows it down again.
        var wanted = Math.Min(needed + FrameHeight, room);
        if (wanted == outerHeight && outerWidth - clientWidth == FrameWidth && outerHeight - clientHeight == FrameHeight)
        {
            _corrections = 0;
            return false;
        }
        if (_corrections >= MaxCorrections) return false;
        _corrections++;
        return true;
    }

    public void BeginLayout() => _passes = 0;

    // After the window was asked for one outer size and got another (or the same). True: measure and size it again.
    public bool AnotherPass(int askedWidth, int askedHeight, int outerWidth, int outerHeight, int clientWidth, int clientHeight)
    {
        _passes++;
        if (clientWidth <= 0) return false;
        var settled = outerWidth == askedWidth && outerHeight == askedHeight
            && outerWidth - clientWidth == FrameWidth && outerHeight - clientHeight == FrameHeight;
        // Out of passes: whatever the window is now is accepted, or two answers that take turns would keep it going for ever.
        if (settled) return false;
        if (_passes >= MaxPasses)
        {
            _corrections = MaxCorrections;
            return false;
        }
        FrameWidth = outerWidth - clientWidth;
        FrameHeight = outerHeight - clientHeight;
        return true;
    }
}
