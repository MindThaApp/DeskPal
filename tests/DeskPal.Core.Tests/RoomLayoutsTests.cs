using System.Xml.Linq;
using DeskPal.Core;

namespace DeskPal.Core.Tests;

// The Bloop and Garden rooms: width classes, the stage/controls split, and the rendered fit of the labels the tiles carry
// (20 locales x 100 % and 150 % text x 860 and 1280 px).
public class RoomLayoutsTests
{
    private static Dictionary<string, string> Strings(string locale) =>
        XDocument.Load(Path.Combine(TestRepo.App("Strings"), locale, "Resources.resw")).Root!.Elements("data")
            .ToDictionary(d => (string)d.Attribute("name")!, d => (string)d.Element("value")!, StringComparer.Ordinal);

    public static IEnumerable<object[]> Cases() => ShellFitAndHighContrastTests.Cases();

    [Theory]
    [InlineData(0, RoomWidth.Wide)]
    [InlineData(500, RoomWidth.Narrow)]
    [InlineData(899, RoomWidth.Narrow)]
    [InlineData(900, RoomWidth.Wide)]
    [InlineData(1280, RoomWidth.Wide)]
    public void TheCut_IsTheShellsNarrowWidth(double width, RoomWidth expected)
    {
        Assert.Equal(expected, RoomLayouts.Classify(width));
        Assert.Equal(900, RoomSwitcherState.NarrowBelow);
    }

    [Fact]
    public void Bloop_WideHasTwoColumns_NarrowStacks()
    {
        var wide = BloopRoomLayout.Evaluate(1280);
        Assert.True(wide.TwoColumns);
        Assert.Equal(BloopRoomLayout.ControlsColumn, wide.ControlsWidth);
        Assert.Equal(220, wide.PreviewSize);
        var narrow = BloopRoomLayout.Evaluate(860);
        Assert.False(narrow.TwoColumns);
        Assert.Equal(0, narrow.ControlsWidth);
        Assert.True(narrow.PreviewSize <= wide.PreviewSize);
        Assert.True(BloopRoomLayout.Evaluate(500).PreviewSize < narrow.PreviewSize);
    }

    [Theory]
    [InlineData(1.0, 112)]
    [InlineData(0.8, 112)]
    [InlineData(1.5, 168)]
    [InlineData(1.2, 135)]
    public void ATileIsAsWideAsTheTextScaleNeeds(double scale, double expected) => Assert.Equal(expected, BloopRoomLayout.TileWidth(scale));

    [Theory]
    [InlineData(1280, 4, 1)]
    [InlineData(860, 4, 1)]
    [InlineData(620, 4, 1)]
    [InlineData(619, 2, 2)]
    [InlineData(400, 2, 2)]
    public void TheShelf_IsFourAcross_AndTwoByTwoOnlyInTheNarrowestWindow(double width, int columns, int rows)
    {
        var l = GardenShelfLayout.Evaluate(width);
        Assert.Equal((columns, rows), (l.Columns, l.Rows));
        Assert.Equal(4, l.Columns * l.Rows);
    }

    [Theory]
    [InlineData(-3, 1)]
    [InlineData(0, 1)]
    [InlineData(1, 1)]
    [InlineData(3, 3)]
    [InlineData(4, 4)]
    [InlineData(9, 4)]
    public void TheStoredStage_IsShownAsStored_NeverMadeUp(int stored, int shown) => Assert.Equal(shown, GardenShelfLayout.CurrentStage(stored));

    [Fact]
    public void TheShelfHasFourStages_EachWithALabelInEveryLocale()
    {
        Assert.Equal([1, 2, 3, 4], GardenShelfLayout.Stages.Select(s => s.Stage));
        foreach (var locale in Directory.EnumerateDirectories(TestRepo.App("Strings")).Select(Path.GetFileName).OfType<string>())
        {
            var s = Strings(locale);
            foreach (var stage in GardenShelfLayout.Stages) Assert.True(s.ContainsKey(stage.LabelKey), $"{locale}: {stage.LabelKey}");
            Assert.True(s.ContainsKey("Garden_CurrentStage"), locale);
        }
    }

