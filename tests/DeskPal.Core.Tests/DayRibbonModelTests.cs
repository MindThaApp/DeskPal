using DeskPal.Core;

namespace DeskPal.Core.Tests;

// The day ribbon of the Today room: one state per kind of day, one honest line each, beads in the right state and place.
public class DayRibbonModelTests
{
    // Wednesday 2026-11-11, working hours 08:00-17:00.
    private static readonly DateTimeOffset Day = new(2026, 11, 11, 0, 0, 0, TimeSpan.Zero);
    private static DateTimeOffset At(int h, int m = 0) => Day.AddHours(h).AddMinutes(m);
    private static readonly TimeOnly Start = new(8, 0), End = new(17, 0);

    private static string Time(DateTimeOffset t) => t.ToString("HH:mm");

    private static DayRibbonInput Input(DateTimeOffset now, IEnumerable<BreakLogEntry>? log = null, IEnumerable<HoldSpan>? holds = null,
        TimeSpan? move = null, TimeSpan? eyes = null, TimeSpan? water = null, bool working = true, bool anyOn = true,
        (NudgeKind, DateTimeOffset)? next = null) =>
        new(now, working, Start, End, (log ?? []).ToList(), (holds ?? []).ToList(),
            move ?? TimeSpan.FromMinutes(60), eyes ?? TimeSpan.FromMinutes(30), water, next, At(8).AddDays(1), anyOn);

    private static DayRibbon Eval(DayRibbonInput i) => DayRibbon.Evaluate(i, Time, k => k.ToString().ToLowerInvariant());

    [Fact]
    public void EmptyFirstDay_ShowsOnlyUpcomingBeads_AndNamesTheFirstBreak()
    {
        var r = Eval(Input(At(8, 5)));
        Assert.Equal(RibbonKind.EmptyDay, r.Kind);
        Assert.Equal(DayRibbon.EmptyDayKey, r.LineKey);
        Assert.Equal(["08:30"], r.LineArgs);
        Assert.All(r.Beads, b => Assert.Equal(BeadState.Upcoming, b.State));
        Assert.Equal(0, r.Done);
        Assert.True(r.Beads.Count >= 10);
        Assert.True(r.NowInside);
    }

    [Fact]
    public void FirstBreakBeforeWorkingHours_IsStillTheFirstUpcomingBead()
    {
        var r = Eval(Input(At(7, 15)));
        Assert.Equal(RibbonKind.EmptyDay, r.Kind);
        Assert.False(r.NowInside);
        Assert.Equal(0, r.NowPosition);
        Assert.Equal(["08:30"], r.LineArgs);
    }

    [Fact]
    public void MidDay_FillsDoneBeads_KeepsUpcomingHollow_AndNamesTheNextBreak()
    {
        var log = new[] { new BreakLogEntry(At(8, 31), NudgeKind.Eyes, BreakOutcome.Done), new BreakLogEntry(At(9, 2), NudgeKind.Stretch, BreakOutcome.Done) };
        var r = Eval(Input(At(9, 10), log));
        Assert.Equal(RibbonKind.MidDay, r.Kind);
        Assert.Equal(DayRibbon.MidDayKey, r.LineKey);
        Assert.Equal(["2", "eyes", "09:30"], r.LineArgs);
        Assert.Equal(2, r.Done);
        Assert.Equal(RibbonFamily.Eyes, r.Beads[0].Family);
        Assert.Equal(BeadState.Done, r.Beads[0].State);
        Assert.Equal(RibbonFamily.Move, r.Beads[1].Family);
        Assert.Equal(BeadState.Upcoming, r.Beads.First(b => b.At > At(9, 10)).State);
        Assert.InRange(r.NowPosition, 0.1, 0.2);
    }

    [Fact]
    public void SkippedBreak_IsDashed_AndTheLineCountsIt()
    {
        var log = new[] { new BreakLogEntry(At(9, 0), NudgeKind.Stretch, BreakOutcome.Skipped), new BreakLogEntry(At(9, 1), NudgeKind.Eyes, BreakOutcome.Done) };
        var r = Eval(Input(At(9, 20), log));
        Assert.Equal(1, r.Skipped);
        Assert.Contains(r.Beads, b => b.State == BeadState.Skipped && b.Family == RibbonFamily.Move);
        Assert.Equal(DayRibbon.MidDaySkippedKey, r.LineKey);
        Assert.Equal(["1", "1", "eyes", "09:30"], r.LineArgs);
    }

