using System.Text.RegularExpressions;

namespace DeskPal.Core.Tests;

public class LayoutAndRtlAuditTests
{
    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "DeskPal.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("DeskPal.sln not found above " + AppContext.BaseDirectory);
    }

    [Fact]
    public void App_UsesBoundedTrayCreateCoordinator_WithExhaustionCaptureAndShutdownCancel()
    {
        var appText = File.ReadAllText(Path.Combine(RepoRoot(), "src", "DeskPal", "App.xaml.cs"));
        Assert.Contains("TrayCreateCoordinator<TaskbarIcon>", appText, StringComparison.Ordinal);
        Assert.Contains("ScheduleTrayRetry", appText, StringComparison.Ordinal);
        Assert.Contains("CrashReporting.CaptureCrash(ex, \"TrayIcon.ForceCreate\", handled: true)", appText, StringComparison.Ordinal);
        Assert.Contains("_trayCreator?.Cancel();", appText, StringComparison.Ordinal);
        Assert.Contains("_trayRetryTimer?.Stop();", appText, StringComparison.Ordinal);
    }

    [Fact]
    public void MainWindow_GoesNarrowBelow900_ThroughTheSwitcherModel()
    {
        // The pane's 640/900 thresholds are gone with the pane; the room switcher's model owns the narrow layout now.
        var text = File.ReadAllText(Path.Combine(RepoRoot(), "src", "DeskPal", "MainWindow.cs"));
        Assert.Contains("RoomSwitcherState.Evaluate(", text, StringComparison.Ordinal);
        Assert.Contains("SizeChanged", text, StringComparison.Ordinal);
        Assert.Equal(900, RoomSwitcherState.NarrowBelow);
    }

    [Fact]
    public void HomePage_StacksBelow720_PreservesLtrArtCanvas_AndWrapsQuickActions()
    {
        var xaml = File.ReadAllText(Path.Combine(RepoRoot(), "src", "DeskPal", "HomePage.xaml"));
        var cs = File.ReadAllText(Path.Combine(RepoRoot(), "src", "DeskPal", "HomePage.xaml.cs"));

        // Bloop's 3D stage keeps its left-to-right canvas in right-to-left languages.
        Assert.Contains("FlowDirection=\"LeftToRight\"", xaml[xaml.IndexOf("x:Name=\"StageCanvas\"", StringComparison.Ordinal)..], StringComparison.Ordinal);
        Assert.Contains("HorizontalScrollMode=\"Disabled\"", xaml, StringComparison.Ordinal);
        Assert.Contains("UpdateResponsiveLayout", cs, StringComparison.Ordinal);
        // The day column drops under the stage below 900 px (the one narrow breakpoint of the shell).
        Assert.Contains("_narrow = width < RoomSwitcherState.NarrowBelow", cs, StringComparison.Ordinal);
        Assert.Equal(900, RoomSwitcherState.NarrowBelow);
        Assert.Contains("WrapButtonLabel", cs, StringComparison.Ordinal);
    }

    [Fact]
    public void TodayPage_WeeklyTrends_AndGardenPage_AreResponsiveAndWrapped()
    {
        var mainPages = File.ReadAllText(Path.Combine(RepoRoot(), "src", "DeskPal", "MainPages.cs"));
        var trends = File.ReadAllText(Path.Combine(RepoRoot(), "src", "DeskPal", "WeeklyTrendsView.cs"));

        Assert.Contains("IsTabStop = false", mainPages, StringComparison.Ordinal);
        Assert.Contains("HorizontalScrollMode = ScrollMode.Disabled", mainPages, StringComparison.Ordinal);
        Assert.Contains("TextWrapping = TextWrapping.Wrap", mainPages, StringComparison.Ordinal);
        Assert.Contains("twoCol = width < 620", mainPages, StringComparison.Ordinal);

        Assert.Contains("stackKpis = width < 460", trends, StringComparison.Ordinal);
        Assert.Contains("stackHeader = width < 340", trends, StringComparison.Ordinal);
    }

    [Fact]
    public void SettingsPage_CollapsesSidePaneAndCardsOnNarrowWidths_AndMirrorsDialogs()
    {
        var xaml = File.ReadAllText(Path.Combine(RepoRoot(), "src", "DeskPal", "SettingsPage.xaml"));
        var cs = File.ReadAllText(Path.Combine(RepoRoot(), "src", "DeskPal", "SettingsPage.xaml.cs"));

        Assert.Contains("IsTabStop=\"False\"", xaml, StringComparison.Ordinal);
        Assert.Contains("SectionPicker", xaml, StringComparison.Ordinal);
        Assert.Contains("var narrow = width < 680", cs, StringComparison.Ordinal);
        Assert.Contains("radios.MaxColumns = narrow ? 1", cs, StringComparison.Ordinal);
        Assert.Contains("twoRowDays = width < 560", cs, StringComparison.Ordinal);
        Assert.Contains("Loc.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight", cs, StringComparison.Ordinal);
        Assert.Contains("DpWrappingComboTemplate", xaml, StringComparison.Ordinal);
        Assert.Contains("TextWrapping=\"Wrap\"", xaml, StringComparison.Ordinal);
        Assert.Contains("DpWrappingComboTemplate", cs, StringComparison.Ordinal);
        Assert.Contains("DpWrappingNavTemplate", xaml, StringComparison.Ordinal);
        Assert.Contains("DpWrappingNavTemplate", cs, StringComparison.Ordinal);
        Assert.Contains("RadioButtonsRowSpacing", xaml, StringComparison.Ordinal);
        Assert.Contains("SettingsCardLayout.Evaluate", cs, StringComparison.Ordinal);
        Assert.Contains("SettingsCardLayout.EvaluateSidePaneWidth", cs, StringComparison.Ordinal);
        Assert.Contains("SettingsCardLayout.EvaluateChoiceColumns", cs, StringComparison.Ordinal);
        Assert.Contains("SettingsCardLayout.ShouldStackWorkingHours", cs, StringComparison.Ordinal);
        Assert.Contains("SettingsCardLayout.ShouldWrapDayChips", cs, StringComparison.Ordinal);
    }

    [Fact]
    public void SettingsPage_HasNoTextInHorizontalStackPanels()
    {
        var xaml = File.ReadAllText(Path.Combine(RepoRoot(), "src", "DeskPal", "SettingsPage.xaml"));
        var cs = File.ReadAllText(Path.Combine(RepoRoot(), "src", "DeskPal", "SettingsPage.xaml.cs"));

        // Horizontal StackPanels measure children with infinite width, so wrapping TextBlocks never wrap and get clipped at the edge.
        foreach (Match m in Regex.Matches(xaml, @"<StackPanel\b[^>]*Orientation=""Horizontal""[^>]*>.*?</StackPanel>", RegexOptions.Singleline))
            Assert.DoesNotContain("<TextBlock", m.Value, StringComparison.Ordinal);

        foreach (Match m in Regex.Matches(cs, @"new\s+StackPanel\b\s*\{"))
        {
            var depth = 1;
            var i = m.Index + m.Length;
            while (i < cs.Length && depth > 0)
            {
                if (cs[i] == '{') depth++;
                else if (cs[i] == '}') depth--;
                i++;
            }
            var block = cs[m.Index..i];
            if (!Regex.IsMatch(block, @"^\s*new\s+StackPanel\b\s*\{[^{}]*Orientation\s*=\s*Orientation\.Horizontal")) continue;
            Assert.DoesNotContain("TextBlock", block, StringComparison.Ordinal);
            Assert.DoesNotContain("Secondary(", block, StringComparison.Ordinal);
            Assert.DoesNotContain("TitleBlock(", block, StringComparison.Ordinal);
        }

        // Automation Portal status sits in a Grid with a star column so it wraps beside the progress ring.
        var portalMethod = cs[cs.IndexOf("AddAutomationPortalCard(", StringComparison.Ordinal)..];
        var statusSection = portalMethod[..portalMethod.IndexOf("portalAction", StringComparison.Ordinal)];
        Assert.Contains("new Grid", statusSection, StringComparison.Ordinal);
        Assert.Contains("GridUnitType.Star", statusSection, StringComparison.Ordinal);
    }

    [Fact]
    public void ShellAndSettings_ScaleAllTextAndControls_AndNeverTrimPageTitles()
    {
        var appearance = File.ReadAllText(Path.Combine(RepoRoot(), "src", "DeskPal", "Appearance.cs"));
        var mainWindow = File.ReadAllText(Path.Combine(RepoRoot(), "src", "DeskPal", "MainWindow.cs"));
        var titleBar = File.ReadAllText(Path.Combine(RepoRoot(), "src", "DeskPal", "Shell", "ShellTitleBar.cs"));
        var switcher = File.ReadAllText(Path.Combine(RepoRoot(), "src", "DeskPal", "Shell", "RoomSwitcher.cs"));

        Assert.Contains("TimePicker", appearance[appearance.IndexOf("IsLeaf(", StringComparison.Ordinal)..appearance.IndexOf("SelectionExceptions", StringComparison.Ordinal)], StringComparison.Ordinal);
        Assert.DoesNotContain("TextTrimming.CharacterEllipsis", mainWindow, StringComparison.Ordinal);
        Assert.Contains("RoomSwitcherState.ShouldStackSurfaceBar", mainWindow, StringComparison.Ordinal);
        Assert.Contains("_titleBar.BarHeight", mainWindow, StringComparison.Ordinal);
        Assert.Contains("RoomSwitcherState.EvaluatePalettePill", titleBar, StringComparison.Ordinal);
        Assert.Contains("Appearance.TextStep", titleBar, StringComparison.Ordinal);
        Assert.Contains("Appearance.TextStep", switcher, StringComparison.Ordinal);
    }

    [Fact]
    public void QuickPanel_WrapsStatLabels_AndMirrorsEditChevronsForRtl()
    {
        var xaml = File.ReadAllText(Path.Combine(RepoRoot(), "src", "DeskPal", "QuickPanelWindow.xaml"));
        var cs = File.ReadAllText(Path.Combine(RepoRoot(), "src", "DeskPal", "QuickPanelWindow.xaml.cs"));

        Assert.Contains("TileScroll\" Grid.Row=\"2\" IsTabStop=\"False\"", xaml, StringComparison.Ordinal);
        Assert.Contains("EditSizeGrid", xaml, StringComparison.Ordinal);
        Assert.Contains("EarlierIcon.Glyph = Loc.IsRightToLeft ? \"\\uE76C\" : \"\\uE76B\"", cs, StringComparison.Ordinal);
        Assert.Contains("LaterIcon.Glyph = Loc.IsRightToLeft ? \"\\uE76B\" : \"\\uE76C\"", cs, StringComparison.Ordinal);
        Assert.Contains("TextWrapping = TextWrapping.Wrap", cs, StringComparison.Ordinal);
    }
}