    // The longest single word of a look tile or a Customise label has to fit its tile at the user's text size.
    private static IEnumerable<string> TileLabels(Dictionary<string, string> s)
    {
        foreach (var key in s.Keys.Where(k => k.StartsWith("Custom_Colour_", StringComparison.Ordinal) || k.StartsWith("Custom_Hat_", StringComparison.Ordinal) || k.StartsWith("Custom_Pot_", StringComparison.Ordinal)
            || k is "Bloop_Style_Flat" or "Bloop_Style_Soft3d" or "Bloop_Style_3d"))
            yield return s[key];
    }

    // The pieces a label can wrap into: words, split after a hyphen; Chinese, Japanese, Korean and Thai text wraps between characters.
    private static IEnumerable<string> Units(string label)
    {
        foreach (var word in label.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var piece = "";
            foreach (var c in word)
            {
                var breakable = c is >= '\u0E00' and <= '\u0E7F' or >= '\u1100' and <= '\u11FF' or >= '\u2E80' and <= '\u9FFF' or >= '\uAC00' and <= '\uD7AF' or >= '\uF900' and <= '\uFAFF' or >= '\uFF00' and <= '\uFF60';
                if (breakable) { if (piece.Length > 0) yield return piece; piece = ""; yield return c.ToString(); continue; }
                piece += c;
                if (c == '-') { yield return piece; piece = ""; }
            }
            if (piece.Length > 0) yield return piece;
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void EveryTileLabel_FitsItsTile(string locale, double scale, double width)
    {
        var s = Strings(locale);
        var tile = BloopRoomLayout.TileWidth(scale);
        // Tiles sit in a grid inside the controls column (wide) or the page (narrow); at least two fit across either way.
        var room = BloopRoomLayout.Evaluate(width);
        var inner = (room.TwoColumns ? room.ControlsWidth : width - 2 * room.Padding) - 32;
        Assert.True(inner >= 2 * tile, $"{locale} {scale} {width}: {inner} for two tiles of {tile}");
        var labels = TileLabels(s).ToList();
        Assert.NotEmpty(labels);
        foreach (var label in labels)
        {
            var longest = Units(label).Select(w => ShellFitAndHighContrastTests.TextWidth(w, 12, scale)).DefaultIfEmpty(0).Max();
            Assert.True(longest <= tile - 16, $"{locale} {scale}: \"{label}\" needs {longest:F0} in a {tile} tile");
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void TheRevertBar_AndItsButton_FitOneLineOfRoom(string locale, double scale, double width)
    {
        var s = Strings(locale);
        var button = 12 + 14 * scale + 8 + ShellFitAndHighContrastTests.TextWidth(s["Settings_Revert_Button"], 14, scale) + 12;
        // The bar is a card: the status line takes the rest and wraps, the button never shrinks.
        var line = width - 2 * 16 - 14 - 10 - 12 - button;
        Assert.True(line >= 240, $"{locale} {scale} {width}: only {line:F0} left for the line beside a {button:F0} button");
        foreach (var key in new[] { "Settings_Revert_Line_Clean", "Settings_Revert_Line_Changed", "Settings_Revert_Line_Resumed", "Settings_Revert_Line_Newer", "Settings_Revert_Line_SaveBlocked", "Settings_Revert_OnlyCrashOff", "Settings_Revert_ExceptCrashOff", "Settings_Revert_Failed" })
            Assert.False(string.IsNullOrWhiteSpace(s[key]), locale + ": " + key);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void TheLanguageSheet_FitsEveryNativeName_AndItsButtons(string locale, double scale, double width)
    {
        const double sheet = 380;
        // A row: flag 32 + gaps, then the native name (it wraps; one word must fit).
        foreach (var language in SupportedLanguages.All)
        {
            var longestWord = language.NativeName.Split(' ', StringSplitOptions.RemoveEmptyEntries).Max(w => ShellFitAndHighContrastTests.TextWidth(w, 14, scale));
            Assert.True(longestWord <= sheet - 100, $"{language.Tag}: {longestWord:F0} in a {sheet} sheet at {scale}");
        }
        var s = Strings(locale);
        var apply = 24 + ShellFitAndHighContrastTests.TextWidth(s["Language_ApplyButton"], 14, scale);
        var open = 12 + 14 * scale + 8 + ShellFitAndHighContrastTests.TextWidth(s["Language_Sheet_Open"], 14, scale) + 12;
        Assert.True(apply <= sheet, locale);
        // The card keeps the button beside the language on a window of this width, or the button wraps its label onto more lines.
        Assert.True(open <= width / 2, $"{locale} {scale} {width}: the change button needs {open:F0}");
    }

    // ---- the pages are built from the models (source text; fails on the batch 4 tree) ----

    [Fact]
    public void TheBloopRoom_ReusesCustomisePanel_AndAppliesChangesLive()
    {
        var pages = TestRepo.ReadApp("MainPages.cs");
        var bloop = pages[pages.IndexOf("class BloopPage", StringComparison.Ordinal)..pages.IndexOf("class GardenPage", StringComparison.Ordinal)];
        Assert.Contains("new CustomisePanel(", bloop, StringComparison.Ordinal);
        Assert.Contains("BloopRoomLayout.Evaluate(", bloop, StringComparison.Ordinal);
        Assert.Contains("StagePreview", bloop, StringComparison.Ordinal);
        foreach (var subscription in new[] { "Hub.Changed", "Looks.Changed", "Appearance.Applied" })
            Assert.Contains(subscription, bloop, StringComparison.Ordinal);
        Assert.DoesNotContain("AdaptiveTrigger", bloop, StringComparison.Ordinal);
        // Description text lives in tooltips, not under the look tiles.
        Assert.Contains("ToolTipService.SetToolTip", bloop, StringComparison.Ordinal);
        var panel = TestRepo.ReadApp("CustomisePanel.cs");
        Assert.Contains("BloopRoomLayout.TileWidth(", panel, StringComparison.Ordinal);
        Assert.Contains("Custom_Tile_PreviewOnly", panel, StringComparison.Ordinal);
        Assert.DoesNotContain("ScrollMode.Enabled", panel, StringComparison.Ordinal);
    }

    [Fact]
    public void TheGardenRoom_IsAShelf_NotAGrowthFeature()
    {
        var pages = TestRepo.ReadApp("MainPages.cs");
        var garden = pages[pages.IndexOf("class GardenPage", StringComparison.Ordinal)..pages.IndexOf("class AboutPage", StringComparison.Ordinal)];
        foreach (var style in new[] { "DpShelfSkyStyle", "DpShelfSoilStyle", "DpShelfSillStyle", "DpShelfTextStyle" })
            Assert.Contains(style, garden, StringComparison.Ordinal);
        Assert.Contains("GardenShelfLayout.Evaluate(", garden, StringComparison.Ordinal);
        Assert.Contains("GardenShelfLayout.CurrentStage(", garden, StringComparison.Ordinal);
        Assert.Contains("Garden_CurrentStage", garden, StringComparison.Ordinal);
        Assert.DoesNotContain("SproutStage =", garden, StringComparison.Ordinal);
        Assert.DoesNotContain("SproutStage++", garden, StringComparison.Ordinal);
    }

    [Fact]
    public void TheNewBrushes_AreReadThroughStyles_NeverCapturedInCode()
    {
        var app = TestRepo.ReadApp("App.xaml");
        foreach (var key in new[] { "DpShelfSkyBrush", "DpShelfSoilBrush", "DpShelfSillBrush", "DpShelfTextBrush", "DpToastBrush", "DpToastTextBrush", "DpToastActionBrush" })
            Assert.Contains("{ThemeResource " + key + "}", app, StringComparison.Ordinal);
        foreach (var file in new[] { "MainPages.cs", "SettingsPage.xaml.cs" })
            Assert.DoesNotContain("Resources[\"DpShelf", TestRepo.ReadApp(file).Replace("(Style)Application.Current.Resources[\"DpShelf", ""), StringComparison.Ordinal);
    }
}
