using System.Text.RegularExpressions;
using System.Xml.Linq;
using DeskPal.Core;

namespace DeskPal.Core.Tests;

// The Today room: Home and the old Today page are one room (the stage on the left, the 340 px day column on the right, the
// "Your day" ribbon under the stage), and Pro and About are side panels over it. The structure tests read the shell's source;
// the fit tests estimate text widths per script at 100% and 150% text size in every locale (the off-screen harness logs the
// measured fit of the real controls as "shell fit: ... today [...] ok/CLIPPED").
public sealed class TodayRoomTests
{
    private static string Room => TestRepo.ReadApp("HomePage.xaml");
    private static string RoomCode => TestRepo.ReadApp("HomePage.xaml.cs");
    private static string Main => TestRepo.ReadApp("MainWindow.cs");
    private static string Ribbon => TestRepo.ReadApp(Path.Combine("Shell", "DayRibbonView.cs"));

    // ---- one room ----

    [Fact]
    public void HomeAndTheOldTodayPage_AreOneRoom()
    {
        Assert.DoesNotContain("class TodayPage", TestRepo.ReadApp("MainPages.cs"), StringComparison.Ordinal);
        Assert.DoesNotContain("TodayPage", Main, StringComparison.Ordinal);
        // Every way into the Today room lands on the one view: Ctrl+1, Ctrl+2, the palette, links, an unknown tag.
        foreach (var tag in new[] { "home", "today", "nonsense", null })
        {
            var target = ShellRoutes.ForNavTag(tag);
            Assert.Equal(ShellPlace.Room, target.Place);
            Assert.Equal("today", target.View);
        }
        // The two old pages are two sections of the room.
        Assert.Equal("stage", ShellRoutes.ForNavTag("home").Section);
        Assert.Equal("day-column", ShellRoutes.ForNavTag("today").Section);
        Assert.Contains("_home.ShowSection(target.Section)", Main, StringComparison.Ordinal);
    }

    [Fact]
    public void TheRoom_HasTheStage_TheDock_TheDayColumn_AndTheRibbon()
    {
        foreach (var name in new[] { "SceneCard", "Desk", "StageCanvas", "Dock", "DayColumn", "RibbonCard", "NextCard", "RingsCard", "StreakCard", "RecapCard", "TrendsHost" })
            Assert.Contains($"x:Name=\"{name}\"", Room, StringComparison.Ordinal);
        // The day column is 340 px wide and drops under the stage below the shell's one narrow breakpoint (900 px).
        Assert.Contains("<ColumnDefinition x:Name=\"DayColumnDef\" Width=\"340\" />", Room, StringComparison.Ordinal);
        Assert.Contains("new GridLength(340)", RoomCode, StringComparison.Ordinal);
        Assert.Contains("_narrow = width < RoomSwitcherState.NarrowBelow", RoomCode, StringComparison.Ordinal);
        Assert.Equal(900, RoomSwitcherState.NarrowBelow);
        // The desk edge carries the identity; the wall and the desk come from the palette, never a hand-written colour.
        Assert.Contains("{ThemeResource DpDeskEdgeBrush}", Room, StringComparison.Ordinal);
        Assert.Contains("{ThemeResource DpDeskBrush}", Room, StringComparison.Ordinal);
        Assert.Contains("{ThemeResource DpWallBrush}", Room, StringComparison.Ordinal);
    }

