using System.Text.RegularExpressions;
using System.Xml.Linq;
using DeskPal.Core;

namespace DeskPal.Core.Tests;

public class ActionButtonsAuditTests
{
    private static readonly Regex SurrogateEmoji = new(@"[\uD800-\uDBFF][\uDC00-\uDFFF]", RegexOptions.Compiled);

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "DeskPal.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("DeskPal.sln not found above " + AppContext.BaseDirectory);
    }

    private static string ReadUi(string fileName) =>
        File.ReadAllText(Path.Combine(RepoRoot(), "src", "DeskPal", fileName));

    [Fact]
    public void HomePage_StatusErrorAndGuidanceMessages_ExposeActionButtonsWithUiaMetadata()
    {
        var xaml = ReadUi("HomePage.xaml");
        var cs = ReadUi("HomePage.xaml.cs");

        // TipBar search action, Tray failure retry bar, Save-blocked retry + data folder bar, Restore bar, NextUp contextual actions.
        Assert.Contains("HomeTipBarSearchButton", xaml, StringComparison.Ordinal);
        Assert.Contains("HomeTrayFailedBar", xaml, StringComparison.Ordinal);
        Assert.Contains("HomeTrayRetryButton", xaml, StringComparison.Ordinal);
        Assert.Contains("HomeSaveBlockedBar", xaml, StringComparison.Ordinal);
        Assert.Contains("HomeSaveRetryButton", xaml, StringComparison.Ordinal);
        Assert.Contains("HomeSaveFolderLink", xaml, StringComparison.Ordinal);
        Assert.Contains("HomeRestoreBar", xaml, StringComparison.Ordinal);
        Assert.Contains("HomeRestoreButton", xaml, StringComparison.Ordinal);
        Assert.Contains("HomeNextUpResumeButton", xaml, StringComparison.Ordinal);
        Assert.Contains("HomeNextUpSettingsButton", xaml, StringComparison.Ordinal);

        Assert.Contains("AutomationProperties.SetName(TipSearchButton", cs, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetHelpText(TipSearchButton", cs, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetName(TrayRetryButton", cs, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetHelpText(TrayRetryButton", cs, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetName(SaveRetryButton", cs, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetName(SaveFolderLink", cs, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetName(RestoreButton", cs, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetName(NextUpResumeButton", cs, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetName(NextUpSettingsButton", cs, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetName(StartNowButton", cs, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetHelpText(WaterAdd", cs, StringComparison.Ordinal);
    }

    [Fact]
    public void TodayPage_GardenPage_AndWeeklyTrends_ActionButtonsCoverEveryMentionedAction()
    {
        var pages = ReadUi("MainPages.cs");
        var trends = ReadUi("WeeklyTrendsView.cs");
        var room = ReadUi("HomePage.xaml");

        // The Today room (stage, dock, day column): Start now for the next break, Resume and the settings action, the glass button.
        Assert.Contains("TodayStartNowButton", room, StringComparison.Ordinal);
        Assert.Contains("HomeNextUpResumeButton", room, StringComparison.Ordinal);
        Assert.Contains("HomeNextUpSettingsButton", room, StringComparison.Ordinal);
        Assert.Contains("TodayWaterAdd", room, StringComparison.Ordinal);
        Assert.Contains("GardenStretchButton", pages, StringComparison.Ordinal);
        Assert.Contains("GardenTodayButton", pages, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetName(card, $\"{label} ({Loc.Get(\"Garden_CurrentStage\")})\")", pages, StringComparison.Ordinal);

        // WeeklyTrendsView empty state mentions stretch, eye break, and glass of water -> all 3 buttons present with UIA.
        Assert.Contains("TrendsEmptyStretchButton", trends, StringComparison.Ordinal);
        Assert.Contains("TrendsEmptyEyeButton", trends, StringComparison.Ordinal);
        Assert.Contains("TrendsEmptyWaterButton", trends, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetName(startEye", trends, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetHelpText(startEye", trends, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetName(logWater", trends, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetHelpText(logWater", trends, StringComparison.Ordinal);
    }

    [Fact]
    public void SettingsPage_BackupErrorsSaveBlockedSearchAndPortalLink_ExposeActionButtonsAndUia()
    {
        var cs = ReadUi("SettingsPage.xaml.cs");

        Assert.Contains("SettingsSaveBlockedBar", cs, StringComparison.Ordinal);
        Assert.Contains("SettingsSaveRetryButton", cs, StringComparison.Ordinal);
        Assert.Contains("SettingsClearSearchButton", cs, StringComparison.Ordinal);
        Assert.Contains("SettingsBackupInfoBar", cs, StringComparison.Ordinal);
        Assert.Contains("SettingsBackupActionButton", cs, StringComparison.Ordinal);
        Assert.Contains("ImportOutcome.RollbackFailed", cs, StringComparison.Ordinal);
        Assert.Contains("Loc.Get(\"Common_Restart\")", cs, StringComparison.Ordinal);
        Assert.Contains("Loc.Get(\"Common_Retry\")", cs, StringComparison.Ordinal);
        Assert.Contains("Loc.Get(\"About_DataFolder\")", cs, StringComparison.Ordinal);
        Assert.Contains("SettingsAutomationPortalLink", cs, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetName(portalAction, label)", cs, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetHelpText(portalAction, tip)", cs, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetName(button, Loc.Get(\"Tour_Open\"))", cs, StringComparison.Ordinal);
    }

    [Fact]
    public void ProPage_AndCustomisePanel_ExposeStoreRetryOpenStoreAndUiaProperties()
    {
        var pro = ReadUi("ProPage.cs");
        var custom = ReadUi("CustomisePanel.cs");

        Assert.Contains("ProMessageBar", pro, StringComparison.Ordinal);
        Assert.Contains("ProMessageActionButton", pro, StringComparison.Ordinal);
        Assert.Contains("ms-windows-store://pdp/?ProductId=9P25MTVTB600", pro, StringComparison.Ordinal);
        Assert.Contains("https://apps.microsoft.com/detail/9P25MTVTB600", pro, StringComparison.Ordinal);
        Assert.Contains("Loc.Get(\"Pro_OpenStore\")", pro, StringComparison.Ordinal);
        Assert.Contains("Loc.Get(\"Common_Retry\")", pro, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetName(_try", pro, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetHelpText(_try", pro, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetHelpText(_buy", pro, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetName(_restore", pro, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetHelpText(_restore", pro, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetName(gotIt", pro, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetHelpText(gotIt", pro, StringComparison.Ordinal);

        Assert.Contains("CustomiseKeepButton", custom, StringComparison.Ordinal);
        Assert.Contains("CustomiseSeeProButton", custom, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetName(_keep", custom, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetHelpText(_keep", custom, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetName(_seePro", custom, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetHelpText(_seePro", custom, StringComparison.Ordinal);
    }

    [Fact]
    public void QuickPanelWindow_AndAppStartupNotices_ExposeRetryResumeAndOpenSettingsActions()
    {
        var qx = ReadUi("QuickPanelWindow.xaml");
        var qcs = ReadUi("QuickPanelWindow.xaml.cs");
        var app = ReadUi("App.xaml.cs");
        var hub = ReadUi("SettingsHub.cs");
        var consent = ReadUi("CrashConsentUi.cs");

        Assert.Contains("QuickStatusActionButton", qx, StringComparison.Ordinal);
        Assert.Contains("UpdateStatusAction", qcs, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetHelpText(SoundButton, name);", qcs, StringComparison.Ordinal);

        Assert.Contains("ShowTrayFailedNotice", app, StringComparison.Ordinal);
        Assert.Contains("RetryTrayIconCreation", app, StringComparison.Ordinal);
        Assert.Contains("case \"retry-tray\":", app, StringComparison.Ordinal);
        Assert.Contains("case \"retry-save\":", app, StringComparison.Ordinal);
        Assert.Contains("case \"open-data-folder\":", app, StringComparison.Ordinal);
        Assert.Contains("public bool SaveBlocked", hub, StringComparison.Ordinal);
        Assert.Contains("public bool TrayIconFailed", hub, StringComparison.Ordinal);
        Assert.Contains("CrashNoticeSettingsLink", consent, StringComparison.Ordinal);
    }

    [Fact]
    public void All20LocaleResources_ContainActionButtonKeys_WithBomXmlAndZeroSurrogateEmojis()
    {
        var stringsDir = Path.Combine(RepoRoot(), "src", "DeskPal", "Strings");
        var files = Directory.GetFiles(stringsDir, "Resources.resw", SearchOption.AllDirectories);
        Assert.Equal(SupportedLanguages.All.Count, files.Length);

        var requiredActionKeys = new[]
        {
            "Common_Retry",
            "Common_Retry_Tip",
            "Common_Restart",
            "Common_Restart_Tip",
            "Pro_OpenStore",
            "Pro_OpenStore_Tip",
            "Pro_TryFree_Tip",
            "Pro_Buy_Tip",
            "Pro_Restore_Tip",
            "Pro_Expiry_Dismiss_Tip",
            "Custom_Keep_Tip",
            "Home_TrayFailed_Title",
            "Home_TrayFailed_Body",
            "Settings_OpenPortal_Tip",
            "Settings_GetPortal_Tip",
        };

        foreach (var file in files)
        {
            var bytes = File.ReadAllBytes(file);
            Assert.True(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF,
                $"Missing UTF-8 BOM in {file}");

            var text = File.ReadAllText(file);
            Assert.False(SurrogateEmoji.IsMatch(text), $"Unexpected surrogate emoji in {file}");
            var doc = XDocument.Parse(text);
            var map = doc.Root!.Elements("data")
                .ToDictionary(e => (string)e.Attribute("name")!, e => (string?)e.Element("value") ?? "", StringComparer.Ordinal);
            Assert.True(map.Count >= 614, $"Expected >= 614 keys in {file}, found {map.Count}");
            foreach (var key in requiredActionKeys)
            {
                Assert.True(map.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value),
                    $"Missing or empty key '{key}' in {file}");
            }
        }
    }
}
