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
//  2. Checks on the app itself (identity brushes defined for every theme, no Windows accent style on primaries, no
//     default link colours, no Opacity on secondary text), and the real brush table (DpPalette) resolved for Light,
//     Dark and the four contrast themes. On the build before the identity brushes every one of them failed, which is
//     the point of the row. No switch turns them off.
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

    // ---- the app itself ----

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

    [Fact]
    public void AppearanceDefinesTheIdentityAndFamilyBrushes_ForEveryTheme()
    {
        var palette = File.ReadAllText(Path.Combine(TestRepo.Root(), "src", "DeskPal.Core", "DpPalette.cs"));
        foreach (var name in new[] { "DpIdentityBrush", "DpIdentityOnBrush", "DpIdentityLinkBrush", "DpFamilyMoveBrush", "DpFamilyEyesBrush", "DpFamilyWaterBrush" })
            Assert.True(palette.Contains(name, StringComparison.Ordinal), $"DpPalette.cs does not define {name}.");
        var text = File.ReadAllText(TestRepo.App("Appearance.cs"));
        Assert.Contains("DefineBrushes", text, StringComparison.Ordinal);
        Assert.Contains("\"HighContrast\"", text, StringComparison.Ordinal);
        Assert.Contains("SystemColorHighlightColor", text, StringComparison.Ordinal);
        Assert.Contains("SystemColorHotlightColor", text, StringComparison.Ordinal);
        // Live refresh: a Windows contrast or colour change re-applies the brushes while the app runs.
        Assert.Contains("HighContrastChanged", text, StringComparison.Ordinal);
        Assert.Contains("ColorValuesChanged", text, StringComparison.Ordinal);
        // The styles the pages use exist.
        var xaml = File.ReadAllText(TestRepo.App("App.xaml"));
        Assert.Contains("x:Key=\"DpPrimaryButtonStyle\"", xaml, StringComparison.Ordinal);
        Assert.Contains("x:Key=\"DpLinkButtonStyle\"", xaml, StringComparison.Ordinal);
    }

    [Fact]
    public void NoPrimaryButton_UsesTheWindowsAccentStyle() =>
        Assert.Empty(Hits("AccentButtonStyle"));

    [Fact]
    public void NoLink_UsesTheDefaultHyperlinkColour() =>
        Assert.Empty(Hits(@"<HyperlinkButton(?![^>]*(Foreground|Style)=)|new HyperlinkButton\s*\{(?![^}]*(Foreground|Style)\s*=)"));

    // A HyperlinkButton built over several lines must also name a style; the one-line scan above cannot see that.
    [Fact]
    public void NoMultiLineLink_UsesTheDefaultHyperlinkColour()
    {
        var rx = new Regex(@"new HyperlinkButton\s*\{[^;]*?\};", RegexOptions.Singleline);
        var hits = new List<string>();
        foreach (var file in TestRepo.AppSourceFiles().Where(f => f.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)))
            foreach (Match m in rx.Matches(File.ReadAllText(file)))
                if (!Regex.IsMatch(m.Value, @"\b(Style|Foreground)\s*=")) hits.Add(Path.GetFileName(file));
        Assert.Empty(hits);
    }

    [Fact]
    public void NoSecondaryText_IsMadeByOpacity() =>
        Assert.Empty(Hits(@"Opacity\s*=\s*""?0?\.[5-8]"));

    // Pages that read the framework's accent brushes (card borders, tour dots, trend bars) get Midnight Ink, because the
    // default accent overrides those brushes. A violet or Windows-blue default would show up in every one of them.
    [Fact]
    public void TheDefaultAccent_IsMidnightInk_AndOverridesTheFrameworkAccentBrushes()
    {
        Assert.Equal(AccentChoice.MidnightInk, new AppearanceSettings().Accent);
        var text = File.ReadAllText(TestRepo.App("Appearance.cs"));
        Assert.Contains("[AccentChoice.MidnightInk] = (\"012837\", \"A3EAF5\")", text, StringComparison.Ordinal);
        Assert.Contains("\"AccentFillColorDefaultBrush\"", text, StringComparison.Ordinal);
    }

    // ---- the real brush table, resolved for six themes ----

    private static readonly Dictionary<string, string[]> HighContrast = ContrastThemes().ToDictionary(
        r => (string)r[0],
        r => new[] { (string)r[1], (string)r[2], (string)r[3], (string)r[4], (string)r[5], (string)r[6], (string)r[7], (string)r[8] });

    private static string ResolveIn(string value, string[]? hc)
    {
        if (!value.StartsWith(DpPalette.SysPrefix, StringComparison.Ordinal)) return value.Length == 9 ? "#" + value[3..] : value;
        // hc: Window, WindowText, Highlight, HighlightText, Hotlight, ButtonFace, ButtonText, GrayText
        return value[DpPalette.SysPrefix.Length..] switch
        {
            "SystemColorHighlightColor" => hc![2],
            "SystemColorHighlightTextColor" => hc![3],
            "SystemColorHotlightColor" => hc![4],
            "SystemColorButtonTextColor" => hc![6],
            "SystemColorWindowColor" => hc![0],
            "SystemColorButtonFaceColor" => hc![5],
            _ => hc![1],
        };
    }

    [Fact]
    public void EveryBrush_ResolvedFromTheDictionary_ReachesItsMinimum_InSixThemes()
    {
        foreach (var (theme, page, raised, card) in new[] { (DpTheme.Light, Mica, Mica, Card), (DpTheme.Dark, DarkPage, DarkRaised, DarkPage) })
        {
            var b = DpPalette.For(theme);
            Assert.True(DpPalette.Keys.All(b.ContainsKey), theme + ": a brush is missing");
            string C(string key) => ResolveIn(b[key], null);
            Assert.True(Ratio(C(DpPalette.IdentityOn), C(DpPalette.Identity)) >= 4.5, theme + ": primary label on fill");
            Assert.True(Ratio(C(DpPalette.IdentityOn), C(DpPalette.IdentityHover)) >= 4.5, theme + ": label on hover");
            Assert.True(Ratio(C(DpPalette.IdentityOn), C(DpPalette.IdentityPressed)) >= 4.5, theme + ": label on pressed");
            Assert.True(Ratio(C(DpPalette.Identity), page) >= 3.0, theme + ": primary fill against the page");
            Assert.True(Ratio(C(DpPalette.Identity), raised) >= 3.0, theme + ": primary fill against a raised surface");
            Assert.True(Ratio(C(DpPalette.IdentityLink), page) >= 4.5, theme + ": link on the page");
            Assert.True(Ratio(C(DpPalette.IdentityLink), card) >= 4.5, theme + ": link on the card");
            Assert.True(Ratio(C(DpPalette.IdentityLinkHover), card) >= 4.5, theme + ": hovered link on the card");
            foreach (var family in new[] { DpPalette.FamilyMove, DpPalette.FamilyEyes, DpPalette.FamilyWater })
            {
                Assert.True(Ratio(C(family), page) >= 3.0, theme + ": " + family + " glyph on the page");
                Assert.True(Ratio(C(family), card) >= 4.5, theme + ": " + family + " word on the card");
            }
            // The room switcher: labels on the track, the selected label on its card, the identity underline against the card.
            Assert.True(Ratio(C(DpPalette.SwitcherText), C(DpPalette.SwitcherTrack)) >= 4.5, theme + ": room label on the track");
            Assert.True(Ratio(C(DpPalette.SwitcherIndicatorText), C(DpPalette.SwitcherIndicator)) >= 4.5, theme + ": selected room label on its card");
            Assert.True(Ratio(C(DpPalette.SwitcherUnderline), C(DpPalette.SwitcherIndicator)) >= 3.0, theme + ": selected room underline against its card");
            Assert.True(Ratio(C(DpPalette.SwitcherText), page) >= 4.5, theme + ": room label on the page");
        }
        foreach (var (name, hc) in HighContrast)
        {
            var b = DpPalette.For(DpTheme.HighContrast);
            string C(string key) => ResolveIn(b[key], hc);
            Assert.True(Ratio(C(DpPalette.IdentityOn), C(DpPalette.Identity)) >= 4.5, name + ": primary label on Highlight");
            Assert.True(Ratio(C(DpPalette.Identity), hc[0]) >= 3.0, name + ": Highlight against the window");
            Assert.True(Ratio(C(DpPalette.IdentityLink), hc[0]) >= 4.5, name + ": Hotlight link on the window");
            Assert.True(Ratio(C(DpPalette.IdentityBorder), hc[0]) >= 3.0, name + ": ButtonText border against the window");
            foreach (var family in new[] { DpPalette.FamilyMove, DpPalette.FamilyEyes, DpPalette.FamilyWater })
                Assert.True(Ratio(C(family), hc[0]) >= 4.5, name + ": " + family + " on the window");
            Assert.True(Ratio(C(DpPalette.SwitcherText), C(DpPalette.SwitcherTrack)) >= 4.5, name + ": room label (WindowText) on the track (Window)");
            Assert.True(Ratio(C(DpPalette.SwitcherIndicatorText), C(DpPalette.SwitcherIndicator)) >= 4.5, name + ": selected room (HighlightText on Highlight)");
            Assert.True(Ratio(C(DpPalette.SwitcherUnderline), C(DpPalette.SwitcherIndicator)) >= 3.0, name + ": selected underline against Highlight");
            Assert.True(Ratio(C(DpPalette.SwitcherTrackBorder), hc[0]) >= 3.0, name + ": track edge (ButtonText) against the window");
            Assert.True(Ratio(C(DpPalette.SwitcherIndicator), hc[0]) >= 3.0, name + ": selected card (Highlight) against the window");
        }
    }

    // The Garden shelf (sky, soil, sill, label text) and the Undo toast (surface, text, action link), added in batch 5.
    [Fact]
    public void TheShelfAndToastColours_ReachTheirMinimums_InSixThemes()
    {
        foreach (var theme in new[] { DpTheme.Light, DpTheme.Dark })
        {
            var b = DpPalette.For(theme);
            Assert.True(DpPalette.Keys.All(b.ContainsKey), theme + ": a brush is missing");
            string C(string key) => ResolveIn(b[key], null);
            Assert.True(Ratio(C(DpPalette.ShelfText), C(DpPalette.ShelfSky)) >= 4.5, theme + ": shelf title on the sky");
            Assert.True(Ratio(C(DpPalette.ShelfText), C(DpPalette.ShelfSoil)) >= 4.5, theme + ": stage name on the soil");
            Assert.True(Ratio(C(DpPalette.ShelfSill), C(DpPalette.ShelfSky)) >= 3.0, theme + ": sill line against the sky");
            Assert.True(Ratio(C(DpPalette.ShelfSill), C(DpPalette.ShelfSoil)) >= 3.0, theme + ": sill line against the soil");
            Assert.True(Ratio(C(DpPalette.ToastText), C(DpPalette.Toast)) >= 4.5, theme + ": toast text on the toast");
            Assert.True(Ratio(C(DpPalette.ToastAction), C(DpPalette.Toast)) >= 4.5, theme + ": Undo link on the toast");
        }
        foreach (var (name, hc) in HighContrast)
        {
            var b = DpPalette.For(DpTheme.HighContrast);
            Assert.True(DpPalette.Keys.All(b.ContainsKey), name + ": a brush is missing");
            string C(string key) => ResolveIn(b[key], hc);
            Assert.True(Ratio(C(DpPalette.ShelfText), C(DpPalette.ShelfSky)) >= 4.5, name + ": shelf title on the sky");
            Assert.True(Ratio(C(DpPalette.ShelfText), C(DpPalette.ShelfSoil)) >= 4.5, name + ": stage name on the soil");
            Assert.True(Ratio(C(DpPalette.ShelfSill), C(DpPalette.ShelfSky)) >= 3.0, name + ": sill line against the sky");
            Assert.True(Ratio(C(DpPalette.ToastText), C(DpPalette.Toast)) >= 4.5, name + ": toast text on the toast");
            Assert.True(Ratio(C(DpPalette.ToastAction), C(DpPalette.Toast)) >= 4.5, name + ": Undo link (Hotlight) on the toast");
        }
    }

    // Every theme dictionary has every key (the dictionaries are built from DpPalette.Keys, so a key missing from a map would fail here).
    [Fact]
    public void EveryThemeDictionary_HasEveryKey()
    {
        foreach (var theme in new[] { DpTheme.Light, DpTheme.Dark, DpTheme.HighContrast })
        {
            var b = DpPalette.For(theme);
            foreach (var key in DpPalette.Keys) Assert.True(b.ContainsKey(key), theme + " has no " + key);
            Assert.Equal(DpPalette.Keys.Count, b.Count);
        }
    }

    // The other accents the user can pick keep the same pairs.
    [Theory]
    [InlineData("0F6CBD", "479EF5")]
    [InlineData("0B7A75", "3CC4BC")]
    [InlineData("6B4FBB", "A58BF0")]
    [InlineData("B4325A", "F07A9C")]
    [InlineData("B5530F", "F2A15B")]
    public void ChosenAccent_KeepsTheLabelAndFillPairs(string light, string dark)
    {
        foreach (var (theme, page) in new[] { (DpTheme.Light, Mica), (DpTheme.Dark, DarkPage) })
        {
            var b = DpPalette.ForPreset(theme, "#" + light, "#" + dark);
            var fill = b[DpPalette.Identity];
            Assert.True(Ratio(b[DpPalette.IdentityOn], fill) >= 4.5, theme + " label on " + fill);
            Assert.True(Ratio(fill, page) >= 3.0, theme + " fill against the page " + fill);
            Assert.True(Ratio(b[DpPalette.IdentityLink], page) >= 4.5, theme + " link " + fill);
            Assert.True(Ratio(b[DpPalette.SwitcherUnderline], b[DpPalette.SwitcherIndicator]) >= 3.0, theme + " room underline " + fill);
        }
    }

    // The Today room: the desk scene, the ribbon track and hold hatching, the Now marker and the family rings and beads.
    // Graphics need 3:1 against what they sit on, text 4.5:1; the desk edge carries the identity but is never a large wash.
    [Fact]
    public void TheTodayRoomColours_ReachTheirMinimums_InSixThemes()
    {
        foreach (var (theme, page, raised, card) in new[] { (DpTheme.Light, Mica, Mica, Card), (DpTheme.Dark, DarkPage, DarkRaised, DarkPage) })
        {
            var b = DpPalette.For(theme);
            string C(string key) => ResolveIn(b[key], null);
            Assert.True(Ratio(C(DpPalette.DeskText), C(DpPalette.Desk)) >= 4.5, theme + ": desk label on the desk");
            Assert.True(Ratio(C(DpPalette.DeskEdge), C(DpPalette.Wall)) >= 3.0, theme + ": desk edge against the wall");
            Assert.True(Ratio(C(DpPalette.Identity), C(DpPalette.Wall)) >= 3.0, theme + ": the primary dock button against the wall");
            Assert.True(Ratio(C(DpPalette.RibbonTrack), card) >= 3.0, theme + ": ribbon track and skipped bead against the card");
            Assert.True(Ratio(C(DpPalette.RibbonTrack), raised) >= 3.0, theme + ": ribbon track against a raised card");
            Assert.True(Ratio(C(DpPalette.RibbonHold), card) >= 3.0, theme + ": hold hatching against the card");
            Assert.True(Ratio(C(DpPalette.Identity), card) >= 3.0, theme + ": the Now marker against the card");
            Assert.True(Ratio(C(DpPalette.IdentityOn), C(DpPalette.Identity)) >= 4.5, theme + ": the Now chip label on its fill");
            foreach (var family in new[] { DpPalette.FamilyMove, DpPalette.FamilyEyes, DpPalette.FamilyWater })
            {
                Assert.True(Ratio(C(family), card) >= 3.0, theme + ": " + family + " ring and bead against the card");
                Assert.True(Ratio(C(family), C(DpPalette.Wall)) >= 3.0, theme + ": " + family + " glyph against the wall");
            }
        }
        foreach (var (name, hc) in HighContrast)
        {
            var b = DpPalette.For(DpTheme.HighContrast);
            string C(string key) => ResolveIn(b[key], hc);
            Assert.True(Ratio(C(DpPalette.DeskText), C(DpPalette.Desk)) >= 4.5, name + ": desk label on the desk");
            Assert.True(Ratio(C(DpPalette.DeskEdge), C(DpPalette.Wall)) >= 4.5, name + ": desk edge against the wall");
            Assert.True(Ratio(C(DpPalette.RibbonTrack), hc[0]) >= 4.5, name + ": ribbon track on the window");
            Assert.True(Ratio(C(DpPalette.RibbonHold), hc[0]) >= 4.5, name + ": hold hatching on the window");
            foreach (var family in new[] { DpPalette.FamilyMove, DpPalette.FamilyEyes, DpPalette.FamilyWater })
                Assert.True(Ratio(C(family), hc[0]) >= 4.5, name + ": " + family + " ring on the window");
        }
    }

    // The desk follows the chosen accent: its label and edge keep their pairs for every preset.
    [Theory]
    [InlineData("0F6CBD", "479EF5")]
    [InlineData("0B7A75", "3CC4BC")]
    [InlineData("6B4FBB", "A58BF0")]
    [InlineData("B4325A", "F07A9C")]
    [InlineData("B5530F", "F2A15B")]
    public void TheDesk_KeepsItsPairs_ForEveryAccent(string light, string dark)
    {
        foreach (var theme in new[] { DpTheme.Light, DpTheme.Dark })
        {
            var b = DpPalette.ForPreset(theme, "#" + light, "#" + dark);
            Assert.True(Ratio(b[DpPalette.DeskText], b[DpPalette.Desk]) >= 4.5, theme + " desk label " + light);
            Assert.True(Ratio(b[DpPalette.DeskEdge], b[DpPalette.Wall]) >= 3.0, theme + " desk edge " + light);
        }
    }

    [Fact]
    public void ProMarkGradient_EveryStop_Reaches4Point5ContrastWithWhiteText()
    {
        foreach (var stop in new[] { DpPalette.ProStop1, DpPalette.ProStop2, DpPalette.ProStop3 })
        {
            var ratio = Ratio(DpPalette.ProForeground, stop);
            Assert.True(ratio >= 4.5, $"ProMark stop {stop} has {ratio:F2}:1 contrast with {DpPalette.ProForeground}, expected >= 4.5:1");
        }
        var pro = TestRepo.ReadApp("Pro.cs");
        Assert.Contains("DpPalette.ProStop1", pro, StringComparison.Ordinal);
        Assert.Contains("DpPalette.ProStop2", pro, StringComparison.Ordinal);
        Assert.Contains("DpPalette.ProStop3", pro, StringComparison.Ordinal);
    }

    [Fact]
    public void TrendsWizardAndQuickPanel_DoNotDimTextOrBarsWithOpacity()
    {
        var trends = TestRepo.ReadApp("WeeklyTrendsView.cs");
        Assert.DoesNotContain("Opacity =", trends, StringComparison.Ordinal);

        var quick = TestRepo.ReadApp("QuickPanelWindow.xaml.cs");
        Assert.DoesNotContain("0.45", quick, StringComparison.Ordinal);
        Assert.Contains("QuickTileHiddenStyle", quick, StringComparison.Ordinal);

        var wizard = TestRepo.ReadApp("WelcomeWizardWindow.cs");
        Assert.DoesNotContain("0.35", wizard, StringComparison.Ordinal);
        Assert.DoesNotContain("Opacity='0.85'", wizard, StringComparison.Ordinal);
        Assert.Contains("DpTourDotActiveStyle", wizard, StringComparison.Ordinal);
        Assert.Contains("DpTourDotInactiveStyle", wizard, StringComparison.Ordinal);
        Assert.Contains("DpStyles.Secondary", wizard, StringComparison.Ordinal);
    }
}
