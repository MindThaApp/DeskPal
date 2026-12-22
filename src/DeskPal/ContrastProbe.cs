// Scratch contrast probe (not for commit). Reads the real pixels of every visible text and icon and counts readings below the limit.
using System.Globalization;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace DeskPal;

internal static class ContrastProbe
{
    public const double TextMin = 4.5, LargeMin = 3.0;

    static double Lum(uint c)
    {
        double L(int v) { var x = v / 255.0; return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }
        return 0.2126 * L((int)(c >> 16 & 255)) + 0.7152 * L((int)(c >> 8 & 255)) + 0.0722 * L((int)(c & 255));
    }
    static double Ratio(uint a, uint b) { var x = Lum(a); var y = Lum(b); var (hi, lo) = x >= y ? (x, y) : (y, x); return (hi + 0.05) / (lo + 0.05); }
    static string Hex(uint c) => "#" + c.ToString("X6");

    static uint Over(byte r, byte g, byte b, byte a, uint baseC)
    {
        if (a == 255) return (uint)(r << 16 | g << 8 | b);
        var rest = 255 - a;
        return (uint)(Math.Min(255, r + (int)(baseC >> 16 & 255) * rest / 255) << 16 | Math.Min(255, g + (int)(baseC >> 8 & 255) * rest / 255) << 8 | Math.Min(255, b + (int)(baseC & 255) * rest / 255));
    }

    static (uint Bg, uint Ink, double Ratio)? Read(byte[] px, int w, int h, int x, int y, int bw, int bh, uint baseC)
    {
        var right = Math.Min(w, x + bw); var bottom = Math.Min(h, y + bh); x = Math.Max(0, x); y = Math.Max(0, y);
        if (right <= x || bottom <= y) return null;
        var counts = new Dictionary<uint, int>();
        for (var r = y; r < bottom; r++)
            for (var c = x; c < right; c++)
            {
                var i = (r * w + c) * 4;
                var col = Over(px[i + 2], px[i + 1], px[i], px[i + 3], baseC);
                counts[col] = counts.GetValueOrDefault(col) + 1;
            }
        var bg = counts.MaxBy(p => p.Value).Key; var ink = bg; var best = 1.0;
        foreach (var (col, n) in counts) { if (n < 3) continue; var q = Ratio(col, bg); if (q > best) { best = q; ink = col; } }
        return (bg, ink, best);
    }

    // Walks the tree, reads pixels of root (already rendered into px), and returns report lines.
    public static List<string> Run(FrameworkElement root, byte[] px, int w, int h, uint baseC, string tag)
    {
        var lines = new List<string>();
        int checkedN = 0, failed = 0, skipped = 0;
        var sx = w / Math.Max(1.0, root.ActualWidth); var sy = h / Math.Max(1.0, root.ActualHeight);
        var seen = new HashSet<string>();
        void Walk(DependencyObject node, bool enabled)
        {
            if (node is UIElement ui && (ui.Visibility != Visibility.Visible || ui.Opacity < 0.05)) return;
            if (node is Control ctl) enabled &= ctl.IsEnabled;
            if (node is FrameworkElement fe)
            {
                string? name = null; double min = TextMin;
                if (fe is TextBlock { Text.Length: > 0 } tb && !string.IsNullOrWhiteSpace(tb.Text))
                {
                    if (tb.Text.All(c => c is >= '\uE000' and <= '\uF8FF')) { name = $"icon U+{(int)tb.Text[0]:X4}"; min = LargeMin; }
                    else { name = "\"" + (tb.Text.Length > 30 ? tb.Text[..30] : tb.Text).ReplaceLineEndings(" ") + "\""; if (tb.FontSize >= 24 || (tb.FontSize >= 18.66 && tb.FontWeight.Weight >= FontWeights.SemiBold.Weight)) min = LargeMin; }
                }
                else if (fe is FontIcon) { name = "fonticon"; min = LargeMin; }
                if (name is not null && fe.ActualWidth >= 1 && fe.ActualHeight >= 1)
                {
                    try
                    {
                        var box = fe.TransformToVisual(root).TransformBounds(new Rect(0, 0, fe.ActualWidth, fe.ActualHeight));
                        var shown = box; shown.Intersect(new Rect(0, 0, root.ActualWidth, root.ActualHeight));
                        var clipped = false;
                        for (DependencyObject? p = VisualTreeHelper.GetParent(fe); p is not null && !clipped; p = VisualTreeHelper.GetParent(p))
                            if (p is ScrollViewer sv && sv.ActualWidth > 0) { var sb = sv.TransformToVisual(root).TransformBounds(new Rect(0, 0, sv.ActualWidth, sv.ActualHeight)); sb.Intersect(shown); if (sb.IsEmpty || sb.Width * sb.Height < box.Width * box.Height / 2) clipped = true; }
                        if (shown.IsEmpty || shown.Width * shown.Height < box.Width * box.Height / 2 || clipped) { skipped++; }
                        else if (!enabled) { skipped++; }
                        else
                        {
                            var r = Read(px, w, h, (int)Math.Floor(shown.X * sx), (int)Math.Floor(shown.Y * sy), (int)Math.Ceiling(shown.Width * sx), (int)Math.Ceiling(shown.Height * sy), baseC);
                            if (r is { } f)
                            {
                                checkedN++;
                                var where = "";
                                for (DependencyObject? p = fe; p is not null; p = VisualTreeHelper.GetParent(p)) if (p is FrameworkElement { Name.Length: > 0 } nf) { where = " in " + nf.Name; break; }
                                var text = string.Create(CultureInfo.InvariantCulture, $"{tag} {name}{where} at {shown.X:F0},{shown.Y:F0} {Hex(f.Ink)} on {Hex(f.Bg)} {f.Ratio:F2}");
                                if (f.Ratio < min && seen.Add(text)) { failed++; lines.Add($"FAIL {text} (needs {min:F1})"); }
                            }
                        }
                    }
                    catch (Exception) { skipped++; }
                }
            }
            var n = VisualTreeHelper.GetChildrenCount(node);
            for (var i = 0; i < n; i++) Walk(VisualTreeHelper.GetChild(node, i), enabled);
        }
        Walk(root, true);
        lines.Add($"SUMMARY {tag} checked={checkedN} below={failed} skipped={skipped} windowsApp={Application.Current.RequestedTheme} rootActual={root.ActualTheme}");
        return lines;
    }
}