    [Fact]
    public void AllDone_NothingLeftAndNothingSkipped()
    {
        var log = new[] { new BreakLogEntry(At(15, 1), NudgeKind.Stretch, BreakOutcome.Done), new BreakLogEntry(At(15, 31), NudgeKind.Eyes, BreakOutcome.Done) };
        var r = Eval(Input(At(16, 40), log, move: TimeSpan.FromMinutes(480), eyes: TimeSpan.FromMinutes(480)));
        Assert.Equal(RibbonKind.AllDone, r.Kind);
        Assert.Equal(["2"], r.LineArgs);
        Assert.Equal(0, r.Upcoming);
    }

    [Fact]
    public void WrapUp_NothingLeft_ButOneWasSkipped()
    {
        var log = new[] { new BreakLogEntry(At(15, 1), NudgeKind.Stretch, BreakOutcome.Skipped), new BreakLogEntry(At(15, 31), NudgeKind.Eyes, BreakOutcome.Done) };
        var r = Eval(Input(At(16, 40), log, move: TimeSpan.FromMinutes(480), eyes: TimeSpan.FromMinutes(480)));
        Assert.Equal(RibbonKind.WrapUp, r.Kind);
        Assert.Equal(["1", "1"], r.LineArgs);
    }

    [Fact]
    public void NoneLeft_WhenTheIntervalsDoNotFitInTheRestOfTheDay()
    {
        var r = Eval(Input(At(16, 50), move: TimeSpan.FromMinutes(480), eyes: TimeSpan.FromMinutes(480)));
        Assert.Equal(RibbonKind.NoneLeft, r.Kind);
        Assert.Equal(DayRibbon.NoneLeftKey, r.LineKey);
        Assert.Empty(r.LineArgs);
    }

    [Fact]
    public void RunningHold_ShowsAHatchedSpan_AndTheLineNamesWhy()
    {
        var holds = new[]
        {
            new HoldSpan("call", "In a call", At(10, 5), At(10, 40), Active: false),
            new HoldSpan("manual", "Paused", At(13, 50), At(14, 30), Active: true),
        };
        var r = Eval(Input(At(14, 0), holds: holds));
        Assert.Equal(RibbonKind.Holding, r.Kind);
        Assert.Equal(DayRibbon.HoldingKey, r.LineKey);
        Assert.Equal(["Paused", "14:30"], r.LineArgs);
        Assert.Equal(2, r.Spans.Count);
        Assert.Equal("In a call", r.Spans[0].Reason);
        Assert.InRange(r.Spans[0].Position, 0.23, 0.25);
        Assert.True(r.Spans[1].Active);
    }

    [Fact]
    public void FinishedHold_IsStillDrawn_ButTheLineIsTheNormalOne()
    {
        var holds = new[] { new HoldSpan("call", "In a call", At(10, 5), At(10, 40)) };
        var log = new[] { new BreakLogEntry(At(9, 0), NudgeKind.Stretch, BreakOutcome.Done) };
        var r = Eval(Input(At(11, 0), log, holds));
        Assert.Equal(RibbonKind.MidDay, r.Kind);
        Assert.Single(r.Spans);
    }

    [Fact]
    public void SeveralHolds_NameTheFirst_AndCountTheRest()
    {
        var holds = new[] { new HoldSpan("call", "In a call", At(10, 0), At(11, 0), true), new HoldSpan("dnd", "Do not disturb", At(10, 30), At(12, 0), true) };
        var r = Eval(Input(At(10, 40), holds: holds));
        Assert.Equal("In a call (+1)", r.LineArgs[0]);
    }

    [Fact]
    public void HoldOutsideWorkingHours_IsClipped_AndAHoldEntirelyOutsideIsDropped()
    {
        var holds = new[] { new HoldSpan("manual", "Paused", At(6, 0), At(9, 0)), new HoldSpan("manual", "Paused", At(18, 0), At(19, 0)) };
        var r = Eval(Input(At(12, 0), holds: holds));
        Assert.Single(r.Spans);
        Assert.Equal(At(8), r.Spans[0].From);
        Assert.Equal(0, r.Spans[0].Position);
    }

    [Fact]
    public void AfterHours_ShowsWhatWasDone_AndNothingUpcoming()
    {
        var log = new[] { new BreakLogEntry(At(9, 0), NudgeKind.Stretch, BreakOutcome.Done), new BreakLogEntry(At(10, 0), NudgeKind.Stretch, BreakOutcome.Skipped) };
        var r = Eval(Input(At(18, 0), log));
        Assert.Equal(RibbonKind.AfterHours, r.Kind);
        Assert.Equal(["1", "2"], r.LineArgs);
        Assert.Equal(0, r.Upcoming);
        Assert.Equal(1, r.NowPosition);
        Assert.False(r.NowInside);
    }