    [Fact]
    public void TheDock_IsFourEqualButtons_OnePrimary_IconAndShortLabelOnly()
    {
        var dock = Room[Room.IndexOf("x:Name=\"Dock\"", StringComparison.Ordinal)..];
        dock = dock[..dock.IndexOf("</Grid>", StringComparison.Ordinal)];
        var buttons = Regex.Matches(dock, "<Button x:Name=\"(\\w+)\"[^>]*").Select(m => m.Value).ToList();
        Assert.Equal(4, buttons.Count);
        Assert.Equal(["StretchButton", "EyeButton", "GlassButton", "SoundButton"], Regex.Matches(dock, "<Button x:Name=\"(\\w+)\"").Select(m => m.Groups[1].Value));
        Assert.Single(buttons, b => b.Contains("DpPrimaryButtonStyle", StringComparison.Ordinal));
        Assert.Contains("DpPrimaryButtonStyle", buttons[0], StringComparison.Ordinal);   // Stretch now is the one primary
        Assert.All(buttons, b => Assert.Contains("HorizontalAlignment=\"Stretch\"", b, StringComparison.Ordinal));
        // Equal columns, in a row of four or a 2 x 2 block.
        Assert.Equal(4, Regex.Matches(dock, "<ColumnDefinition Width=\"\\*\" />").Count);
        Assert.Contains("DockLayout.Columns(", RoomCode, StringComparison.Ordinal);
        // Icon and label in the button; the explanation is the tooltip and the automation help text, never a line under it.
        foreach (var name in new[] { "StretchButton", "EyeButton", "GlassButton" })
        {
            Assert.Contains($"ToolTipService.SetToolTip({name},", RoomCode, StringComparison.Ordinal);
            Assert.Contains($"AutomationProperties.SetHelpText({name},", RoomCode, StringComparison.Ordinal);
        }
        Assert.Contains("UpdateSoundButton", RoomCode, StringComparison.Ordinal);
    }

    [Fact]
    public void NoDescriptionTextSitsUnderOrBesideAButton()
    {
        // Buttons hold an icon and a short label; the Next up card shows its one status line as text, not as a caption of a button.
        foreach (Match m in Regex.Matches(Room, "<Button\\b[^>]*[^/]>(?<body>.*?)</Button>", RegexOptions.Singleline))
            Assert.DoesNotContain("SecondaryTextStyle", m.Groups["body"].Value, StringComparison.Ordinal);
        Assert.DoesNotMatch(new Regex("Description|Caption"), Regex.Replace(Room, "AutomationProperties\\.\\w+", ""));
    }

    [Fact]
    public void TheRoomsText_IsSelectable()
    {
        foreach (var name in new[] { "GreetingText", "NextText", "NextTitle", "HoldsText", "MoveCount", "EyesCount", "WaterText", "StreakOverall", "StreakGoals", "StreakNote", "RibbonLine", "DeskLabel", "WaterOffText", "RecapLines" })
            Assert.Matches($"<TextBlock x:Name=\"{name}\"[^>]*IsTextSelectionEnabled=\"True\"", Room);
        // The ribbon's flyout text and hold labels too.
        Assert.Contains("IsTextSelectionEnabled = true", Ribbon, StringComparison.Ordinal);
    }

    // ---- Pro and About: side panels ----

    [Fact]
    public void ProAndAbout_AreSidePanelsOverTheRoom_ClosedByEscOrTheirCloseButton()
    {
        Assert.Contains("ShowPanel(", Main, StringComparison.Ordinal);
        Assert.Contains("ClosePanel", Main, StringComparison.Ordinal);
        Assert.Contains("_panelClose", Main, StringComparison.Ordinal);
        Assert.Contains("ShellRoutes.PanelCloseId", Main, StringComparison.Ordinal);
        Assert.Contains("_proPage ??= new ProPage(_ctx)", Main, StringComparison.Ordinal);
        Assert.Contains("_aboutPage ??= new AboutPage(_ctx)", Main, StringComparison.Ordinal);
        // Esc closes the panel first; Settings (never open together with a panel) goes back.
        Assert.Matches(new Regex(@"_panelKind != ShellPanel\.None\) ClosePanel\(\); else CloseSurface\(\)"), Main);
        // The title-bar Pro chip toggles the Pro panel.
        Assert.Contains("_panelKind == ShellPanel.Pro) ClosePanel(); else Navigate(\"pro\")", Main, StringComparison.Ordinal);
        // Panel motion uses the shared tokens (Reduced or Off motion snaps).
        Assert.Contains("Motion.FadeAndSlide(_panel", Main, StringComparison.Ordinal);
        Assert.DoesNotMatch(new Regex(@"TimeSpan\.FromMilliseconds\("), Main);
    }

