using System.Text.RegularExpressions;
using System.Xml.Linq;
using DeskPal.Core;

namespace DeskPal.Core.Tests;

// Raw resource keys on screen ("Home_EyeNow.Content" as a button label) and selectable text.
public sealed class ResourceKeyAndSelectableTextTests
{
    [Theory]
    [InlineData("Home_EyeNow.Content", "Home_EyeNow/Content")]
    [InlineData("Home_WaterAdd.Text", "Home_WaterAdd/Text")]
    [InlineData("Palette_Stretch", "Palette_Stretch")]
    public void PropertyKeys_AreAskedForAsPaths(string key, string asked)
    {
        Assert.Equal(asked, ResourceKeys.ToPriName(key));
        Assert.Equal(key.Contains('.'), ResourceKeys.IsPropertyKey(key));
    }

    // The bug: code asked the loader for "Home_EyeNow.Content" as written in the .resw. The loader keeps a dotted name
    // as a path and does not convert the dot, so it found nothing and the key was drawn as the button's text. It fails on
    // the old Loc.cs (which passed the key through unchanged) and passes once Loc converts it.
    [Fact]
    public void Loc_AsksForPropertyKeysAsPaths()
    {
        var loc = TestRepo.ReadApp("Loc.cs");
        Assert.Contains("ResourceKeys.ToPriName(key)", loc, StringComparison.Ordinal);
    }

    private static IEnumerable<string> Locales() =>
        Directory.EnumerateDirectories(TestRepo.App("Strings")).Select(d => Path.Combine(d, "Resources.resw"));

    private static HashSet<string> Names(string resw) =>
        XDocument.Load(resw).Root!.Elements("data").Select(e => (string)e.Attribute("name")!).ToHashSet(StringComparer.Ordinal);

    // Every key the code asks for by a literal, and every x:Uid in XAML, exists in every shipped locale.
    [Fact]
    public void EveryLiteralKeyAndXUid_ExistsInEveryShippedLocale()
    {
        var keys = new SortedSet<string>(StringComparer.Ordinal);
        var uids = new SortedSet<string>(StringComparer.Ordinal);
        var code = new Regex(@"Loc\.(?:Get|Format)\(\s*""([A-Za-z][A-Za-z0-9_.]*)""", RegexOptions.Compiled);
        var uid = new Regex(@"x:Uid=""([A-Za-z][A-Za-z0-9_.]*)""", RegexOptions.Compiled);
        foreach (var file in TestRepo.AppSourceFiles())
        {
            var text = File.ReadAllText(file);
            // A literal that ends in "_" is the front half of a key built at run time ("Custom_Colour_" + id).
            foreach (Match m in code.Matches(text)) if (!m.Groups[1].Value.EndsWith('_')) keys.Add(m.Groups[1].Value);
            foreach (Match m in uid.Matches(text)) uids.Add(m.Groups[1].Value);
        }
        Assert.True(keys.Count > 100 && uids.Count > 20, $"The scan found {keys.Count} keys and {uids.Count} x:Uid values.");
        var locales = Locales().ToList();
        Assert.True(locales.Count >= 20);
        var problems = new List<string>();
        foreach (var resw in locales)
        {
            var names = Names(resw);
            var locale = Path.GetFileName(Path.GetDirectoryName(resw))!;
            foreach (var k in keys.Where(k => !names.Contains(k))) problems.Add($"{locale}: key {k}");
            foreach (var u in uids.Where(u => !names.Contains(u) && !names.Any(n => n.StartsWith(u + ".", StringComparison.Ordinal)))) problems.Add($"{locale}: x:Uid {u}");
        }
        Assert.True(problems.Count == 0, string.Join("; ", problems.Take(12)) + $" ({problems.Count} problems)");
    }

    // ---- selectable text ----