    [Fact]
    public void AfterHours_WithNothingLogged_SaysSo()
    {
        var r = Eval(Input(At(18, 0)));
        Assert.Equal(DayRibbon.AfterHoursNoneKey, r.LineKey);
    }

    [Fact]
    public void RestDay_HasNoBeads_AndNamesTheNextWorkingStart()
    {
        var r = DayRibbon.Evaluate(Input(At(12, 0), working: false), Time);
        Assert.Equal(RibbonKind.RestDay, r.Kind);
        Assert.Empty(r.Beads);
        Assert.Contains("08:00", r.LineArgs[0]);
    }

    [Fact]
    public void AllRemindersOff_HasNoBeads()
    {
        var r = Eval(Input(At(12, 0), anyOn: false));
        Assert.Equal(RibbonKind.AllOff, r.Kind);
        Assert.Empty(r.Beads);
        Assert.Empty(r.LineArgs);
    }

    [Fact]
    public void TheSchedulersNextBreak_WinsOverTheGrid()
    {
        // A snooze moved the next stretch off the hour: 09:20, not 10:00.
        var r = Eval(Input(At(9, 10), eyes: TimeSpan.FromMinutes(480), next: (NudgeKind.Stretch, At(9, 20))));
        var move = r.Beads.Where(b => b.Family == RibbonFamily.Move && b.State == BeadState.Upcoming).ToList();
        Assert.Equal(At(9, 20), move[0].At);
        Assert.DoesNotContain(move, b => b.At < At(9, 20));
    }

    [Fact]
    public void WaterBeads_OnlyWhenWaterHasItsOwnInterval()
    {
        Assert.DoesNotContain(Eval(Input(At(8, 5))).Beads, b => b.Family == RibbonFamily.Water);
        Assert.Contains(Eval(Input(At(8, 5), water: TimeSpan.FromMinutes(60))).Beads, b => b.Family == RibbonFamily.Water);
    }

    [Fact]
    public void WalkCountsAsMove_AndBeadsAreOrderedByTime()
    {
        var log = new[] { new BreakLogEntry(At(10, 0), NudgeKind.Walk, BreakOutcome.Done), new BreakLogEntry(At(9, 0), NudgeKind.Eyes, BreakOutcome.Done) };
        var r = Eval(Input(At(10, 5), log));
        Assert.Equal(RibbonFamily.Eyes, r.Beads[0].Family);
        Assert.Equal(RibbonFamily.Move, r.Beads[1].Family);
        Assert.Equal(NudgeKind.Walk, r.Beads[1].Kind);
        Assert.True(r.Beads.Zip(r.Beads.Skip(1)).All(p => p.First.At <= p.Second.At));
    }

    [Fact]
    public void EveryKind_HasItsOwnLineKey()
    {
        var long8h = TimeSpan.FromMinutes(480);
        var keys = new[]
        {
            Eval(Input(At(12), anyOn: false)).LineKey, Eval(Input(At(12), working: false)).LineKey, Eval(Input(At(18))).LineKey,
            Eval(Input(At(18), [new BreakLogEntry(At(9), NudgeKind.Stretch, BreakOutcome.Done)])).LineKey,
            Eval(Input(At(12), holds: [new HoldSpan("call", "In a call", At(11), At(13), true)])).LineKey,
            Eval(Input(At(8, 5))).LineKey,
            Eval(Input(At(16, 40), [new BreakLogEntry(At(15), NudgeKind.Stretch, BreakOutcome.Done)], move: long8h, eyes: long8h)).LineKey,
            Eval(Input(At(16, 40), [new BreakLogEntry(At(15), NudgeKind.Stretch, BreakOutcome.Skipped)], move: long8h, eyes: long8h)).LineKey,
            Eval(Input(At(16, 50), move: long8h, eyes: long8h)).LineKey,
            Eval(Input(At(12), [new BreakLogEntry(At(9), NudgeKind.Stretch, BreakOutcome.Done)])).LineKey,
            Eval(Input(At(12), [new BreakLogEntry(At(9), NudgeKind.Stretch, BreakOutcome.Skipped)])).LineKey,
        };
        Assert.Equal(keys.Length, keys.Distinct().Count());
    }
}

// The scheduler keeps what the ribbon draws: every answered break and every hold.
public class DayLogTests
{
    private static readonly DateTimeOffset Start = new(2026, 11, 11, 9, 0, 0, TimeSpan.Zero);

