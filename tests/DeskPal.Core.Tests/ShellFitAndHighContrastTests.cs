using System.Text.RegularExpressions;
using System.Xml.Linq;
using DeskPal.Core;

namespace DeskPal.Core.Tests;

// The shell at its narrowest supported width (860 px) and at 1280 px, at 100% and 150% text size, in every locale:
// nothing in the title bar or the switcher row may be clipped. Text widths are estimated per script on the generous
// side (Segoe UI averages under 0.6 em per Latin character; CJK, kana and Hangul take a full em). The off-screen
// harness logs the measured fit of the real controls ("shell fit: ... ok/CLIPPED") for the captured sizes.
public sealed class ShellFitAndHighContrastTests
{
    private static readonly string[] Locales = Directory.EnumerateDirectories(TestRepo.App("Strings")).Select(Path.GetFileName).OfType<string>().ToArray();

    private static Dictionary<string, string> Strings(string locale) =>
        XDocument.Load(Path.Combine(TestRepo.App("Strings"), locale, "Resources.resw")).Root!.Elements("data")
            .ToDictionary(d => (string)d.Attribute("name")!, d => (string)d.Element("value")!, StringComparer.Ordinal);

    private static bool Wide(char c) =>
        c is >= '\u1100' and <= '\u11FF' or >= '\u2E80' and <= '\u9FFF' or >= '\uAC00' and <= '\uD7AF' or >= '\uF900' and <= '\uFAFF' or >= '\uFF00' and <= '\uFF60';

    // Estimated width of a single line of text at a font size, scaled by the user's text size.
    public static double TextWidth(string text, double size, double scale) =>
        text.Sum(c => Wide(c) ? size : c == ' ' ? size * 0.3 : size * 0.6) * scale;

    public static IEnumerable<object[]> Cases() =>
        from locale in Directory.EnumerateDirectories(TestRepo.App("Strings")).Select(Path.GetFileName).OfType<string>()
        from scale in new[] { 1.0, 1.5 }
        from width in new[] { 860.0, 1280.0 }
        select new object[] { locale, scale, width };

