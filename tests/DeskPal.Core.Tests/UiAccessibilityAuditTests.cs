using System.Text.RegularExpressions;
using System.Xml.Linq;
using DeskPal.Core;

namespace DeskPal.Core.Tests;

public sealed class UiAccessibilityAuditTests
{
    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "DeskPal.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("DeskPal.sln not found above " + AppContext.BaseDirectory);
    }

    private static string ReadUi(string fileName) =>
        File.ReadAllText(Path.Combine(RepoRoot(), "src", "DeskPal", fileName));

    private static IReadOnlyDictionary<string, string> LoadLocale(string tag)
    {
        var path = Path.Combine(RepoRoot(), "src", "DeskPal", "Strings", tag, "Resources.resw");
        var doc = XDocument.Load(path);
        return doc.Root!.Elements("data")
            .ToDictionary(e => (string)e.Attribute("name")!, e => (string?)e.Element("value") ?? string.Empty, StringComparer.Ordinal);
    }

    [Fact]
    public void SettingsWindow_Escape_ClosesLanguageSheetBeforeHidingWindow()
    {
        var settingsWindow = ReadUi("SettingsWindow.cs");
        var settingsPage = ReadUi("SettingsPage.xaml.cs");

        Assert.Contains("internal bool CloseLanguageSheetIfOpen()", settingsPage, StringComparison.Ordinal);
        Assert.DoesNotContain("Keys.Wire(page, () => AppWindow.Hide(), null);", settingsWindow, StringComparison.Ordinal);
        Assert.Contains("CloseLanguageSheetIfOpen()", settingsWindow, StringComparison.Ordinal);
        Assert.Matches(@"Keys\.Wire\(\s*page\s*,[^;]*CloseLanguageSheetIfOpen\(\)[^;]*AppWindow\.Hide\(\)", settingsWindow);
    }

    [Fact]
    public void WelcomeWizardWindow_TimeFieldsAndButtons_HaveDistinctAccessibleNamesAndTooltips()
    {
        var wizard = ReadUi("WelcomeWizardWindow.cs");

        // Hour and minute combos must not share the same bare name.
        Assert.DoesNotContain("AutomationProperties.SetName(_hour, name);", wizard, StringComparison.Ordinal);
        Assert.DoesNotContain("AutomationProperties.SetName(_minute, name);", wizard, StringComparison.Ordinal);
        Assert.Contains("Wizard_Time_Hour", wizard, StringComparison.Ordinal);
        Assert.Contains("Wizard_Time_Minute", wizard, StringComparison.Ordinal);
        Assert.Contains("Wizard_Time_Hour_Tip", wizard, StringComparison.Ordinal);
        Assert.Contains("Wizard_Time_Minute_Tip", wizard, StringComparison.Ordinal);
        Assert.Contains("ToolTipService.SetToolTip(_hour", wizard, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetHelpText(_hour", wizard, StringComparison.Ordinal);
        Assert.Contains("ToolTipService.SetToolTip(_minute", wizard, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetHelpText(_minute", wizard, StringComparison.Ordinal);

        // Wizard footer and try buttons must declare accessible Name, ToolTip, and HelpText.
        Assert.Contains("AutomationProperties.SetName(_recommended", wizard, StringComparison.Ordinal);
        Assert.Contains("ToolTipService.SetToolTip(_recommended", wizard, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetHelpText(_recommended", wizard, StringComparison.Ordinal);
        Assert.Contains("Wizard_Recommended_Tip", wizard, StringComparison.Ordinal);

        Assert.Contains("AutomationProperties.SetName(_back", wizard, StringComparison.Ordinal);
        Assert.Contains("ToolTipService.SetToolTip(_back", wizard, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetHelpText(_back", wizard, StringComparison.Ordinal);
        Assert.Contains("Wizard_Back_Tip", wizard, StringComparison.Ordinal);

        Assert.Contains("AutomationProperties.SetName(_skip", wizard, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetName(_next", wizard, StringComparison.Ordinal);
        Assert.Contains("ToolTipService.SetToolTip(b", wizard, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetHelpText(b", wizard, StringComparison.Ordinal);

        foreach (var lang in SupportedLanguages.All)
        {
            var map = LoadLocale(lang.Tag);
            var start = map["Settings_DayStart"];
            var end = map["Settings_DayEnd"];
            var names = new[]
            {
                string.Format(map["Wizard_Time_Hour"], start),
                string.Format(map["Wizard_Time_Minute"], start),
                string.Format(map["Wizard_Time_Hour"], end),
                string.Format(map["Wizard_Time_Minute"], end),
            };
            Assert.All(names, n => Assert.False(string.IsNullOrWhiteSpace(n)));
            Assert.Equal(4, names.Distinct(StringComparer.Ordinal).Count());
        }
    }

    [Fact]
    public void ApprovalCardAndLanguageKeepButtons_HaveAccessibleNamesAndTooltips()
    {
        var approval = ReadUi("ApprovalCardWindow.cs");
        Assert.Contains("AutomationProperties.SetName(allow", approval, StringComparison.Ordinal);
        Assert.Contains("ToolTipService.SetToolTip(allow", approval, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetHelpText(allow", approval, StringComparison.Ordinal);
        Assert.Contains("Approval_Allow_Tip", approval, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetName(notNow", approval, StringComparison.Ordinal);

        var keep = ReadUi("LanguageKeepWindow.cs");
        Assert.Contains("AutomationProperties.SetName(", keep, StringComparison.Ordinal);
        Assert.Contains("Language_Keep_Button_Tip", keep, StringComparison.Ordinal);
        Assert.Contains("Language_GoBack_Button_Tip", keep, StringComparison.Ordinal);
    }

    [Fact]
    public void WhatsNewWindow_ShowMeLinks_HaveDistinctAccessibleNamesAndTooltipsAcrossAllCards()
    {
        var whatsNew = ReadUi("WhatsNewWindow.cs");
        Assert.Contains("WhatsNew_ShowMe_Accessible", whatsNew, StringComparison.Ordinal);
        Assert.Contains("WhatsNew_ShowMe_Tip", whatsNew, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetName(show", whatsNew, StringComparison.Ordinal);
        Assert.Contains("ToolTipService.SetToolTip(show", whatsNew, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetHelpText(show", whatsNew, StringComparison.Ordinal);

        var linkedCards = WhatsNewPlan.Cards.Where(c => c.Page is not null).ToList();
        Assert.True(linkedCards.Count >= 2, "Expected multiple linked What's New cards to verify unique Show me names.");

        foreach (var lang in SupportedLanguages.All)
        {
            var map = LoadLocale(lang.Tag);
            var names = linkedCards.Select(c => string.Format(map["WhatsNew_ShowMe_Accessible"], map[c.Key + "_Title"])).ToList();
            var tips = linkedCards.Select(c => string.Format(map["WhatsNew_ShowMe_Tip"], map[c.Key + "_Title"])).ToList();
            Assert.All(names, n => Assert.False(string.IsNullOrWhiteSpace(n)));
            Assert.All(tips, t => Assert.False(string.IsNullOrWhiteSpace(t)));
            Assert.Equal(linkedCards.Count, names.Distinct(StringComparer.Ordinal).Count());
            Assert.Equal(linkedCards.Count, tips.Distinct(StringComparer.Ordinal).Count());
        }
    }

    [Fact]
    public void All20Locales_ContainD3AccessibilityKeys_WithBomAndPlaceholders()
    {
        var requiredPlain = new[]
        {
            "Wizard_Recommended_Tip",
            "Wizard_Back_Tip",
            "Wizard_Try_Stretch_Tip",
            "Wizard_Try_Poke_Tip",
            "Approval_Allow_Tip",
            "Language_Keep_Button_Tip",
            "Language_GoBack_Button_Tip",
        };
        var requiredFormatted = new[]
        {
            "Wizard_Time_Hour",
            "Wizard_Time_Minute",
            "Wizard_Time_Hour_Tip",
            "Wizard_Time_Minute_Tip",
            "WhatsNew_ShowMe_Accessible",
            "WhatsNew_ShowMe_Tip",
        };

        var root = RepoRoot();
        foreach (var lang in SupportedLanguages.All)
        {
            var path = Path.Combine(root, "src", "DeskPal", "Strings", lang.Tag, "Resources.resw");
            var bytes = File.ReadAllBytes(path);
            Assert.True(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF, $"Missing UTF-8 BOM in {path}");
            var map = LoadLocale(lang.Tag);
            foreach (var key in requiredPlain)
                Assert.True(map.TryGetValue(key, out var val) && !string.IsNullOrWhiteSpace(val), $"{lang.Tag}: missing {key}");
            foreach (var key in requiredFormatted)
            {
                Assert.True(map.TryGetValue(key, out var val) && !string.IsNullOrWhiteSpace(val), $"{lang.Tag}: missing {key}");
                Assert.Contains("{0}", val, StringComparison.Ordinal);
            }
        }
    }
}
