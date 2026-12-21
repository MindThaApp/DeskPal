using System.Globalization;
using System.Xml.Linq;
using DeskPal.Core;

namespace DeskPal.Core.Tests;

// The one day-status model (replaces the separate Today, quick panel and tray menu models): every state of the
// concept's section 5A with its honest status line, its single primary action and the controls that work in it.
public sealed class DayStateTests
{
    private static readonly DateTimeOffset At1420 = new(2026, 12, 21, 14, 20, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Monday0800 = new(2026, 12, 28, 8, 0, 0, TimeSpan.Zero);

    private static DayInput Input(
        bool showing = false, bool working = true, bool anyOn = true, bool hasNext = true,
        int done = 3, params DayHold[] holds) =>
        new(NextDue: hasNext ? (NudgeKind.Eyes, At1420) : null,
            Holds: holds, NudgeShowing: showing, WorkingNow: working, AnyReminderOn: anyOn,
            NextWorkStart: working ? null : Monday0800,
            StretchesToday: done, EyeBreaksToday: 0, WalksToday: 0);

    private static DayHold Hold(string source, string reason = "reason") => new(source, reason, At1420.AddMinutes(30));

    private static DayState Eval(DayInput i) => DayState.Evaluate(i);

    [Fact]
    public void Running_NamesTheNextBreak_AndOffersStretchNow()
    {
        var d = Eval(Input());
        Assert.Equal(DayKind.Running, d.Kind);
        Assert.Equal("Home_NextLine", d.StatusKey);
        Assert.Equal(At1420, d.StatusTime);
        Assert.Equal(NudgeKind.Eyes, d.NextKind);
        Assert.Equal(DayAction.StretchNow, d.PrimaryAction);
        Assert.True(d.StretchNow is { Visible: true, Enabled: true, IsPrimary: true });
        Assert.True(d.EyeBreakNow is { Visible: true, Enabled: true, IsPrimary: false });
        Assert.Equal("Common_Pause30", d.PauseResume.LabelKey);
        Assert.False(d.Resume.Visible);
        Assert.False(d.EndFocus.Visible);
        Assert.False(d.SettingsAction.Visible);
        Assert.False(d.ShowActionsBar);
        Assert.Equal(0, d.MoreHolds);
    }

    [Fact]
    public void Running_WithNothingDue_SaysSo()
    {
        var d = Eval(Input(hasNext: false));
        Assert.Equal(DayKind.Running, d.Kind);
        Assert.Equal("Home_NextNothing", d.StatusKey);
        Assert.Null(d.StatusTime);
    }

    [Fact]
    public void NudgeShowing_DisablesBothBreakButtons_WithAReason()
    {
        var d = Eval(Input(showing: true));
        Assert.Equal(DayKind.NudgeShowing, d.Kind);
        Assert.Equal("Day_Status_NudgeShowing", d.StatusKey);
        Assert.Equal(DayAction.None, d.PrimaryAction);
        Assert.True(d.StretchNow is { Visible: true, Enabled: false, IsPrimary: false });
        Assert.True(d.EyeBreakNow is { Visible: true, Enabled: false });
        Assert.Equal(DayState.BreakShowingReason, d.StretchNow.DisabledReasonKey);
        Assert.Equal(DayState.BreakShowingReason, d.EyeBreakNow.DisabledReasonKey);
    }

    [Fact]
    public void Paused_OffersResume_AndNamesWhenItEnds()
    {
        var hold = Hold(NudgeScheduler.ManualSource, "Paused");
        var d = Eval(Input(holds: hold));
        Assert.Equal(DayKind.Paused, d.Kind);
        Assert.Equal("Home_PausedUntil", d.StatusKey);
        Assert.Equal(hold.Until, d.StatusTime);
        Assert.Equal(DayAction.Resume, d.PrimaryAction);
        Assert.True(d.Resume is { Visible: true, Enabled: true, IsPrimary: true });
        Assert.Equal("Common_Resume", d.PauseResume.LabelKey);
        Assert.True(d.PauseResume.IsPrimary);
        Assert.True(d.ShowActionsBar);
        Assert.True(d.StretchNow is { Enabled: true, IsPrimary: false });
        Assert.True(d.ShowNextUpLine);
    }

    [Fact]
    public void Focus_OffersEndFocus()
    {
        var d = Eval(Input(holds: Hold(NudgeScheduler.FocusSource, "Focus")));
        Assert.Equal(DayKind.Focus, d.Kind);
        Assert.Equal("Today_Status_Focus", d.StatusKey);
        Assert.Equal(DayAction.EndFocus, d.PrimaryAction);
        Assert.True(d.EndFocus is { Visible: true, Enabled: true, IsPrimary: true });
        Assert.False(d.Resume.Visible);
        Assert.Equal("Today_EndFocus", d.PauseResume.LabelKey);
    }

    [Theory]
    [InlineData(NudgeScheduler.CallSource, DayKind.InCall, "Day_Status_InCall")]
    [InlineData(NudgeScheduler.DndSource, DayKind.DoNotDisturb, "Day_Status_Dnd")]
    [InlineData(NudgeScheduler.FullScreenSource, DayKind.FullScreen, "Day_Status_FullScreen")]
    public void MachineHolds_AreThreeSeparateCauses_WithNoPrimaryAction_AndStretchNowStays(string source, DayKind kind, string key)
    {
        var d = Eval(Input(holds: Hold(source)));
        Assert.Equal(kind, d.Kind);
        Assert.Equal(key, d.StatusKey);
        Assert.Equal(DayAction.None, d.PrimaryAction);
        Assert.True(d.StretchNow is { Visible: true, Enabled: true, IsPrimary: false });
        Assert.False(d.Resume.Visible);
        Assert.False(d.ShowActionsBar);
    }

    [Fact]
    public void OtherHold_Snoozed_NamesItsReason()
    {
        var d = Eval(Input(holds: Hold(NudgeScheduler.SnoozeSource, "Snoozed")));
        Assert.Equal(DayKind.OtherHold, d.Kind);
        Assert.Equal("Home_Held", d.StatusKey);
        Assert.Equal("Snoozed", d.StatusReason);
    }

    [Fact]
    public void OutsideWorkingHours_SaysWhenWorkResumes_AndOffersChangeHours_AndHidesPause()
    {
        var d = Eval(Input(working: false));
        Assert.Equal(DayKind.OutsideHours, d.Kind);
        Assert.Equal("Day_Status_OffDuty", d.StatusKey);
        Assert.Equal(Monday0800, d.StatusTime);
        Assert.Equal(DayAction.ChangeHours, d.PrimaryAction);
        Assert.True(d.SettingsAction is { Visible: true, Enabled: true, IsPrimary: true });
        Assert.Equal("Day_Action_ChangeHours", d.SettingsAction.LabelKey);
        Assert.False(d.PauseResume.Visible);
        Assert.False(d.ShowNextUpLine);
    }

    [Fact]
    public void AllRemindersOff_OffersSettings_AndHidesPause()
    {
        var d = Eval(Input(anyOn: false, hasNext: false));
        Assert.Equal(DayKind.AllOff, d.Kind);
        Assert.Equal("Today_Status_NoNudges", d.StatusKey);
        Assert.Equal(DayAction.OpenSettings, d.PrimaryAction);
        Assert.True(d.SettingsAction is { Visible: true, IsPrimary: true });
        Assert.Equal("Home_OpenSettings.Content", d.SettingsAction.LabelKey);
        Assert.False(d.PauseResume.Visible);
        Assert.False(d.ShowNextUpLine);
    }

    // The order in which causes win: each row beats every row below it.
    [Fact]
    public void Precedence_EachCauseBeatsTheOnesBelowIt()
    {
        var all = new[]
        {
            Hold(NudgeScheduler.ManualSource), Hold(NudgeScheduler.FocusSource), Hold(NudgeScheduler.CallSource),
            Hold(NudgeScheduler.DndSource), Hold(NudgeScheduler.FullScreenSource), Hold(NudgeScheduler.SnoozeSource),
        };
        Assert.Equal(DayKind.NudgeShowing, Eval(Input(showing: true, working: false, anyOn: false, holds: all)).Kind);
        Assert.Equal(DayKind.AllOff, Eval(Input(working: false, anyOn: false, holds: all)).Kind);
        Assert.Equal(DayKind.Paused, Eval(Input(working: false, holds: all)).Kind);
        Assert.Equal(DayKind.Focus, Eval(Input(working: false, holds: all[1..])).Kind);
        Assert.Equal(DayKind.OutsideHours, Eval(Input(working: false, holds: all[2..])).Kind);
        Assert.Equal(DayKind.InCall, Eval(Input(holds: all[2..])).Kind);
        Assert.Equal(DayKind.DoNotDisturb, Eval(Input(holds: all[3..])).Kind);
        Assert.Equal(DayKind.FullScreen, Eval(Input(holds: all[4..])).Kind);
        Assert.Equal(DayKind.OtherHold, Eval(Input(holds: all[5..])).Kind);
    }

    [Fact]
    public void SeveralHolds_NameTheFirst_AndCountTheRest()
    {
        var d = Eval(Input(holds: [Hold(NudgeScheduler.CallSource, "In a call"), Hold(NudgeScheduler.DndSource, "Do not disturb"), Hold(NudgeScheduler.SnoozeSource, "Snoozed")]));
        Assert.Equal(DayKind.InCall, d.Kind);
        Assert.Equal(2, d.MoreHolds);
        Assert.Equal(["Do not disturb", "Snoozed"], d.MoreReasons);
    }

    [Fact]
    public void EmptyDay_TheStretchButtonIsTheOnlyPrimary()
    {
        var paused = Eval(Input(done: 0, holds: Hold(NudgeScheduler.ManualSource)));
        Assert.True(paused.ShowEmptyState);
        Assert.True(paused.EmptyStretch.IsPrimary);
        Assert.False(paused.Resume.IsPrimary);
        var off = Eval(Input(done: 0, working: false));
        Assert.True(off.EmptyStretch.IsPrimary);
        Assert.False(off.SettingsAction.IsPrimary);
        var done = Eval(Input(done: 2));
        Assert.False(done.ShowEmptyState);
        Assert.False(done.EmptyStretch.Visible);
    }

    [Fact]
    public void EmptyDay_WhileABreakShows_TheStretchButtonIsDisabledWithAReason()
    {
        var d = Eval(Input(done: 0, showing: true));
        Assert.True(d.EmptyStretch is { Visible: true, Enabled: false });
        Assert.Equal(DayState.BreakShowingReason, d.EmptyStretch.DisabledReasonKey);
    }

    [Fact]
    public void EveryCause_HasItsOwnStatusLine()
    {
        var all = new[] { Hold(NudgeScheduler.ManualSource), Hold(NudgeScheduler.FocusSource), Hold(NudgeScheduler.CallSource), Hold(NudgeScheduler.DndSource), Hold(NudgeScheduler.FullScreenSource), Hold(NudgeScheduler.SnoozeSource) };
        var states = new[]
        {
            Eval(Input(showing: true)), Eval(Input(anyOn: false)), Eval(Input(holds: all)), Eval(Input(holds: all[1..])), Eval(Input(working: false)),
            Eval(Input(holds: all[2..])), Eval(Input(holds: all[3..])), Eval(Input(holds: all[4..])), Eval(Input(holds: all[5..])), Eval(Input()),
        };
        Assert.Equal(Enum.GetValues<DayKind>().Length, states.Select(s => s.Kind).Distinct().Count());
        Assert.Equal(states.Length, states.Select(s => s.StatusKey).Distinct().Count());
    }

    // ---- built from a real scheduler (fake clock), the way the app builds it ----

    private static DayInput FromScheduler(NudgeScheduler s, DeskPalSettings settings, DateTimeOffset now) =>
        new(s.NextDue, s.Holds.Select(h => new DayHold(h.Source, h.Reason, h.Until)).ToList(), s.Current is not null,
            s.IsWorkingTime(now), Enum.GetValues<NudgeKind>().Any(settings.IsScheduled),
            s.IsWorkingTime(now) ? null : s.NextWorkStart(now), s.StretchesToday, s.EyeBreaksToday, s.WalksToday);

    [Fact]
    public void FromAScheduler_SaturdayIsOffDuty_UntilMondayStart_AndACallDuringWorkIsInCall()
    {
        var settings = new DeskPalSettings();
        var saturday = new DateTimeOffset(2026, 12, 19, 11, 0, 0, TimeSpan.Zero);
        var clock = new FakeTime(saturday);
        var s = new NudgeScheduler(clock, settings);
        var d = Eval(FromScheduler(s, settings, clock.GetLocalNow()));
        Assert.Equal(DayKind.OutsideHours, d.Kind);
        Assert.Equal(DayOfWeek.Monday, d.StatusTime!.Value.DayOfWeek);
        Assert.Equal(settings.WorkingHours.Start, TimeOnly.FromTimeSpan(d.StatusTime.Value.TimeOfDay));

        var monday = new DateTimeOffset(2026, 12, 21, 10, 0, 0, TimeSpan.Zero);
        var clock2 = new FakeTime(monday);
        var s2 = new NudgeScheduler(clock2, settings);
        Assert.Equal(DayKind.Running, Eval(FromScheduler(s2, settings, clock2.GetLocalNow())).Kind);
        s2.StartHold(NudgeScheduler.CallSource, "In a call", monday.AddMinutes(30), seated: true);
        Assert.Equal(DayKind.InCall, Eval(FromScheduler(s2, settings, clock2.GetLocalNow())).Kind);
        s2.EndHold(NudgeScheduler.CallSource);
        s2.Execute(new PauseCommand(Minutes: 30));
        Assert.Equal(DayKind.Paused, Eval(FromScheduler(s2, settings, clock2.GetLocalNow())).Kind);
    }

    [Fact]
    public void FromAScheduler_AllRemindersOff_IsAllOff()
    {
        var settings = new DeskPalSettings { MovementEnabled = false, EyesEnabled = false, Water = WaterMode.Off };
        var monday = new DateTimeOffset(2026, 12, 21, 10, 0, 0, TimeSpan.Zero);
        var clock = new FakeTime(monday);
        var s = new NudgeScheduler(clock, settings);
        Assert.Equal(DayKind.AllOff, Eval(FromScheduler(s, settings, clock.GetLocalNow())).Kind);
    }

    // ---- every key the model can name exists in every shipped locale ----

    private static IEnumerable<string> ShippedResw()
    {
        var dir = TestRepo.App("Strings");
        return Directory.EnumerateDirectories(dir).Select(d => Path.Combine(d, "Resources.resw"));
    }

    private static HashSet<string> Names(string resw) =>
        XDocument.Load(resw).Root!.Elements("data").Select(e => (string)e.Attribute("name")!).ToHashSet(StringComparer.Ordinal);

    [Fact]
    public void EveryKeyTheModelCanName_ExistsInEveryShippedLocale()
    {
        var all = new[] { Hold(NudgeScheduler.ManualSource), Hold(NudgeScheduler.FocusSource), Hold(NudgeScheduler.CallSource), Hold(NudgeScheduler.DndSource), Hold(NudgeScheduler.FullScreenSource), Hold(NudgeScheduler.SnoozeSource) };
        var inputs = new[]
        {
            Input(showing: true, done: 0), Input(anyOn: false), Input(holds: all), Input(holds: all[1..]), Input(working: false),
            Input(holds: all[2..]), Input(holds: all[3..]), Input(holds: all[4..]), Input(holds: all[5..]), Input(), Input(hasNext: false),
        };
        var keys = new HashSet<string> { "Day_Hold_More", "Hold_FullScreen", "Hold_Dnd" };
        foreach (var d in inputs.Select(Eval))
        {
            keys.Add(d.StatusKey);
            foreach (var c in new[] { d.StretchNow, d.EyeBreakNow, d.PauseResume, d.Resume, d.EndFocus, d.SettingsAction, d.EmptyStretch })
            {
                if (c.LabelKey is not null) keys.Add(c.LabelKey);
                if (c.DisabledReasonKey is not null) keys.Add(c.DisabledReasonKey);
            }
        }
        var files = ShippedResw().ToList();
        Assert.True(files.Count >= 20, "Expected the shipped locales, found " + files.Count);
        var problems = new List<string>();
        foreach (var file in files)
        {
            var names = Names(file);
            foreach (var key in keys.Where(k => !names.Contains(k))) problems.Add(Path.GetFileName(Path.GetDirectoryName(file)) + ": " + key);
        }
        Assert.True(problems.Count == 0, string.Join("; ", problems.Take(12)) + $" ({problems.Count} missing)");
    }

    // ---- the surfaces read the model, not their own copies ----

    [Fact]
    public void EverySurface_ReadsTheOneDayModel()
    {
        foreach (var file in new[] { "MainPages.cs", "HomePage.xaml.cs", "QuickPanelWindow.xaml.cs", "TrayMenuWindow.xaml.cs", "App.xaml.cs" })
            Assert.Contains("HomeInfo.Day(", TestRepo.ReadApp(file));
        foreach (var file in TestRepo.AppSourceFiles())
        {
            var text = File.ReadAllText(file);
            Assert.DoesNotContain("TodayPageState", text, StringComparison.Ordinal);
            Assert.DoesNotContain("QuickPanelState", text, StringComparison.Ordinal);
            Assert.DoesNotContain("HomeInfo.HoldsLine", text, StringComparison.Ordinal);
        }
    }
}

public sealed class RegionTimeTests
{
    private static readonly DateTimeOffset Afternoon = new(2026, 12, 21, 14, 20, 0, TimeSpan.Zero);