    [Fact]
    public void AnOpenPanel_DoesNotChangeTheRoomOrAddABackBar()
    {
        foreach (var panel in new[] { ShellPanel.Pro, ShellPanel.About })
        {
            var s = RoomSwitcherState.Evaluate(new RoomSwitcherInput(ShellRoom.Bloop, ShellSurface.None, 1280, Panel: panel));
            Assert.Equal(ShellRoom.Bloop, s.Selected);
            Assert.False(s.BackVisible);
            Assert.Equal(panel, s.Panel);
        }
    }

    // ---- the undo and the water ----

    [Fact]
    public void UndoLastGlass_OnlyTakesBackTheAppsOwnCounter()
    {
        var time = new FakeTime(new DateTimeOffset(2026, 12, 21, 10, 0, 0, TimeSpan.Zero));
        var s = new NudgeScheduler(time, new DeskPalSettings());
        Assert.False(s.CanUndoWater);
        s.LogWater(250);
        s.LogWater(250);
        Assert.True(s.CanUndoWater);
        Assert.Equal(250, s.UndoWater());
        Assert.True(s.CanUndoWater);
        Assert.Equal(0, s.UndoWater());
        Assert.False(s.CanUndoWater);
        Assert.Equal(0, s.UndoWater());   // nothing left to take back
        // After a restart the saved total stays, but there is nothing the app can undo.
        s.LogWater(250);
        var again = new NudgeScheduler(time, new DeskPalSettings(), s.Snapshot());
        Assert.Equal(250, again.WaterMlToday);
        Assert.False(again.CanUndoWater);
        Assert.Equal(250, again.UndoWater());
    }

    [Fact]
    public void EveryControlOfTheRoom_WorksInTheStateItIsShownIn()
    {
        // Start now: disabled with the day model's reason while a nudge shows, hidden when nothing is scheduled.
        Assert.Contains("ApplyBreakButton(StartNowButton,", RoomCode, StringComparison.Ordinal);
        Assert.Contains("StartNowButton.Visibility = Visibility.Collapsed", RoomCode, StringComparison.Ordinal);
        Assert.Contains("DisabledReasonKey", RoomCode, StringComparison.Ordinal);
        // Undo last glass shows only while there is something to undo.
        Assert.Contains("WaterUndo.Visibility = s.CanUndoWater", RoomCode, StringComparison.Ordinal);
        // Turn water reminders on: disabled with its reason when the settings come from a newer Desk Pal.
        Assert.Contains("WaterOnLink.IsEnabled = !_ctx.Hub.File.IsNewerVersion", RoomCode, StringComparison.Ordinal);
        Assert.Contains("Today_WaterOn_Locked", RoomCode, StringComparison.Ordinal);
        Assert.Contains("if (_ctx.Hub.File.IsNewerVersion) return;", RoomCode, StringComparison.Ordinal);
        // The ribbon follows the scheduler's events, the minute and the size of its card; reduced motion keeps the Now marker still.
        Assert.Contains("_ctx.Scheduler.Event += OnSchedulerEvent", RoomCode, StringComparison.Ordinal);
        Assert.Contains("Motion.Enabled", RoomCode, StringComparison.Ordinal);
    }

    // ---- the dock decision ----

    [Theory]
    [InlineData(true, 620, 80, 2)]     // narrow: always 2 x 2
    [InlineData(false, 620, 130, 4)]   // wide and every label fits whole: a row of four
    [InlineData(false, 620, 160, 2)]   // one label too wide for a quarter: 2 x 2
    [InlineData(false, 400, 100, 2)]
    public void TheDock_IsARowOfFour_OnlyWhenEveryLabelFitsWhole(bool narrow, double available, double widest, int columns) =>
        Assert.Equal(columns, DockLayout.Columns(narrow, available, [60, widest, 70, 80]));

    // ---- fit in every locale ----

    private static readonly string[] Locales = Directory.EnumerateDirectories(TestRepo.App("Strings")).Select(Path.GetFileName).OfType<string>().ToArray();

    private static Dictionary<string, string> Strings(string locale) =>
        XDocument.Load(Path.Combine(TestRepo.App("Strings"), locale, "Resources.resw")).Root!.Elements("data")
            .ToDictionary(d => (string)d.Attribute("name")!, d => (string)d.Element("value")!, StringComparer.Ordinal);

