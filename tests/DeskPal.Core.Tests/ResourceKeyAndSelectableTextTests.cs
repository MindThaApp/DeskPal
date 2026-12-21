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

    // What ResourceLoader really does: a name written with a dot in the .resw is stored as a path, and asking for the dotted
    // text returns an empty string. Loc.Get goes through ResourceKeys.Resolve with the loader's call as the lookup.
    private static Func<string, string?> Loader(params (string Path, string Text)[] stored)
    {
        var map = stored.ToDictionary(s => s.Path, s => s.Text, StringComparer.Ordinal);
        return name => map.TryGetValue(name, out var text) ? text : "";
    }

    [Fact]
    public void Loc_ResolvesDottedKeys_FromAStoreThatKeepsPaths()
    {
        var lookup = Loader(("Home_EyeNow/Content", "Eye break now"), ("Home_WaterAdd/Text", "Add a glass"), ("Palette_Stretch", "Stretch now"));
        Assert.Equal("Eye break now", ResourceKeys.Resolve("Home_EyeNow.Content", lookup));
        Assert.Equal("Add a glass", ResourceKeys.Resolve("Home_WaterAdd.Text", lookup));
        Assert.Equal("Stretch now", ResourceKeys.Resolve("Palette_Stretch", lookup));
        // A missing key is still shown as itself (and the capture scan then flags it).
        Assert.Equal("Nope_Missing.Content", ResourceKeys.Resolve("Nope_Missing.Content", lookup));
    }

    // The batch 1 behaviour passed the key to the loader unchanged. Against the same store it returns the raw key,
    // which is what was drawn on the Today page.
    [Fact]
    public void TheOldPassThrough_ReturnsTheRawKey_ForTheSameStore()
    {
        var lookup = Loader(("Home_EyeNow/Content", "Eye break now"));
        static string Old(string key, Func<string, string?> find) { var v = find(key); return string.IsNullOrEmpty(v) ? key : v; }
        Assert.Equal("Home_EyeNow.Content", Old("Home_EyeNow.Content", lookup));
        Assert.NotEqual(Old("Home_EyeNow.Content", lookup), ResourceKeys.Resolve("Home_EyeNow.Content", lookup));
    }

    [Fact]
    public void Loc_Get_GoesThroughResolve()
    {
        var loc = TestRepo.ReadApp("Loc.cs");
        Assert.Contains("ResourceKeys.Resolve(key, _loader.GetString)", loc, StringComparison.Ordinal);
        Assert.DoesNotContain("_loader.GetString(key)", loc, StringComparison.Ordinal);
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

// Real-window tests run only on the owner's word: each is a [RealScreenFact], and nothing reads a flag file.
public sealed class RealScreenGateTests
{
    private static string FlyoutSource() =>
        File.ReadAllText(Path.Combine(TestRepo.Root(), "tests", "DeskPal.Flyout.Tests", "FlyoutAuditTests.cs"));

    [Fact]
    public void EveryFlyoutTest_IsGatedByTheEnvironmentVariable()
    {
        var text = FlyoutSource();
        Assert.DoesNotContain("[Fact]", text, StringComparison.Ordinal);
        Assert.DoesNotContain("[Theory]", text, StringComparison.Ordinal);
        var tests = Regex.Matches(text, @"\[RealScreenFact\]\s*public void ").Count;
        Assert.True(tests >= 7, $"Found {tests} gated tests.");
        // Every method that opens a window (they all start with RunSerialized) carries the gate.
        Assert.Equal(tests, Regex.Matches(text, @"public void \w+\(\)\s*\{\s*RunSerialized\(").Count);
        Assert.Contains("class RealScreenFactAttribute : FactAttribute", text, StringComparison.Ordinal);
        Assert.Contains("DESKPAL_REAL_SCREEN_TESTS", text, StringComparison.Ordinal);
        Assert.Matches(@"Skip = ""[^""]*""", text);
    }

    [Fact]
    public void NoTestOrToolReadsAFlagFile_ToTurnRealWindowsOn()
    {
        var root = TestRepo.Root();
        var files = Directory.EnumerateFiles(Path.Combine(root, "tests"), "*.cs", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(Path.Combine(root, "tools"), "*.*", SearchOption.AllDirectories))
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar)
                && !f.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar)
                && !f.EndsWith("ResourceKeyAndSelectableTextTests.cs", StringComparison.Ordinal));
        foreach (var file in files)
        {
            var text = File.ReadAllText(file);
            Assert.DoesNotContain("owner-away", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(".flag\"", text, StringComparison.OrdinalIgnoreCase);
        }
        var rules = File.ReadAllText(Path.Combine(root, "docs", "FLYOUT-RULES.md"));
        Assert.Contains("DESKPAL_REAL_SCREEN_TESTS=1", rules, StringComparison.Ordinal);
        Assert.Contains("owner's word in that turn", rules, StringComparison.Ordinal);
        Assert.DoesNotContain("owner-away", rules, StringComparison.OrdinalIgnoreCase);
    }
}