    [Theory]
    [MemberData(nameof(Cases))]
    public void TheSwitcherRow_FitsWithBackOpen(string locale, double scale, double width)
    {
        var s = Strings(locale);
        var state = RoomSwitcherState.Evaluate(new RoomSwitcherInput(ShellRoom.Today, ShellSurface.Settings, width));
        // Each segment: padding, 16 px icon, 6 px gap, label (semibold when selected: +8%); the track adds 3 + 1 per side.
        var segments = state.Segments.Sum(g =>
            Math.Max(state.SegmentMinWidth, 2 * state.SegmentPadding + (16 + 6) * scale + TextWidth(s[g.LabelKey], 14, scale) * 1.08));
        var switcher = segments + 8;
        Assert.True(switcher <= width - 24, $"{locale} {scale:P0} {width}: switcher {switcher:F0} px in {width}");
        // Back sits in the left third (equal outer columns), so it needs (width - switcher) / 2.
        var back = 12 + 10 + 12 + 14 * scale + 8 + TextWidth(s["Shell_Back"], 14, scale) + 8;
        Assert.True(back <= (width - switcher) / 2, $"{locale} {scale:P0} {width}: Back {back:F0} px, left third {(width - switcher) / 2:F0} px");
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void TheTitleBar_KeepsEveryControlWhole_AndThePillAtLeastItsMinimum(string locale, double scale, double width)
    {
        var s = Strings(locale);
        var state = RoomSwitcherState.Evaluate(new RoomSwitcherInput(ShellRoom.Today, ShellSurface.None, width));
        var left = 2 + 6 + 24 + 4 + 10 * scale + 6 + 6 + TextWidth(s["Main_Title"], 13, scale) * 1.05 + 12;
        // Pause: its label is capped (110 narrow, 160 wide) and trims; the split part is about 36 px.
        var pause = 10 + 13 * scale + 6 + (state.Narrow ? 110 : 160) + 8 + 36 + 4;
        var gear = 36 + 4;
        // The Pro chip only when wide; its text is capped at 200 px and trims (full text in the tooltip and name).
        var pro = state.ProChipInTitleBar ? 10 + 12 * scale + 6 + 200 + 10 + 8 : 0;
        var caption = 138;
        var pill = width - left - pause - gear - pro - caption;
        Assert.True(pill >= 120 + 16, $"{locale} {scale:P0} {width}: {pill:F0} px left for the palette pill");
    }

    // ---- high contrast: a contract, because the off-screen harness cannot switch the system to a contrast theme ----

    [Fact]
    public void InHighContrast_EverySwitcherBrush_IsASystemColour()
    {
        var hc = DpPalette.For(DpTheme.HighContrast);
        foreach (var key in new[] { DpPalette.SwitcherTrack, DpPalette.SwitcherTrackBorder, DpPalette.SwitcherText, DpPalette.SwitcherIndicator,
                     DpPalette.SwitcherIndicatorBorder, DpPalette.SwitcherIndicatorText, DpPalette.SwitcherUnderline })
            Assert.StartsWith(DpPalette.SysPrefix, hc[key], StringComparison.Ordinal);
        Assert.Equal(DpPalette.Highlight, hc[DpPalette.SwitcherIndicator]);
        Assert.Equal(DpPalette.HighlightText, hc[DpPalette.SwitcherIndicatorText]);
    }

    [Fact]
    public void TheShell_UsesThemeResourcesOnly_AndKeyboardOnlyFocusVisuals()
    {
        var shell = string.Join("\n", new[] { TestRepo.App("MainWindow.cs") }
            .Concat(Directory.EnumerateFiles(TestRepo.App("Shell"), "*.cs")).Select(File.ReadAllText));
        // No colour literals in the shell's code (only Transparent for hit-testing), so contrast themes repaint everything.
        Assert.DoesNotMatch(new Regex(@"Color\.FromArgb|ColorHelper\.FromArgb|""#[0-9A-Fa-f]{6,8}"""), shell);
        Assert.DoesNotMatch(new Regex(@"Microsoft\.UI\.Colors\.(?!Transparent)\w+"), shell);
        // Brushes come from styles (ThemeResource resolves per element theme), never a snapshot of a dictionary brush.
        Assert.DoesNotMatch(new Regex(@"\(Brush\)Application\.Current\.Resources\["), shell);

        var xaml = File.ReadAllText(TestRepo.App("App.xaml"));
        foreach (var style in new[] { "DpTitleBarButtonStyle", "DpPalettePillStyle", "DpRoomSegmentStyle", "DpSwitcherTrackStyle", "DpSwitcherIndicatorStyle",
                     "DpSwitcherUnderlineStyle", "DpSwitcherTextStyle", "DpSwitcherSelectedTextStyle", "DpKeycapStyle", "DpCautionIconStyle" })
        {
            var start = xaml.IndexOf($"x:Key=\"{style}\"", StringComparison.Ordinal);
            Assert.True(start > 0, style + " missing");
            var body = xaml[start..xaml.IndexOf("</Style>", start, StringComparison.Ordinal)];
            Assert.DoesNotMatch(new Regex(@"Value=""#"), body);
            Assert.DoesNotMatch(new Regex(@"\{StaticResource \w+Brush\}"), body);
        }
        // Focus rings: system focus visuals (shown for keyboard focus only), in the identity link colour (Hotlight in HC).
        foreach (var style in new[] { "DpTitleBarButtonStyle", "DpRoomSegmentStyle" })
        {
            var start = xaml.IndexOf($"x:Key=\"{style}\"", StringComparison.Ordinal);
            var body = xaml[start..xaml.IndexOf("</Style>", start, StringComparison.Ordinal)];
            Assert.Contains("<Setter Property=\"UseSystemFocusVisuals\" Value=\"True\" />", body, StringComparison.Ordinal);
            Assert.Contains("{ThemeResource DpIdentityLinkBrush}", body, StringComparison.Ordinal);
        }
        // The caption buttons follow the theme too.
        var appearance = File.ReadAllText(TestRepo.App("Appearance.cs"));
        Assert.Contains("\"SystemColorWindowColor\" => 5", appearance, StringComparison.Ordinal);
        Assert.Contains("w.ExtendsContentIntoTitleBar ? Microsoft.UI.Colors.Transparent : bg", appearance, StringComparison.Ordinal);
    }

    [Fact]
    public void LocalesUnderTest_AreAllTwenty() => Assert.Equal(20, Locales.Length);
}
