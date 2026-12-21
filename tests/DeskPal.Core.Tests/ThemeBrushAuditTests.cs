using System.Text.RegularExpressions;
using DeskPal.Core;

namespace DeskPal.Core.Tests;

// Code-built brushes fetched straight from Application.Current.Resources resolve once against the Windows theme and go
// stale on live theme, accent, or High Contrast switches. Code must use App.xaml ThemeResource styles or ThemeBrush.
public sealed class ThemeBrushAuditTests
{
    private static string StyleBody(string xaml, string styleKey)
    {
        var marker = $"x:Key=\"{styleKey}\"";
        var start = xaml.IndexOf(marker, StringComparison.Ordinal);
        Assert.True(start >= 0, $"Style {styleKey} is missing from App.xaml.");
        var end = xaml.IndexOf("</Style>", start, StringComparison.Ordinal);
        Assert.True(end > start, $"Style {styleKey} in App.xaml has no closing </Style>.");
        return xaml[start..end];
    }

    [Fact]
    public void Appearance_ApplySolidBackground_UsesThemeStylesAndThemeDictionaryLookup()
    {
        var text = TestRepo.ReadApp("Appearance.cs");
        var start = text.IndexOf("private static void ApplySolidBackground(", StringComparison.Ordinal);
        Assert.True(start >= 0);
        var body = text[start..text.IndexOf("RestoreBackground(", start, StringComparison.Ordinal)];

        Assert.DoesNotContain("(Brush)Application.Current.Resources[", body, StringComparison.Ordinal);
        Assert.DoesNotContain("Hex(\"202020\")", body, StringComparison.Ordinal);
        Assert.Contains("Page => \"SolidPageBackgroundStyle\"", body, StringComparison.Ordinal);
        Assert.Contains("ThemeBrush.Resolve(", body, StringComparison.Ordinal);

        var xaml = TestRepo.ReadApp("App.xaml");
        foreach (var key in new[] { "SolidGridBackgroundStyle", "SolidStackPanelBackgroundStyle", "SolidPageBackgroundStyle" })
            Assert.Contains("{ThemeResource SolidBackgroundFillColorBaseBrush}", StyleBody(xaml, key), StringComparison.Ordinal);
    }

    [Fact]
    public void TourWindow_UsesThemeResourceStylesInsteadOfBrushSnapshots()
    {
        var text = TestRepo.ReadApp("TourWindow.cs");
        Assert.DoesNotContain("(Brush)Application.Current.Resources[", text, StringComparison.Ordinal);
        foreach (var style in new[] { "DpTourBadgeIconStyle", "DpTourBadgeStyle", "DpTourDotActiveStyle", "DpTourDotInactiveStyle" })
            Assert.Contains($"\"{style}\"", text, StringComparison.Ordinal);

        var xaml = TestRepo.ReadApp("App.xaml");
        Assert.Contains("{ThemeResource TextOnAccentFillColorPrimaryBrush}", StyleBody(xaml, "DpTourBadgeIconStyle"), StringComparison.Ordinal);
        Assert.Contains("{ThemeResource AccentFillColorDefaultBrush}", StyleBody(xaml, "DpTourBadgeStyle"), StringComparison.Ordinal);
        Assert.Contains("{ThemeResource AccentFillColorDefaultBrush}", StyleBody(xaml, "DpTourDotActiveStyle"), StringComparison.Ordinal);
        Assert.Contains("{ThemeResource ControlStrongStrokeColorDefaultBrush}", StyleBody(xaml, "DpTourDotInactiveStyle"), StringComparison.Ordinal);
    }

    [Fact]
    public void WeeklyTrendsView_ChartBars_UseThemeResourceStyles()
    {
        var text = TestRepo.ReadApp("WeeklyTrendsView.cs");
        Assert.DoesNotContain("(Brush)Application.Current.Resources[", text, StringComparison.Ordinal);
        foreach (var style in new[] { "DpTrendsBarFullStyle", "DpTrendsBarPartialStyle", "DpTrendsBarTrackStyle" })
            Assert.Contains($"\"{style}\"", text, StringComparison.Ordinal);

        var xaml = TestRepo.ReadApp("App.xaml");
        Assert.Contains("{ThemeResource AccentFillColorDefaultBrush}", StyleBody(xaml, "DpTrendsBarFullStyle"), StringComparison.Ordinal);
        Assert.Contains("{ThemeResource AccentFillColorSecondaryBrush}", StyleBody(xaml, "DpTrendsBarPartialStyle"), StringComparison.Ordinal);
        Assert.Contains("{ThemeResource ControlStrongFillColorDefaultBrush}", StyleBody(xaml, "DpTrendsBarTrackStyle"), StringComparison.Ordinal);
    }

    [Fact]
    public void SettingsPage_LanguageSheetScrim_UsesThemeResourceStyle()
    {
        var text = TestRepo.ReadApp("SettingsPage.xaml.cs");
        Assert.DoesNotContain("Brush)Application.Current.Resources[", text, StringComparison.Ordinal);
        Assert.Contains("\"DpScrimStyle\"", text, StringComparison.Ordinal);

        var xaml = TestRepo.ReadApp("App.xaml");
        Assert.Contains("{ThemeResource SmokeFillColorDefaultBrush}", StyleBody(xaml, "DpScrimStyle"), StringComparison.Ordinal);
    }

