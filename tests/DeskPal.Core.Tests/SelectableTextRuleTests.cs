using System.Text.RegularExpressions;

namespace DeskPal.Core.Tests;

public sealed class SelectableTextRuleTests
{
    // ---- the rule: status, error, notice and detail text is selectable; headings, KPI labels and countdowns are not ----
    // A selectable TextBlock is a keyboard Tab stop, so a plain heading or number label must not be one.

    [Fact]
    public void Headings_KpiLabels_AndCountdowns_AreNotSelectable_InXaml()
    {
        var home = TestRepo.ReadApp("HomePage.xaml");
        foreach (var marker in new[] { "x:Uid=\"Home_NextUpHeader\"", "x:Uid=\"Home_TodayHeader\"", "x:Uid=\"Home_StreakHeader\"", "x:Uid=\"Home_RecapTitle\"", "x:Uid=\"Home_RecapIntro\"",
            "x:Name=\"MoveWord\"", "x:Name=\"EyesWord\"", "x:Name=\"WaterWord\"", "x:Name=\"RibbonTitle\"" })
            Assert.DoesNotContain("IsTextSelectionEnabled", ElementAt(home, marker), StringComparison.Ordinal);

        var nudge = TestRepo.ReadApp("NudgeCardWindow.xaml");
        foreach (var marker in new[] { "x:Name=\"TitleText\"", "x:Name=\"CountdownText\"", "x:Name=\"BonusHint\"" })
            Assert.DoesNotContain("IsTextSelectionEnabled", ElementAt(nudge, marker), StringComparison.Ordinal);

        // Any XAML text that is a heading (has a heading level) is not selectable.
        foreach (var path in TestRepo.AppSourceFiles().Where(p => p.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase)))
            foreach (Match m in Regex.Matches(File.ReadAllText(path), @"<TextBlock\b[^>]*?/?>", RegexOptions.Singleline))
                // GreetingText is the greeting line the Home page already made selectable before this rule (TodayRoomTests pins it).
                if (m.Value.Contains("AutomationProperties.HeadingLevel", StringComparison.Ordinal) && !m.Value.Contains("x:Name=\"GreetingText\"", StringComparison.Ordinal))
                    Assert.False(m.Value.Contains("IsTextSelectionEnabled", StringComparison.Ordinal), Path.GetFileName(path) + ": " + m.Value);
    }

    [Fact]
    public void Headings_KpiLabels_AndCountdowns_AreNotSelectable_InCode()
    {
        var pages = TestRepo.ReadApp("MainPages.cs");
        foreach (var marker in new[] { "public static TextBlock Title(", "public static TextBlock Heading(", "public static TextBlock Body(" })
            Assert.DoesNotContain("IsTextSelectionEnabled", MethodStart(pages, marker), StringComparison.Ordinal);
        foreach (var (file, marker) in new[]
        {
            ("LanguageKeepWindow.cs", "_newCountdown = new"), ("LanguageKeepWindow.cs", "_oldCountdown = new"), ("LanguageKeepWindow.cs", "Language_Keep_Title"),
            ("TourWindow.cs", "_title = new"), ("TourWindow.cs", "_step = new"), ("WhatsNewWindow.cs", "_title = new"),
            ("WeeklyTrendsView.cs", "var titleText = new"), ("WeeklyTrendsView.cs", "var valText = new"), ("WeeklyTrendsView.cs", "var subText = new"),
            ("SettingsPage.xaml.cs", "var sheetTitle = new"), ("ApprovalCardWindow.cs", "TextBlock _title = new"), ("HomePage.xaml.cs", "Crash_NoticeTitle"),
        })
        {
            var src = TestRepo.ReadApp(file);
            var at = src.IndexOf(marker, StringComparison.Ordinal);
            Assert.True(at >= 0, file + ": " + marker);
            Assert.DoesNotContain("IsTextSelectionEnabled", src[at..src.IndexOf(';', at)], StringComparison.Ordinal);
        }
    }

    [Fact]
    public void StatusErrorNoticeAndDetailText_StaysSelectable()
    {
        var notice = TestRepo.ReadApp("NoticeBar.cs");
        Assert.Contains("IsTextSelectionEnabled = true", notice[notice.IndexOf("SelectableText(", StringComparison.Ordinal)..], StringComparison.Ordinal);
        var approval = TestRepo.ReadApp("ApprovalCardWindow.cs");
        foreach (var field in new[] { "TextBlock _body = new", "TextBlock _detail = new" })
            Assert.Contains("IsTextSelectionEnabled = true", approval[approval.IndexOf(field, StringComparison.Ordinal)..approval.IndexOf(';', approval.IndexOf(field, StringComparison.Ordinal))], StringComparison.Ordinal);
    }

    [Fact]
    public void NoticeBar_NamesTheBarWithItsMessage_RemembersIt_AndMovesSharedControls()
    {
        var notice = TestRepo.ReadApp("NoticeBar.cs");
        // InfoBar.Message is empty once the text is in Content: the bar's own name carries it for screen readers.
        Assert.Matches(@"AutomationProperties\.SetName\(bar,\s*AccessibleName\(", notice);
        Assert.Contains("MessageOf(", notice, StringComparison.Ordinal);
        // A shared control (the data-folder link) leaves its old row before the new one takes it.
        Assert.Contains("Children.Remove(item)", notice, StringComparison.Ordinal);
        // Re-running the Home refresh reads the remembered text, never the emptied property.
        var home = TestRepo.ReadApp("HomePage.xaml.cs");
        Assert.DoesNotContain("SetContent(TipBar, TipBar.Message)", home, StringComparison.Ordinal);
        Assert.Contains("SetContent(TipBar, NoticeBar.MessageOf(TipBar))", home, StringComparison.Ordinal);
    }

    private static string ElementAt(string xaml, string marker)
    {
        var at = xaml.IndexOf(marker, StringComparison.Ordinal);
        Assert.True(at >= 0, marker);
        var start = xaml.LastIndexOf('<', at);
        return xaml[start..(xaml.IndexOf('>', at) + 1)];
    }

    private static string MethodStart(string src, string marker)
    {
        var at = src.IndexOf(marker, StringComparison.Ordinal);
        Assert.True(at >= 0, marker);
        return src[at..src.IndexOf("return t;", at, StringComparison.Ordinal)];
    }
}
