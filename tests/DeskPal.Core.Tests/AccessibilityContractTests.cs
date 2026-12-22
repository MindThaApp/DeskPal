using System.Xml.Linq;
using DeskPal.Core;
using DeskPal.Models;

namespace DeskPal.Core.Tests;

// UIA, keyboard, selectable-text, and error-details accessibility contract tests covering High and Medium audit findings.
public sealed class AccessibilityContractTests
{
    private static Dictionary<string, string> Strings(string locale) =>
        XDocument.Load(Path.Combine(TestRepo.App("Strings"), locale, "Resources.resw")).Root!.Elements("data")
            .ToDictionary(d => (string)d.Attribute("name")!, d => (string?)d.Element("value") ?? "", StringComparer.Ordinal);

    private static IEnumerable<string> Locales() =>
        Directory.EnumerateDirectories(TestRepo.App("Strings")).Select(Path.GetFileName).OfType<string>();

    [Fact]
    public void PortalErrorInfo_MapsAllErrorCodesToLocalizedKeysInAll20Locales_AndRedactsDetails()
    {
        foreach (var locale in Locales())
        {
            var map = Strings(locale);
            foreach (PortalErrorCode code in Enum.GetValues<PortalErrorCode>())
            {
                var (titleKey, msgKey, recKey) = PortalErrorInfo.KeysFor(code);
                Assert.True(map.TryGetValue(titleKey, out var t) && !string.IsNullOrWhiteSpace(t), $"{locale}: {titleKey}");
                Assert.True(map.TryGetValue(msgKey, out var m) && !string.IsNullOrWhiteSpace(m), $"{locale}: {msgKey}");
                Assert.True(map.TryGetValue(recKey, out var r) && !string.IsNullOrWhiteSpace(r), $"{locale}: {recKey}");
            }
            Assert.True(map.TryGetValue("Error_CodeLabel", out var cl) && cl.Contains("{0}"), $"{locale}: Error_CodeLabel");
        }

        Assert.Equal(PortalErrorCode.AccessDenied, PortalErrorInfo.FromException(new UnauthorizedAccessException()));
        Assert.Equal(PortalErrorCode.FileNotFound, PortalErrorInfo.FromException(new FileNotFoundException()));
        Assert.Equal(PortalErrorCode.FileInUse, PortalErrorInfo.FromException(new IOException("locked")));
        Assert.Equal(PortalErrorCode.SettingsCorrupted, PortalErrorInfo.FromException(new System.Text.Json.JsonException()));

        var redactor = new CrashReportRedactor(@"C:\Users\AliceSmith", "AliceSmith", "WORKSTATION", @"C:\Apps\DeskPal");
        var details = PortalErrorInfo.FormatDetails(
            "Save failed",
            "Could not save settings.",
            PortalErrorCode.AccessDenied,
            "Error code: AccessDenied",
            "Check permissions.",
            @"Access to C:\Users\AliceSmith\AppData\Local\DeskPal\settings.json denied on WORKSTATION",
            redactor);
        Assert.DoesNotContain("AliceSmith", details, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("WORKSTATION", details, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("AccessDenied", details, StringComparison.Ordinal);
    }

    [Fact]
    public void All7InfoBars_RouteThroughInfoBarHelperWithSelectableContentAndCopyDetails()
    {
        var helper = TestRepo.ReadApp("InfoBarHelper.cs");
        Assert.Contains("IsTextSelectionEnabled = true", helper, StringComparison.Ordinal);
        Assert.Contains("CrashReportRedactor.ForThisPc", helper, StringComparison.Ordinal);
        Assert.Contains("Loc.Get(\"Common_CopyDetails\")", helper, StringComparison.Ordinal);
        Assert.Contains("AutomationLiveSetting.Polite", helper, StringComparison.Ordinal);

        var homeCs = TestRepo.ReadApp("HomePage.xaml.cs");
        Assert.Contains("InfoBarHelper.SetMessage(TipBar", homeCs, StringComparison.Ordinal);
        Assert.Contains("InfoBarHelper.SetMessage(TrayFailedBar", homeCs, StringComparison.Ordinal);
        Assert.Contains("InfoBarHelper.SetMessage(SaveBlockedBar", homeCs, StringComparison.Ordinal);
        Assert.Contains("InfoBarHelper.SetMessage(RestoreBar", homeCs, StringComparison.Ordinal);
        Assert.Contains("HomeTrayCopyDetailsButton", homeCs, StringComparison.Ordinal);
        Assert.Contains("HomeSaveCopyDetailsButton", homeCs, StringComparison.Ordinal);

        var settingsCs = TestRepo.ReadApp("SettingsPage.xaml.cs");
        Assert.Contains("InfoBarHelper.SetMessage(bar", settingsCs, StringComparison.Ordinal);
        Assert.Contains("InfoBarHelper.SetMessage(note", settingsCs, StringComparison.Ordinal);
        Assert.Contains("SettingsSaveCopyDetailsButton", settingsCs, StringComparison.Ordinal);
        Assert.Contains("SettingsBackupCopyDetailsButton", settingsCs, StringComparison.Ordinal);

        var proCs = TestRepo.ReadApp("ProPage.cs");
        Assert.Contains("InfoBarHelper.SetMessage(_messageBar", proCs, StringComparison.Ordinal);
        Assert.Contains("ProMessageCopyDetailsButton", proCs, StringComparison.Ordinal);
    }

    [Fact]
    public void CommandPaletteFlyout_ScalesAndAllowsTextSelectionOnEmptyState()
    {
        var flyout = TestRepo.ReadApp("CommandPaletteFlyout.cs");
        Assert.Contains("IsTextSelectionEnabled = true", flyout, StringComparison.Ordinal);
        Assert.Contains("Appearance.ScaleFlyout(panel)", flyout, StringComparison.Ordinal);
        Assert.Contains("ToolTipService.SetToolTip(box", flyout, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetHelpText(box", flyout, StringComparison.Ordinal);
        Assert.Contains("ToolTipService.SetToolTip(list", flyout, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetHelpText(list", flyout, StringComparison.Ordinal);
        Assert.Contains("public static void ScaleFlyout(", TestRepo.ReadApp("Appearance.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public void SettingsWindow_ClosesLanguageSheetOnEscapeBeforeHidingWindow()
    {
        var sw = TestRepo.ReadApp("SettingsWindow.cs");
        Assert.Contains("page.CloseLanguageSheetIfOpen()", sw, StringComparison.Ordinal);
    }

    [Fact]
    public void MainWindow_MovesFocusIntoSettings_AndRestoresFocusOnOverlayClose()
    {
        var main = TestRepo.ReadApp("MainWindow.cs");
        Assert.Contains("_surfaceReturnFocus", main, StringComparison.Ordinal);
        Assert.Contains("_panelReturnFocus", main, StringComparison.Ordinal);
        Assert.Contains("RestoreFocus(ref _surfaceReturnFocus)", main, StringComparison.Ordinal);
        Assert.Contains("RestoreFocus(ref _panelReturnFocus)", main, StringComparison.Ordinal);
        Assert.Contains("_settingsPage?.FocusInitial()", main, StringComparison.Ordinal);

        var settings = TestRepo.ReadApp("SettingsPage.xaml.cs");
        Assert.Contains("public void FocusInitial()", settings, StringComparison.Ordinal);
    }

    [Fact]
    public void WelcomeWizard_DistinctTimeFields_StepFocus_AndUiaMetadata()
    {
        var wizard = TestRepo.ReadApp("WelcomeWizardWindow.cs");
        Assert.Contains("Loc.Format(\"Wizard_TimeHour\", name)", wizard, StringComparison.Ordinal);
        Assert.Contains("Loc.Format(\"Wizard_TimeMinute\", name)", wizard, StringComparison.Ordinal);
        Assert.Contains("ToolTipService.SetToolTip(_hour", wizard, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetHelpText(_hour", wizard, StringComparison.Ordinal);
        Assert.Contains("ToolTipService.SetToolTip(_minute", wizard, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetHelpText(_minute", wizard, StringComparison.Ordinal);
        Assert.Contains("_stepFocus[_page].Focus(FocusState.Programmatic)", wizard, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetName(_recommended", wizard, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetHelpText(_recommended", wizard, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetName(_back", wizard, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetHelpText(_back", wizard, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetHelpText(rhythm", wizard, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetHelpText(b, Loc.Get(tipKey))", wizard, StringComparison.Ordinal);
    }

    [Fact]
    public void WhatsNew_Approval_AndLanguageKeep_SetDistinctNamesAndTips()
    {
        var whatsNew = TestRepo.ReadApp("WhatsNewWindow.cs");
        Assert.Contains("var showName = $\"{Loc.Get(\"WhatsNew_ShowMe\")}: {title}\";", whatsNew, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetName(show, showName)", whatsNew, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetHelpText(show, showTip)", whatsNew, StringComparison.Ordinal);
        Assert.Contains("ToolTipService.SetToolTip(show, showTip)", whatsNew, StringComparison.Ordinal);

        var approval = TestRepo.ReadApp("ApprovalCardWindow.cs");
        Assert.Contains("AutomationProperties.SetName(allow", approval, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetHelpText(allow", approval, StringComparison.Ordinal);
        Assert.Contains("ToolTipService.SetToolTip(allow", approval, StringComparison.Ordinal);

        var langKeep = TestRepo.ReadApp("LanguageKeepWindow.cs");
        Assert.Contains("AutomationProperties.SetName(button, hasOld ? $\"{primary} ({old})\" : primary)", langKeep, StringComparison.Ordinal);
    }

    [Fact]
    public void InteractiveVisualSurfaces_HaveKeyboardActivation_AndHelpText()
    {
        var homeXaml = TestRepo.ReadApp("HomePage.xaml");
        var homeCs = TestRepo.ReadApp("HomePage.xaml.cs");
        Assert.Contains("x:Name=\"Stage\"", homeXaml, StringComparison.Ordinal);
        Assert.Contains("IsTabStop=\"True\"", homeXaml, StringComparison.Ordinal);
        Assert.Contains("KeyDown=\"OnStageKeyDown\"", homeXaml, StringComparison.Ordinal);
        Assert.Contains("<Button x:Name=\"SproutHit\"", homeXaml, StringComparison.Ordinal);
        Assert.Contains("OnStageKeyDown", homeCs, StringComparison.Ordinal);
        Assert.Contains("OnSproutClick", homeCs, StringComparison.Ordinal);

        var eyeXaml = TestRepo.ReadApp("EyeCuePillWindow.xaml");
        Assert.Contains("<Button x:Name=\"DismissButton\" x:Uid=\"Eye_PillRoot\"", eyeXaml, StringComparison.Ordinal);

        var hero = TestRepo.ReadApp("WelcomeHero.cs");
        Assert.Contains("_stage.IsTabStop = true;", hero, StringComparison.Ordinal);
        Assert.Contains("_stage.KeyDown +=", hero, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetHelpText(_stage", hero, StringComparison.Ordinal);

        var buddy = TestRepo.ReadApp("BloopBuddyWindow.cs");
        Assert.Contains("_body.IsTabStop = true;", buddy, StringComparison.Ordinal);
        Assert.Contains("_body.KeyDown +=", buddy, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetHelpText(_body", buddy, StringComparison.Ordinal);
    }

    [Fact]
    public void MediumFindings_Ribbon_TrayMenu_Customise_Settings_Home_Icons_Tooltips_PassContract()
    {
        var ribbon = TestRepo.ReadApp(Path.Combine("Shell", "DayRibbonView.cs"));
        Assert.Contains("var hitWidth = Math.Max(24, width);", ribbon, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetHelpText(button, name);", ribbon, StringComparison.Ordinal);

        var tray = TestRepo.ReadApp("TrayMenuWindow.xaml.cs");
        Assert.Contains("ToolTipService.SetToolTip(button, text);", tray, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetItemStatus(button,", tray, StringComparison.Ordinal);
        Assert.Contains("Loc.Get(\"Tray_StretchNow\")", tray, StringComparison.Ordinal);

        var custom = TestRepo.ReadApp("CustomisePanel.cs");
        Assert.Contains("AutomationProperties.SetAccessibilityView(_sprout", custom, StringComparison.Ordinal);
        Assert.DoesNotContain("state.SavesImmediately ? \"\" :", custom, StringComparison.Ordinal);

        var homeCs = TestRepo.ReadApp("HomePage.xaml.cs");
        Assert.Contains("Today_EndFocus_Tip", homeCs, StringComparison.Ordinal);
        Assert.Contains("Crash_NoticeDone_Tip", homeCs, StringComparison.Ordinal);

        var settingsCs = TestRepo.ReadApp("SettingsPage.xaml.cs");
        Assert.Contains("Settings_SectionsAccessible_Tip", settingsCs, StringComparison.Ordinal);
        Assert.Contains("Settings_ReminderDisabled_Tip", settingsCs, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetAccessibilityView(busy", settingsCs, StringComparison.Ordinal);
        Assert.Contains("ToolTipService.SetToolTip(path, app);", settingsCs, StringComparison.Ordinal);

        var quickCs = TestRepo.ReadApp("QuickPanelWindow.xaml.cs");
        Assert.Contains("ToolTipService.SetToolTip(SubText, SubText.Text);", quickCs, StringComparison.Ordinal);

        var pages = TestRepo.ReadApp("MainPages.cs");
        Assert.Contains("AutomationProperties.SetAccessibilityView(feedbackIcon", pages, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetHelpText(stage", pages, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetHelpText(sounds", pages, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetHelpText(card", pages, StringComparison.Ordinal);

        var tour = TestRepo.ReadApp("TourWindow.cs");
        Assert.Contains("AutomationProperties.SetAccessibilityView(_nextIcon", tour, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetAccessibilityView(icon", tour, StringComparison.Ordinal);

        var whatsNew = TestRepo.ReadApp("WhatsNewWindow.cs");
        Assert.Contains("AutomationProperties.SetAccessibilityView(tourIcon", whatsNew, StringComparison.Ordinal);

        var pro = TestRepo.ReadApp("ProPage.cs");
        Assert.Contains("AutomationProperties.SetAccessibilityView(_busy", pro, StringComparison.Ordinal);

        foreach (var locale in Locales())
        {
            var map = Strings(locale);
            Assert.True(map.TryGetValue("Nudge_More.AutomationProperties.HelpText", out var h) && !string.IsNullOrWhiteSpace(h),
                $"{locale}: Nudge_More.AutomationProperties.HelpText");
        }
    }
}
