using System.Globalization;
using System.Text.RegularExpressions;

namespace DeskPal.Core.Tests;

// Contrast as a test (Light, Dark and the four Windows contrast themes).
//
// Source of the numbers: the colour identity section of DeskPal-CONCEPT.md (Midnight Ink and the break-family
// glyph colours) and the Windows contrast theme files. The constants are copied here on purpose, so a later edit of
// the app's colours cannot quietly change what the test expects.
//
// Two groups:
//  1. Arithmetic on the planned colours (always runs). It proves the planned pairs really reach 4.5:1 text / 3:1 fill,
//     and that the numbers quoted in the concept are right.
//  2. Checks on the app itself (identity brushes, no AccentButtonStyle on primaries, no default link colours, no
//     Opacity on secondary text). They need the batch 2 brushes, so they are skipped with that reason until
//     Appearance.cs defines them. Set DESKPAL_CONTRAST_FORCE=1 to run them against the current build: on the old
//     build every one of them fails, which is the point of the row.
public class DeskPalColourContrastTests
{
    // ---- colour arithmetic (WCAG 2) ----

    internal static double Luminance(string hex)
    {
        var h = hex.TrimStart('#');
        double Channel(int i)
        {
            var c = int.Parse(h.AsSpan(i, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
            return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Channel(0) + 0.7152 * Channel(2) + 0.0722 * Channel(4);
    }

    internal static double Ratio(string a, string b)
    {
        var (hi, lo) = (Luminance(a), Luminance(b));
        if (hi < lo) (hi, lo) = (lo, hi);
        return (hi + 0.05) / (lo + 0.05);
    }

    [Fact]
    public void Ratio_MatchesKnownValues()
    {
        Assert.Equal(21.0, Ratio("#000000", "#FFFFFF"), 1);
        Assert.Equal(1.0, Ratio("#777777", "#777777"), 3);
        Assert.Equal(Ratio("#012837", "#FFFFFF"), Ratio("#FFFFFF", "#012837"), 6);
    }

    // ---- the planned colours ----

    private const string Mica = "#F3F3F3";        // Mica base, light
    private const string Card = "#FFFFFF";        // plain card, light
    private const string DarkPage = "#202020";    // page and plain card, dark
    private const string DarkRaised = "#2B2B2B";  // raised surface, dark

    // name, foreground, background, minimum, ratio quoted in the concept (0 = not quoted)
    public static IEnumerable<object[]> IdentityPairs() =>
    [
        ["Light primary label on fill", "#FFFFFF", "#012837", 4.5, 15.4],
        ["Light primary fill vs Mica", "#012837", Mica, 3.0, 13.9],
        ["Light hover label on fill", "#FFFFFF", "#0E3A4C", 4.5, 12.2],
        ["Light link on white", "#012837", Card, 4.5, 15.4],
        ["Light link on Mica", "#012837", Mica, 4.5, 13.9],
        ["Dark primary label on fill", "#04222C", "#A3EAF5", 4.5, 12.3],
        ["Dark primary fill vs page", "#A3EAF5", DarkPage, 3.0, 12.1],
        ["Dark hover label on fill", "#04222C", "#8FDCE9", 4.5, 10.7],
        ["Dark link on page", "#A3EAF5", DarkPage, 4.5, 12.1],
        ["Dark link on raised", "#A3EAF5", DarkRaised, 4.5, 10.6],
    ];

    [Theory]
    [MemberData(nameof(IdentityPairs))]
    public void IdentityPair_ReachesItsMinimum_AndMatchesTheConcept(string name, string fg, string bg, double min, double quoted)
    {
        var ratio = Ratio(fg, bg);
        Assert.True(ratio >= min, $"{name}: {ratio:F2}:1 is below {min}:1");
        if (quoted > 0) Assert.True(Math.Abs(ratio - quoted) <= 0.1, $"{name}: concept says {quoted}:1, computed {ratio:F2}:1");
    }

    // Break families are glyph-only: the glyph needs 3:1 on the page in both themes, the family word as text needs
    // 4.5:1 on the plain card only (never on a tint). Quoted text ratios: light 5.4 / 5.9 / 6.1, dark 8.0 / 6.3 / 8.0.
    public static IEnumerable<object[]> Families() =>
    [
        ["Move", "#B34A0A", "#FF9F5A", 5.4, 8.0],
        ["Eyes", "#4F52D9", "#9496FF", 5.9, 6.3],
        ["Water", "#0A6E69", "#45C9C0", 6.1, 8.0],
    ];

    [Theory]
    [MemberData(nameof(Families))]
    public void BreakFamily_GlyphAndWord_ReachTheirMinimums(string family, string light, string dark, double lightQuoted, double darkQuoted)
    {
        Assert.True(Ratio(light, Mica) >= 3.0, $"{family} glyph on Mica (light)");
        Assert.True(Ratio(dark, DarkPage) >= 3.0, $"{family} glyph on page (dark)");
        var onCard = Ratio(light, Card);
        var onDark = Ratio(dark, DarkPage);
        Assert.True(onCard >= 4.5, $"{family} word on the plain card (light): {onCard:F2}");
        Assert.True(onDark >= 4.5, $"{family} word on the plain card (dark): {onDark:F2}");
        Assert.True(Math.Abs(onCard - lightQuoted) <= 0.1, $"{family} light: concept {lightQuoted}, computed {onCard:F2}");
        Assert.True(Math.Abs(onDark - darkQuoted) <= 0.1, $"{family} dark: concept {darkQuoted}, computed {onDark:F2}");
    }

    // The four Windows 11 contrast themes. Values are the theme files' own system colours
    // (hcblack = Aquatic, hcwhite = Desert, hc1 = Dusk, hc2 = Night sky): Window, WindowText, Highlight, HighlightText,
    // Hotlight (links), ButtonFace, ButtonText, GrayText. In high contrast Desk Pal uses SystemColorHighlight for the
    // primary, SystemColorHotlight for links and focus, and never its own colours.
    public static IEnumerable<object[]> ContrastThemes() =>
    [
        ["Aquatic", "#202020", "#FFFFFF", "#8EE3F0", "#263B50", "#75E9FC", "#202020", "#FFFFFF", "#A6A6A6"],
        ["Desert", "#FFFAEF", "#3D3D3D", "#903909", "#FFF5E3", "#1C5E75", "#FFFAEF", "#202020", "#676767"],
        ["Dusk", "#2D3236", "#FFFFFF", "#A1BFDE", "#212D3B", "#70EBDE", "#2D3236", "#B6F6F0", "#A6A6A6"],
        ["Night sky", "#000000", "#FFFFFF", "#D6B4FD", "#2B2B2B", "#8080FF", "#000000", "#FFEE32", "#A6A6A6"],
    ];

    [Theory]
    [MemberData(nameof(ContrastThemes))]
    public void ContrastTheme_SystemColourPairs_ReachTheirMinimums(string theme, string window, string windowText, string highlight,
        string highlightText, string hotlight, string buttonFace, string buttonText, string grayText)
    {
        Assert.True(Ratio(windowText, window) >= 4.5, $"{theme}: text on window");
        Assert.True(Ratio(highlightText, highlight) >= 4.5, $"{theme}: primary label on Highlight");
        Assert.True(Ratio(highlight, window) >= 3.0, $"{theme}: Highlight fill against the window");
        Assert.True(Ratio(hotlight, window) >= 4.5, $"{theme}: link (Hotlight) on window");
        Assert.True(Ratio(buttonText, buttonFace) >= 4.5, $"{theme}: ButtonText on ButtonFace");
        Assert.True(Ratio(grayText, window) >= 3.0, $"{theme}: disabled text on window");
    }

    // ---- the app itself (needs the batch 2 brushes) ----

    internal static bool IdentityBrushesExist() =>
        File.ReadAllText(TestRepo.App("Appearance.cs")).Contains("DpIdentity", StringComparison.Ordinal);

    internal static bool Forced() => Environment.GetEnvironmentVariable("DESKPAL_CONTRAST_FORCE") == "1";

    // Skipped (never passing) until the identity brushes exist or DESKPAL_CONTRAST_FORCE=1 asks for the run.
    public sealed class NeedsIdentityBrushesFactAttribute : FactAttribute
    {
        public NeedsIdentityBrushesFactAttribute()
        {
            if (!IdentityBrushesExist() && !Forced())
                Skip = "Needs the batch 2 identity brushes (DpIdentity* in Appearance.cs); set DESKPAL_CONTRAST_FORCE=1 to run it against the current build.";
        }
    }

    private static List<string> Hits(string pattern, bool xamlToo = true)
    {
        var rx = new Regex(pattern, RegexOptions.Compiled);
        var hits = new List<string>();
        foreach (var file in TestRepo.AppSourceFiles())
        {
            if (!xamlToo && file.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase)) continue;
            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
                if (rx.IsMatch(lines[i])) hits.Add($"{Path.GetFileName(file)}:{i + 1}");
        }
        return hits;
    }

    [NeedsIdentityBrushesFact]
    public void AppearanceDefinesTheIdentityAndFamilyBrushes_ForEveryTheme()
    {
        var text = File.ReadAllText(TestRepo.App("Appearance.cs"));
        foreach (var name in new[] { "DpIdentityBrush", "DpIdentityOnBrush", "DpIdentityLinkBrush", "DpFamilyMoveBrush", "DpFamilyEyesBrush", "DpFamilyWaterBrush" })
            Assert.True(text.Contains(name, StringComparison.Ordinal), $"Appearance.cs does not define {name} (identity brushes are missing).");
        Assert.Contains("SystemColorHighlightColor", text, StringComparison.Ordinal);
        Assert.Contains("SystemColorHotlightColor", text, StringComparison.Ordinal);
    }

    [NeedsIdentityBrushesFact]
    public void NoPrimaryButton_UsesTheWindowsAccentStyle() =>
        Assert.Empty(Hits("AccentButtonStyle"));

    [NeedsIdentityBrushesFact]
    public void NoLink_UsesTheDefaultHyperlinkColour() =>
        Assert.Empty(Hits(@"<HyperlinkButton(?![^>]*(Foreground|Style)=)|new HyperlinkButton\s*\{(?![^}]*(Foreground|Style)\s*=)"));

    [NeedsIdentityBrushesFact]
    public void NoSecondaryText_IsMadeByOpacity() =>
        Assert.Empty(Hits(@"Opacity\s*=\s*""?0?\.[5-8]"));

    // The resolver for the dictionary values (Light, Dark, four contrast themes) comes with the brushes.
    [Fact(Skip = "Needs the batch 2 brushes: resolve every DpIdentity*/DpFamily* brush from Appearance.cs for Light, Dark and the four contrast themes, then assert 4.5:1 text and 3:1 glyph with Ratio().")]
    public void EveryBrush_ResolvedFromTheDictionary_ReachesItsMinimum_InSixThemes() { }
}
