using Xunit;

namespace DeskPal.Core.Tests;

// The tray menu must never end below the work area: the panel is clamped into it and, when the content is taller than
// the room, the middle scrolls while the pinned Exit row stays whole.
public class PanelFitTests
{
    private const int Gap = 8;

    // Info strip (title, status, holds, stats: each wraps in long languages) + menu rows + opened submenus, in DIPs.
    private static double Content(double textScale, int extraRows, int wrappedLines)
    {
        const double row = 36, spacing = 2, chrome = 12 + 4 + 8 + 1 + 4;
        var rowH = Math.Max(row, 16 * textScale + 16);
        var info = (14 + 12 * 3 + 12 * wrappedLines) * textScale + 18 + 9;
        return chrome + info + (10 + extraRows) * (rowH + spacing);
    }

    public static IEnumerable<object[]> Cases()
    {
        foreach (var scale in new[] { 1.0, 1.25, 1.5, 2.0 })
        foreach (var text in new[] { 1.0, 1.5, 2.25 })
        foreach (var work in new[] { 600, 728, 1032, 1392 })
        foreach (var extra in new[] { 0, 3, 6 })
        foreach (var bottomEdge in new[] { true, false })
            yield return [scale, text, work, extra, bottomEdge];
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Panel_StaysInsideTheWorkArea_AndScrollsOnlyWhenItMust(double scale, double text, int workDip, int extra, bool bottomEdge)
    {
        var workBottom = (int)(workDip * scale);
        var gap = (int)Math.Round(Gap * scale);
        var content = Content(text, extra, 2);
        var preferred = bottomEdge ? workBottom - (int)Math.Ceiling(content * scale) - gap : gap;

        var fit = PanelFit.Vertical(content, scale, 0, workBottom, gap, preferred);

        Assert.True(fit.Top >= gap, "starts inside the work area");
        Assert.True(fit.Top + fit.Height <= workBottom - gap, "ends inside the work area, so the Exit row is not cut off");
        Assert.Equal(content * scale > workBottom - 2 * gap, fit.Scrolls);
        if (!fit.Scrolls) Assert.True(fit.Height >= (int)Math.Ceiling(content * scale));
    }

    [Fact]
    public void TrayAtTheBottom_ShiftsUpInsteadOfOverflowing()
    {
        // Preferred top would push the bottom 40 px below the work area.
        var fit = PanelFit.Vertical(500, 1.0, 0, 728, 8, 268);
        Assert.Equal(220, fit.Top);
        Assert.Equal(500, fit.Height);
        Assert.False(fit.Scrolls);
    }

    [Fact]
    public void TooTall_TakesTheRoom_AndScrolls()
    {
        var fit = PanelFit.Vertical(900, 1.5, 0, 768, 12, 0);
        Assert.Equal(12, fit.Top);
        Assert.Equal(744, fit.Height);
        Assert.True(fit.Scrolls);
    }
}
