using System.Text.RegularExpressions;
using System.Xml.Linq;
using DeskPal.Core;

namespace DeskPal.Core.Tests;

// Selectable text, the default accent migration and the capture harness's raw-key scan.
public sealed class ResourceKeyAndSelectableTextTests
{
    // Key lookup and the per-locale key scan are covered by ResourceKeyTests.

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
    public void HeadingsLabelsAndCountdowns_AreSelectable_ButNotTabStops()
    {
        var appearance = TestRepo.ReadApp("Appearance.cs");
        Assert.Contains("IsHeadingOrLabel(TextBlock", appearance, StringComparison.Ordinal);
        Assert.Contains("t.IsTabStop = false", appearance, StringComparison.Ordinal);
        Assert.Contains("t.IsTextSelectionEnabled = true", appearance, StringComparison.Ordinal);
    }

    [Fact]
    public void StatusLinesVersionAndCommit_AreSelectable_AndNothingTurnsSelectionOff()
    {
        Assert.Contains("versionText.IsTextSelectionEnabled = true", TestRepo.ReadApp("MainPages.cs"), StringComparison.Ordinal);
        foreach (var (file, name) in new[] { ("HomePage.xaml", "NextText"), ("QuickPanelWindow.xaml", "StatusText"), ("TrayMenuWindow.xaml", "NextText"), ("HomePage.xaml", "MoveCount"), ("HomePage.xaml", "WaterText"), ("HomePage.xaml", "NextTitle") })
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

    [Fact]
    public void ProPage_InfoBar_UsesSelectableContent_AndCopyDetailsOnErrors()
    {
        var pro = TestRepo.ReadApp("ProPage.cs");
        Assert.DoesNotContain("_messageBar.Message =", pro, StringComparison.Ordinal);
        Assert.Contains("NoticeBar.Show(", pro, StringComparison.Ordinal);
        Assert.Contains("ProMessageCopyDetailsButton", pro, StringComparison.Ordinal);
        // All 5 error paths go through ShowMessage with InfoBarSeverity.Error.
        var errorCalls = Regex.Matches(pro, @"ShowMessage\(\s*InfoBarSeverity\.Error").Count;
        Assert.Equal(5, errorCalls);
    }

    [Fact]
    public void SettingsPage_ErrorBannersAndToasts_AreSelectableAndCopyable()
    {
        var cs = TestRepo.ReadApp("SettingsPage.xaml.cs");
        var xaml = TestRepo.ReadApp("SettingsPage.xaml");
        Assert.DoesNotContain(".Message =", cs, StringComparison.Ordinal);
        Assert.Contains("NoticeBar.SetContent(", cs, StringComparison.Ordinal);
        Assert.Contains("NoticeBar.Show(", cs, StringComparison.Ordinal);
        Assert.Contains("SettingsSaveCopyDetailsButton", cs, StringComparison.Ordinal);
        Assert.Contains("SettingsBackupCopyDetailsButton", cs, StringComparison.Ordinal);
        Assert.Contains("SettingsRevertCopyDetailsButton", cs, StringComparison.Ordinal);
        Assert.Contains("SettingsRevertCopyDetailsButton", xaml, StringComparison.Ordinal);
        Assert.Contains("SettingsUndoToastCopyDetailsButton", cs, StringComparison.Ordinal);
        Assert.Contains("SettingsUndoToastCopyDetailsButton", xaml, StringComparison.Ordinal);
        Assert.Contains("NoticeBar.ConfigureCopyDetailsButton(", cs, StringComparison.Ordinal);
    }

    [Fact]
    public void HomePage_InfoBarsAndTiles_AreSelectableAndCopyable()
    {
        var cs = TestRepo.ReadApp("HomePage.xaml.cs");
        var xaml = TestRepo.ReadApp("HomePage.xaml");
        Assert.DoesNotContain("TrayFailedBar.Message =", cs, StringComparison.Ordinal);
        Assert.DoesNotContain("SaveBlockedBar.Message =", cs, StringComparison.Ordinal);
        Assert.DoesNotContain("RestoreBar.Message =", cs, StringComparison.Ordinal);
        Assert.Matches(@"NoticeBar\.SetContent\(\s*TipBar\b", cs);
        Assert.Matches(@"NoticeBar\.SetContent\(\s*TrayFailedBar\b", cs);
        Assert.Matches(@"NoticeBar\.SetContent\(\s*SaveBlockedBar\b", cs);
        Assert.Matches(@"NoticeBar\.SetContent\(\s*RestoreBar\b", cs);
        Assert.Contains("HomeTrayCopyDetailsButton", cs, StringComparison.Ordinal);
        Assert.Contains("HomeSaveCopyDetailsButton", cs, StringComparison.Ordinal);
    }

    [Fact]
    public void CommandPaletteFlyout_AndQuickPanelStats_AndNoticeBar_AreSelectableAndCopyable()
    {
        var palette = TestRepo.ReadApp("CommandPaletteFlyout.cs");
        var emptyLine = palette.IndexOf("Palette_Empty", StringComparison.Ordinal);
        Assert.True(emptyLine >= 0);
        Assert.Contains("IsTextSelectionEnabled = true", palette[emptyLine..palette.IndexOf(';', emptyLine)], StringComparison.Ordinal);

        var quick = TestRepo.ReadApp("QuickPanelWindow.xaml.cs");
        var buildStat = quick.IndexOf("BuildStat(StackPanel", StringComparison.Ordinal);
        var buildStatEnd = quick.IndexOf("BuildWater(", buildStat, StringComparison.Ordinal);
        Assert.Contains("IsTextSelectionEnabled = true", quick[buildStat..buildStatEnd], StringComparison.Ordinal);

        var noticeBar = TestRepo.ReadApp("NoticeBar.cs");
        Assert.Contains("IsTextSelectionEnabled = true", noticeBar, StringComparison.Ordinal);
        Assert.Contains("Common_CopyDetails", noticeBar, StringComparison.Ordinal);
        Assert.Contains("Common_CopyDetails_Tip", noticeBar, StringComparison.Ordinal);
        Assert.Contains("Clipboard.SetContent", noticeBar, StringComparison.Ordinal);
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

// Real-window tests run only in the isolated test session: each is a [RealScreenFact] backed by WindowTestSessionGuard, and nothing reads a flag file.
public sealed class RealScreenGateTests
{
    private static string FlyoutSource() =>
        File.ReadAllText(Path.Combine(TestRepo.Root(), "tests", "DeskPal.Flyout.Tests", "FlyoutAuditTests.cs"));

    [Fact]
    public void EveryFlyoutTest_IsGatedByWindowTestSessionGuard()
    {
        var text = FlyoutSource();
        Assert.DoesNotContain("[Fact]", text, StringComparison.Ordinal);
        Assert.DoesNotContain("[Theory]", text, StringComparison.Ordinal);
        var tests = Regex.Matches(text, @"\[RealScreenFact\]\s*public void ").Count;
        Assert.True(tests >= 7, $"Found {tests} gated tests.");
        // Every method that opens a window (they all start with RunSerialized) carries the gate.
        Assert.Equal(tests, Regex.Matches(text, @"public void \w+\(\)\s*\{\s*RunSerialized\(").Count);
        Assert.Contains("class RealScreenFactAttribute : FactAttribute", text, StringComparison.Ordinal);
        Assert.Contains("WindowTestSessionGuard.EvaluateCurrentProcess(", text, StringComparison.Ordinal);
        Assert.DoesNotContain("DESKPAL_REAL_SCREEN_TESTS", text, StringComparison.Ordinal);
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
        Assert.Contains("WindowTestSessionGuard", rules, StringComparison.Ordinal);
        Assert.Contains("SpTest", rules, StringComparison.Ordinal);
        Assert.DoesNotContain("DESKPAL_REAL_SCREEN_TESTS", rules, StringComparison.Ordinal);
        Assert.DoesNotContain("owner-away", rules, StringComparison.OrdinalIgnoreCase);
    }
}