    [Fact]
    public void TwelveHourRegion_ShowsAmPm()
    {
        var text = RegionTime.Short(Afternoon, CultureInfo.GetCultureInfo("en-US"));
        Assert.Contains("2:20", text);
        Assert.Contains("PM", text);
        Assert.DoesNotContain("14:20", text);
    }

    [Fact]
    public void TwentyFourHourRegion_ShowsTwentyFourHours()
    {
        var text = RegionTime.Short(Afternoon, CultureInfo.GetCultureInfo("de-DE"));
        Assert.Equal("14:20", text);
    }

    [Fact]
    public void DayAndTime_NamesTheDayOnlyWhenNotToday()
    {
        var de = CultureInfo.GetCultureInfo("de-DE");
        var monday = new DateTimeOffset(2026, 12, 28, 8, 0, 0, TimeSpan.Zero);
        Assert.Equal("08:00", RegionTime.DayAndTime(monday, monday, de));
        var later = RegionTime.DayAndTime(monday, Afternoon, de);
        Assert.EndsWith(" 08:00", later);
        Assert.NotEqual("08:00", later);
    }

    [Fact]
    public void NoFixedClockPattern_RemainsInTheApp()
    {
        foreach (var file in TestRepo.AppSourceFiles())
        {
            var text = File.ReadAllText(file);
            Assert.False(System.Text.RegularExpressions.Regex.IsMatch(text, @"ToString\(""H{1,2}:mm""\)"), Path.GetFileName(file) + " formats a time with a fixed pattern");
        }
    }
}