    private static bool Breakable(char c) => c is >= '\u1100' and <= '\u11FF' or >= '\u2E80' and <= '\u9FFF' or >= '\uAC00' and <= '\uD7AF' or >= '\uF900' and <= '\uFAFF' or >= '\uFF00' and <= '\uFF60' or >= '\u0E00' and <= '\u0E7F';

    // The widest piece of text a line cannot be broken inside: a space-separated word, or one character of CJK and Thai.
    private static double LongestWord(string text, double size, double scale)
    {
        var widest = 0.0;
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var run = 0.0;
            foreach (var c in word)
            {
                if (Breakable(c)) { widest = Math.Max(widest, run); run = 0; widest = Math.Max(widest, ShellFitAndHighContrastTests.TextWidth(c.ToString(), size, scale)); }
                else run += ShellFitAndHighContrastTests.TextWidth(c.ToString(), size, scale);
            }
            widest = Math.Max(widest, run);
        }
        return widest;
    }

    public static IEnumerable<object[]> Cases() =>
        from locale in Directory.EnumerateDirectories(TestRepo.App("Strings")).Select(Path.GetFileName).OfType<string>()
        from scale in new[] { 1.0, 1.5 }
        from width in new[] { 640.0, 860.0, 1280.0 }
        select new object[] { locale, scale, width };

    // The width of the scene card for a window of that width: the day column and its gap come off a wide window.
    private static double SceneWidth(double window) => window < RoomSwitcherState.NarrowBelow ? window - 28 : window - 32 - 340 - 16;

    private static double TextMaxWidth(double window)
    {
        var w = SceneWidth(window);
        return Math.Max(240, Math.Min(w - 56 - (w >= 860 ? 200 : 0), 620));
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void TheDockLabels_NeverBreakInsideAWord_AtAnyTextSize(string locale, double scale, double window)
    {
        var s = Strings(locale);
        var glass = s["Today_DockGlass"].Replace("{0}", "250");
        var labels = new[] { s["Home_StretchNow.Content"], s["Home_EyeNow.Content"], glass, s["Home_SoundsOn"], s["Home_SoundsOff"] };
        var available = TextMaxWidth(window);
        // Icon 14 + gap 6, button padding 22 and its border.
        const double chrome = 14 + 6 + 22 + 2;
        var natural = labels.Take(3).Select(l => ShellFitAndHighContrastTests.TextWidth(l, 14, scale) + chrome)
            .Concat(new[] { Math.Max(ShellFitAndHighContrastTests.TextWidth(labels[3], 14, scale), ShellFitAndHighContrastTests.TextWidth(labels[4], 14, scale)) + chrome }).ToList();
        var columns = DockLayout.Columns(window < RoomSwitcherState.NarrowBelow, available, natural);
        var labelWidth = DockLayout.LabelWidth(available, columns, chrome);
        foreach (var label in labels)
            Assert.True(LongestWord(label, 14, scale) <= labelWidth,
                $"{locale} {scale:P0} {window}: \"{label}\" has a word of {LongestWord(label, 14, scale):F0} px for {labelWidth:F0} px ({columns} columns)");
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void TheRingsCard_AndNextUpActions_FitThe340ColumnAtAnyTextSize(string locale, double scale, double window)
    {
        _ = window;
        var s = Strings(locale);
        // Card 340, padding 16 each side; three rings share 308 minus two 6 px gaps.
        var cell = (340 - 32 - 12) / 3.0;
        string Fill(string key) => s[key].Replace("{0}", "2000").Replace("{1}", "2000");
        // A ring count is a few digits ("12 of 14"); the water total can have four ("2000 of 2000 ml").
        string Count(string key) => s[key].Replace("{0}", key == "Today_RingCount" ? "12" : "2000").Replace("{1}", key == "Today_RingCount" ? "14" : "2000");
        foreach (var key in new[] { "Today_RingCount", "Today_RingWater" })
            Assert.True(LongestWord(Count(key), 14, scale * 1.08) <= cell, $"{locale} {scale:P0}: {key} \"{Count(key)}\" needs {LongestWord(Count(key), 14, scale * 1.08):F0} px in {cell:F0}");
        foreach (var key in new[] { "Ribbon_Family_Move", "Ribbon_Family_Eyes", "Ribbon_Family_Water" })
            Assert.True(LongestWord(s[key], 12, scale) <= cell, $"{locale} {scale:P0}: {key} \"{s[key]}\" needs {LongestWord(s[key], 12, scale):F0} px in {cell:F0}");
        // The next-up actions share two equal columns of the card (308 - 8) / 2 minus padding, and wrap by word.
        var button = (340 - 32 - 8) / 2.0 - 24;
        foreach (var key in new[] { "Today_StartNow", "Common_Resume" })
            Assert.True(LongestWord(s[key], 14, scale) <= button, $"{locale} {scale:P0}: {key} \"{s[key]}\" needs {LongestWord(s[key], 14, scale):F0} px in {button:F0}");
        // The water note wraps in the card's width with its link under it.
        Assert.True(LongestWord(s["Today_WaterOn"], 12, scale) <= 308, $"{locale} {scale:P0}: link");
        Assert.True(LongestWord(s["Today_WaterOff"], 12, scale) <= 308, $"{locale} {scale:P0}: note");
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void TheRibbonHeader_FitsWhenTheLegendIsShown(string locale, double scale, double window)
    {
        var s = Strings(locale);
        var card = SceneWidth(window);
        const double legendMinCard = 660;
        if (card < legendMinCard) return;   // narrow cards drop the legend
        var inner = card - 32;
        string[] words = [s["Ribbon_Family_Move"], s["Ribbon_Family_Eyes"], s["Ribbon_Family_Water"], s["Ribbon_Legend_Skipped"], s["Ribbon_Legend_Hold"]];
        var legend = words.Sum(w => 10 + 6 + ShellFitAndHighContrastTests.TextWidth(w, 12, scale)) + 14 * (words.Length - 1);
        var title = ShellFitAndHighContrastTests.TextWidth(s["Ribbon_Title"], 14, scale) * 1.1;
        Assert.True(title + 12 + legend <= inner, $"{locale} {scale:P0} {window}: title {title:F0} + legend {legend:F0} in {inner:F0}");
    }

    // ---- strings ----

    [Fact]
    public void EveryKeyTheRoomUses_ExistsInAllLocales()
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var source in new[] { RoomCode, Ribbon, Main })
            foreach (Match m in Regex.Matches(source, "Loc\\.(?:Get|Format)\\(\"([^\"]+)\"")) keys.Add(m.Groups[1].Value);
        foreach (Match m in Regex.Matches(File.ReadAllText(Path.Combine(TestRepo.Root(), "src", "DeskPal.Core", "DayRibbonModel.cs")), "\"(Ribbon_Line_\\w+)\"")) keys.Add(m.Groups[1].Value);
        foreach (var k in new[] { "Today_StartNow_Tip", "Today_WaterOn_Tip", "Today_WaterOn_Locked", "Ribbon_Family_Move", "Ribbon_Family_Eyes", "Ribbon_Family_Water" })
            keys.Add(k);
        Assert.True(keys.Count >= 40, "expected the room's keys, found " + keys.Count);
        foreach (var locale in Locales)
        {
            var names = Strings(locale).Keys.Select(ResourceKeys.ToPriName).ToHashSet(StringComparer.Ordinal);
            foreach (var key in keys)
                Assert.True(names.Contains(ResourceKeys.ToPriName(key)), $"{locale}: no string for {key}");
        }
    }

    [Fact]
    public void TheNewStrings_KeepTheirPlaceholdersInEveryLocale()
    {
        var en = Strings("en-US");
        foreach (var key in en.Keys.Where(k => k.StartsWith("Ribbon_", StringComparison.Ordinal) || k.StartsWith("Today_", StringComparison.Ordinal) || k.StartsWith("Panel_", StringComparison.Ordinal)))
        {
            var want = Regex.Matches(en[key], "\\{\\d\\}").Select(m => m.Value).OrderBy(x => x).ToList();
            foreach (var locale in Locales)
            {
                var got = Regex.Matches(Strings(locale)[key], "\\{\\d\\}").Select(m => m.Value).OrderBy(x => x).ToList();
                Assert.True(want.SequenceEqual(got), $"{locale}: {key} placeholders {string.Join("", got)} instead of {string.Join("", want)}");
            }
        }
    }
}