    [Fact]
    public void ProMark_AndProBadge_AndTitleBarChip_UseThemeDictionaryBrushes()
    {
        var pro = TestRepo.ReadApp("Pro.cs");
        var titleBar = TestRepo.ReadApp(Path.Combine("Shell", "ShellTitleBar.cs"));
        Assert.DoesNotContain("(Brush)Application.Current.Resources[", pro, StringComparison.Ordinal);
        Assert.DoesNotContain("Application.Current.Resources.TryGetValue", pro, StringComparison.Ordinal);
        Assert.Contains("\"DpProBadgeStyle\"", pro, StringComparison.Ordinal);
        Assert.Contains("\"DpProTextStyle\"", pro, StringComparison.Ordinal);
        Assert.Contains("\"DpProIconStyle\"", titleBar, StringComparison.Ordinal);
        Assert.Contains("\"DpProBadgeStyle\"", titleBar, StringComparison.Ordinal);
        Assert.DoesNotContain("ProMark.Background", pro, StringComparison.Ordinal);
        Assert.DoesNotContain("ProMark.Foreground", pro, StringComparison.Ordinal);
        Assert.DoesNotContain("ProMark.Background", titleBar, StringComparison.Ordinal);
        Assert.DoesNotContain("ProMark.Foreground", titleBar, StringComparison.Ordinal);

        var appearance = TestRepo.ReadApp("Appearance.cs");
        Assert.Contains("\"DpProBackgroundBrush\"", appearance, StringComparison.Ordinal);
        Assert.Contains("\"DpProForegroundBrush\"", appearance, StringComparison.Ordinal);
        Assert.Contains("SystemColorHighlightColor", appearance, StringComparison.Ordinal);
        Assert.Contains("SystemColorHighlightTextColor", appearance, StringComparison.Ordinal);

        var xaml = TestRepo.ReadApp("App.xaml");
        Assert.Contains("{ThemeResource DpProBackgroundBrush}", StyleBody(xaml, "DpProBadgeStyle"), StringComparison.Ordinal);
        Assert.Contains("{ThemeResource DpProForegroundBrush}", StyleBody(xaml, "DpProTextStyle"), StringComparison.Ordinal);
        Assert.Contains("{ThemeResource DpProForegroundBrush}", StyleBody(xaml, "DpProIconStyle"), StringComparison.Ordinal);
    }

    [Fact]
    public void AppCode_NeverReadsBrushStraightFromApplicationResources()
    {
        var appDir = TestRepo.App();
        var castPattern = new Regex(@"\((?:Microsoft\.UI\.Xaml\.Media\.)?Brush\)\s*Application\.Current\.Resources\s*\[", RegexOptions.CultureInvariant);
        var tryGetBrushPattern = new Regex(@"Application\.Current\.Resources\.TryGetValue\([^)]*(?:Brush|Color)[^)]*\)", RegexOptions.CultureInvariant);
        var offenders = new List<string>();
        foreach (var file in TestRepo.AppSourceFiles().Where(f => f.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)))
        {
            var name = Path.GetFileName(file);
            if (name is "ThemeBrush.cs") continue;
            var text = File.ReadAllText(file);
            if (castPattern.IsMatch(text) || tryGetBrushPattern.IsMatch(text))
                offenders.Add(Path.GetRelativePath(appDir, file));
        }
        Assert.Empty(offenders);
    }

    [Theory]
    [InlineData(false, false, false, "Light")]
    [InlineData(false, false, true, "Light")]   // app-Light on Windows-Dark
    [InlineData(false, true, true, "Dark")]
    [InlineData(false, true, false, "Dark")]    // app-Dark on Windows-Light
    [InlineData(false, null, false, "Light")]
    [InlineData(false, null, true, "Dark")]
    [InlineData(true, false, false, "HighContrast")]
    [InlineData(true, true, false, "HighContrast")]
    [InlineData(true, true, true, "HighContrast")]
    [InlineData(true, null, false, "HighContrast")]
    public void ThemeDictionaryKey_ResolvesLightDarkHighContrastAndAppDarkWindowsLight(
        bool highContrast, bool? requestedDark, bool actualDark, string expected)
    {
        Assert.Equal(expected, DpPalette.ThemeDictionaryKey(highContrast, requestedDark, actualDark));
    }

    [Fact]
    public void ThemeBrush_UsesDpPaletteThemeDictionaryKey_AndSearchesMergedDictionaries()
    {
        var text = TestRepo.ReadApp("ThemeBrush.cs");
        Assert.Contains("DpPalette.ThemeDictionaryKey", text, StringComparison.Ordinal);
        Assert.Contains("MergedDictionaries", text, StringComparison.Ordinal);
        Assert.Contains("ThemeDictionaries", text, StringComparison.Ordinal);
    }
}