    private static (NudgeScheduler s, FakeTime t) Make(DeskPalState? state = null, DeskPalSettings? settings = null)
    {
        var t = new FakeTime(Start);
        return (new NudgeScheduler(t, settings ?? new DeskPalSettings(), state), t);
    }

    private static void Run(NudgeScheduler s, FakeTime t, int minutes)
    {
        for (var i = 0; i < minutes; i++) { t.Advance(TimeSpan.FromMinutes(1)); s.Tick(); }
    }

    [Fact]
    public void AnEyeCue_IsLoggedAsDone_AtItsTime()
    {
        var (s, t) = Make();
        Run(s, t, 20);
        var e = Assert.Single(s.BreakLog);
        Assert.Equal((NudgeKind.Eyes, BreakOutcome.Done, Start.AddMinutes(20)), (e.Kind, e.Outcome, e.At));
    }

    [Fact]
    public void DoneAndSkipped_AreLogged_WaterRidingAlongIsNotABeadOfItsOwn()
    {
        var (s, t) = Make();
        Run(s, t, 30);
        Assert.True(s.Execute(new DoneCommand()));
        Run(s, t, 30);
        Assert.NotNull(s.Current);
        Assert.True(s.Execute(new SkipCommand()));
        var moves = s.BreakLog.Where(e => e.Kind is NudgeKind.Stretch or NudgeKind.Walk).ToList();
        Assert.Equal([BreakOutcome.Done, BreakOutcome.Skipped], moves.Select(m => m.Outcome));
        Assert.DoesNotContain(s.BreakLog, e => e.Kind == NudgeKind.Water);
    }

    [Fact]
    public void ATestNudge_IsNotLogged()
    {
        var (s, _) = Make();
        s.Execute(new TestNudgeCommand());
        s.Execute(new DoneCommand());
        Assert.Empty(s.BreakLog);
    }

    [Fact]
    public void HoldSpans_RunningThenFinished_WithTheirReason()
    {
        var (s, t) = Make();
        s.Execute(new PauseCommand(Minutes: 30));
        t.Advance(TimeSpan.FromMinutes(10));
        var running = Assert.Single(s.HoldSpansToday);
        Assert.True(running.Active);
        Assert.Equal(Start, running.From);
        s.Execute(new ResumeCommand());
        var done = Assert.Single(s.HoldSpansToday);
        Assert.False(done.Active);
        Assert.Equal(Start.AddMinutes(10), done.Until);
    }

    [Fact]
    public void TheLog_SurvivesARestartOfTheSameDay_AndClearsOnANewDay()
    {
        var (s, t) = Make();
        Run(s, t, 20);
        s.Execute(new PauseCommand(Minutes: 5));
        var state = s.Snapshot();
        var again = new NudgeScheduler(new FakeTime(Start.AddMinutes(21)), new DeskPalSettings(), state);
        Assert.Single(again.BreakLog);
        var tomorrow = new NudgeScheduler(new FakeTime(Start.AddDays(1)), new DeskPalSettings(), state);
        Assert.Empty(tomorrow.BreakLog);
        Assert.Empty(tomorrow.HoldSpansToday.Where(h => !h.Active));
    }

    [Fact]
    public void AFileFromBeforeTheLogExisted_LoadsEmpty()
    {
        var state = new DeskPalState { BreakLog = null!, HoldSpans = null!, HoldStarts = null! };
        var (s, _) = Make(state);
        Assert.Empty(s.BreakLog);
    }
}

public class DeskSceneTests
{
    [Theory]
    [InlineData(0, SkyPhase.Night)]
    [InlineData(5, SkyPhase.Night)]
    [InlineData(6, SkyPhase.Day)]
    [InlineData(14, SkyPhase.Day)]
    [InlineData(16, SkyPhase.Day)]
    [InlineData(17, SkyPhase.Evening)]
    [InlineData(19, SkyPhase.Evening)]
    [InlineData(20, SkyPhase.Night)]
    [InlineData(23, SkyPhase.Night)]
    public void TheWindow_ShowsTheSunOrTheMoonByTheHour(int hour, SkyPhase expected) => Assert.Equal(expected, DeskScene.Phase(hour));

    [Fact]
    public void TheClockHands_PointAtTheTime()
    {
        Assert.Equal((90.0, 0.0), DeskScene.ClockAngles(new TimeOnly(3, 0)));
        Assert.Equal((15.0, 180.0), DeskScene.ClockAngles(new TimeOnly(12, 30)));
        Assert.Equal((60.0, 0.0), DeskScene.ClockAngles(new TimeOnly(14, 0)));
    }
}