    [Fact]
    public void TextInWindows_IsSelectable_ExceptWhatYouClick()
    {
        var appearance = TestRepo.ReadApp("Appearance.cs");
        // The tree pass turns selection on for every TextBlock in a registered window...
        Assert.Contains("t.IsTextSelectionEnabled = true", appearance, StringComparison.Ordinal);
        // ...except text that belongs to a clickable thing. This is the whole list of exceptions.
        var match = Regex.Match(appearance, @"SelectionExceptions\s*=\s*\[(?<list>[^\]]*)\]");
        Assert.True(match.Success, "SelectionExceptions is missing");
        var listed = Regex.Matches(match.Groups["list"].Value, "\"([^\"]*)\"").Select(m => m.Groups[1].Value).ToList();
        Assert.Equal(
            ["ButtonBase (Button, HyperlinkButton, ToggleButton)", "SelectorItem (list, combo and tab items)", "NavigationViewItem", "MenuFlyoutItemBase"],
            listed);
        foreach (var type in new[] { "ButtonBase", "SelectorItem", "NavigationViewItem", "MenuFlyoutItemBase" })
            Assert.Contains(type, appearance[appearance.IndexOf("IsPointerTarget(DependencyObject d)", StringComparison.Ordinal)..], StringComparison.Ordinal);
    }

    [Fact]
    public void StatusLinesVersionAndCommit_AreSelectable_AndNothingTurnsSelectionOff()
    {
        Assert.Contains("_status.IsTextSelectionEnabled = true", TestRepo.ReadApp("MainPages.cs"), StringComparison.Ordinal);
        Assert.Contains("versionText.IsTextSelectionEnabled = true", TestRepo.ReadApp("MainPages.cs"), StringComparison.Ordinal);
        foreach (var (file, name) in new[] { ("HomePage.xaml", "NextText"), ("QuickPanelWindow.xaml", "StatusText"), ("TrayMenuWindow.xaml", "NextText"), ("HomePage.xaml", "CountsText") })
            Assert.Matches($@"<TextBlock x:Name=""{name}"" IsTextSelectionEnabled=""True""", TestRepo.ReadApp(file));
        foreach (var path in TestRepo.AppSourceFiles())
        {
            var text = File.ReadAllText(path);
            Assert.DoesNotContain("IsTextSelectionEnabled=\"False\"", text, StringComparison.Ordinal);
            Assert.DoesNotContain("IsTextSelectionEnabled = false", text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Settings_FromBeforeTheNewDefaultAccent_MoveToMidnightInkOnce()
    {
        var old = new DeskPalSettings { SettingsVersion = 3 };
        old.Appearance.Accent = AccentChoice.Windows;
        Assert.True(old.Migrate());
        Assert.Equal(AccentChoice.MidnightInk, old.Appearance.Accent);

        var chosen = new DeskPalSettings { SettingsVersion = DeskPalSettings.CurrentVersion };
        chosen.Appearance.Accent = AccentChoice.Windows;
        chosen.Migrate();
        Assert.Equal(AccentChoice.Windows, chosen.Appearance.Accent);

        var violet = new DeskPalSettings { SettingsVersion = 3 };
        violet.Appearance.Accent = AccentChoice.Violet;
        violet.Migrate();
        Assert.Equal(AccentChoice.Violet, violet.Appearance.Accent);
        Assert.True(new DeskPalSettings().Appearance.IsDefault);
    }
}

// The capture harness reads the window's UI Automation tree and fails the run on any name that is a raw resource key.
public sealed class CaptureHarnessRawKeyScanTests
{
    [Fact]
    public void CaptureScript_FailsARunWithRawResourceKeysOnScreen()
    {
        var script = File.ReadAllText(Path.Combine(TestRepo.Root(), "tools", "Capture-Offscreen.ps1"));
        Assert.Contains("Get-RawKeys", script, StringComparison.Ordinal);
        Assert.Contains("raw resource keys on screen", script, StringComparison.Ordinal);
        // The pattern flags the two keys seen on Today and ignores ordinary text.
        var rx = new Regex(@"^[A-Z][A-Za-z0-9]*(_[A-Za-z0-9]+)+(\.[A-Za-z][A-Za-z.]*)?$");
        Assert.Matches(rx, "Home_EyeNow.Content");
        Assert.Matches(rx, "Home_WaterAdd.Text");
        Assert.Matches(rx, "Tray_Open");
        Assert.DoesNotMatch(rx, "Eye break now");
        Assert.DoesNotMatch(rx, "Desk Pal");
        Assert.DoesNotMatch(rx, "TrendsEmptyEyeButton");
    }
}
