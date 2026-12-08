using System.Text.Json;
using DeskPal.Core;
using Xunit;

namespace DeskPal.Core.Tests;

public sealed class WeeklyTrendsTests
{
    private static readonly DateOnly RefDay = new(2026, 12, 7); // Monday

    private static DayRecord Record(
        DateOnly date,
        int stretches = 4, int goalStretches = 4,
        int eyes = 4, int goalEyes = 4,
        int walks = 1, int goalWalks = 1,
        int waterMl = 2000, int goalWaterMl = 2000,
        bool relaxed = false) => new()
    {
        Date = date,
        Stretches = stretches, GoalStretches = goalStretches,
        EyeBreaks = eyes, GoalEyes = goalEyes,
        Walks = walks, GoalWalks = goalWalks,
        WaterMl = waterMl, GoalWaterMl = goalWaterMl,
        Relaxed = relaxed,
    };

    [Fact]
    public void BuildWeeklyTrends_EmptyHistoryAndNullToday_ReturnsSafeEmptyState()
    {
        var trends = StreakMath.BuildWeeklyTrends(null, null, RefDay);

        Assert.False(trends.HasData);
        Assert.Equal(RefDay.AddDays(-6), trends.WindowStart);
        Assert.Equal(RefDay, trends.WindowEnd);
        Assert.Equal(7, trends.Days.Count);
        Assert.All(trends.Days, d =>
        {
            Assert.False(d.HasRecord);
            Assert.Equal(0, d.ComplianceScore);
            Assert.False(d.GoalMet);
        });
        Assert.Equal(0, trends.RecordedDays);
        Assert.Equal(0, trends.AverageScore);
        Assert.Null(trends.PreviousAverageScore);
        Assert.Null(trends.WeekOverWeekDelta);
        Assert.Null(trends.BestDay);
        Assert.Equal(0, trends.CompliantDays);
        Assert.Equal(0, trends.ConsecutiveCompliantDays);
        Assert.Equal(new TrendBreakdown(0, 0, 0), trends.Posture);
        Assert.Equal(new TrendBreakdown(0, 0, 0), trends.Eyes);
        Assert.Equal(new TrendBreakdown(0, 0, 0), trends.Walks);
        Assert.Equal(new TrendBreakdown(0, 0, 0), trends.Hydration);
    }

    [Fact]
    public void BuildWeeklyTrends_UnarchivedZeroToday_StaysEmptyUntilActivityLogged()
    {
        var emptyToday = Record(RefDay, stretches: 0, eyes: 0, walks: 0, waterMl: 0);
        var empty = StreakMath.BuildWeeklyTrends([], emptyToday, RefDay);
        Assert.False(empty.HasData);
        Assert.Equal(0, empty.RecordedDays);

        var withWater = Record(RefDay, stretches: 0, eyes: 0, walks: 0, waterMl: 250);
        var active = StreakMath.BuildWeeklyTrends([], withWater, RefDay);
        Assert.True(active.HasData);
        Assert.Equal(1, active.RecordedDays);
        Assert.True(active.Days[6].HasRecord);
        Assert.Equal(250, active.Hydration.Done);
    }

    [Fact]
    public void BuildWeeklyTrends_DefaultReferenceDate_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => StreakMath.BuildWeeklyTrends([], null, default));
    }

    [Fact]
    public void BuildWeeklyTrends_SparseDays_OrdersChronologicallyAndAveragesRecordedDaysOnly()
    {
        var dMinus5 = Record(RefDay.AddDays(-5), stretches: 4, goalStretches: 4, eyes: 4, goalEyes: 4, walks: 1, goalWalks: 1); // 100
        var dMinus2 = Record(RefDay.AddDays(-2), stretches: 2, goalStretches: 4, eyes: 2, goalEyes: 4, walks: 0, goalWalks: 1); // (0.5+0.5+0)/3 = 33
        var futureIgnored = Record(RefDay.AddDays(1), stretches: 4, eyes: 4, walks: 1);

        var trends = StreakMath.BuildWeeklyTrends([dMinus2, dMinus5, futureIgnored], null, RefDay);

        Assert.True(trends.HasData);
        Assert.Equal(2, trends.RecordedDays);
        Assert.Equal(66, trends.AverageScore); // Math.Round((100+33)/2.0) = 66 (ToEven)
        Assert.Equal(RefDay.AddDays(-6), trends.Days[0].Date);
        Assert.False(trends.Days[0].HasRecord);
        Assert.True(trends.Days[1].HasRecord);
        Assert.Equal(100, trends.Days[1].ComplianceScore);
        Assert.False(trends.Days[2].HasRecord);
        Assert.True(trends.Days[4].HasRecord);
        Assert.Equal(33, trends.Days[4].ComplianceScore);
        Assert.Equal(dMinus5.Date, trends.BestDay!.Date);
        Assert.Equal(1, trends.CompliantDays);
    }

    [Fact]
    public void BuildWeeklyTrends_WeekOverWeekDelta_ComputesPositiveNegativeAndZeroAndIgnoresOlderRecords()
    {
        var tooOld = Record(RefDay.AddDays(-14), stretches: 0, eyes: 0, walks: 0); // excluded
        var prev1 = Record(RefDay.AddDays(-10), stretches: 2, goalStretches: 4, eyes: 2, goalEyes: 4, walks: 0, goalWalks: 0); // 50%
        var cur1 = Record(RefDay.AddDays(-1), stretches: 4, goalStretches: 4, eyes: 4, goalEyes: 4, walks: 0, goalWalks: 0); // 100%

        var up = StreakMath.BuildWeeklyTrends([tooOld, prev1, cur1], null, RefDay);
        Assert.Equal(50, up.PreviousAverageScore);
        Assert.Equal(100, up.AverageScore);
        Assert.Equal(50, up.WeekOverWeekDelta);

        var curLow = Record(RefDay.AddDays(-1), stretches: 0, goalStretches: 4, eyes: 0, goalEyes: 4, walks: 0, goalWalks: 0); // 0%
        var down = StreakMath.BuildWeeklyTrends([prev1, curLow], null, RefDay);
        Assert.Equal(-50, down.WeekOverWeekDelta);

        var curSame = Record(RefDay.AddDays(-1), stretches: 2, goalStretches: 4, eyes: 2, goalEyes: 4, walks: 0, goalWalks: 0); // 50%
        var flat = StreakMath.BuildWeeklyTrends([prev1, curSame], null, RefDay);
        Assert.Equal(0, flat.WeekOverWeekDelta);
    }

    [Fact]
    public void BuildWeeklyTrends_BestDayTie_PicksMostRecentDate()
    {
        var older = Record(RefDay.AddDays(-4));
        var newer = Record(RefDay.AddDays(-1));
        var trends = StreakMath.BuildWeeklyTrends([older, newer], null, RefDay);

        Assert.NotNull(trends.BestDay);
        Assert.Equal(newer.Date, trends.BestDay!.Date);
    }

    [Fact]
    public void BuildWeeklyTrends_ConsecutiveCompliantDays_RespectsRelaxedDaysAndYearBoundary()
    {
        var dec29 = new DateOnly(2026, 12, 29);
        var jan02 = new DateOnly(2027, 1, 2);
        var past = new[]
        {
            Record(dec29), // met
            Record(dec29.AddDays(1)), // met
            Record(dec29.AddDays(2), stretches: 0, eyes: 0, walks: 0, relaxed: true), // relaxed miss skipped
            Record(dec29.AddDays(3)), // met
        };
        var todayUnmet = Record(jan02, stretches: 1, eyes: 0, walks: 0); // today unmet never breaks streak

        var trends = StreakMath.BuildWeeklyTrends(past, todayUnmet, jan02);

        Assert.Equal(3, trends.CompliantDays);
        Assert.Equal(3, trends.ConsecutiveCompliantDays);
        Assert.Equal(new DateOnly(2026, 12, 27), trends.WindowStart);
        Assert.Equal(jan02, trends.WindowEnd);
    }

    [Fact]
    public void BuildWeeklyTrends_Breakdowns_ClampDailyRatioAndHandleLegacyZeroWaterGoal()
    {
        var legacyDay = new DayRecord
        {
            Date = RefDay.AddDays(-2),
            Stretches = 8, GoalStretches = 4, // 200% clamped to 100%
            EyeBreaks = 2, GoalEyes = 4, // 50%
            Walks = 1, GoalWalks = 1, // 100%
            WaterMl = 0, GoalWaterMl = 0, // legacy record without water goal
        };
        var today = Record(RefDay, stretches: 2, goalStretches: 4, eyes: 4, goalEyes: 4, walks: 0, goalWalks: 1, waterMl: 1000, goalWaterMl: 2000);

        var trends = StreakMath.BuildWeeklyTrends([legacyDay], today, RefDay);

        Assert.Equal(10, trends.Posture.Done);
        Assert.Equal(8, trends.Posture.Goal);
        Assert.Equal(75, trends.Posture.CompliancePercent); // avg(1.0, 0.5) = 75%

        Assert.Equal(6, trends.Eyes.Done);
        Assert.Equal(8, trends.Eyes.Goal);
        Assert.Equal(75, trends.Eyes.CompliancePercent); // avg(0.5, 1.0) = 75%

        Assert.Equal(1, trends.Walks.Done);
        Assert.Equal(2, trends.Walks.Goal);
        Assert.Equal(50, trends.Walks.CompliancePercent);

        Assert.Equal(1000, trends.Hydration.Done);
        Assert.Equal(2000, trends.Hydration.Goal);
        Assert.Equal(50, trends.Hydration.CompliancePercent);
    }

    [Fact]
    public void BuildWeeklyTrends_AcrossDstBoundary_UsesExactCalendarDates()
    {
        var dstEnd = new DateOnly(2026, 3, 30); // day after EU spring-forward (2026-03-29)
        var past = Enumerable.Range(0, 7).Select(i => Record(dstEnd.AddDays(-6 + i))).ToList();
        var trends = StreakMath.BuildWeeklyTrends(past, null, dstEnd);

        Assert.Equal(7, trends.RecordedDays);
        Assert.Equal(7, trends.CompliantDays);
        Assert.Equal(7, trends.ConsecutiveCompliantDays);
        Assert.Equal(100, trends.AverageScore);
    }

    [Fact]
    public void Scheduler_WeeklyTrends_TracksTodayAndArchivesWaterAcrossMidnight()
    {
        var time = new FakeTime(new DateTimeOffset(2026, 12, 7, 10, 0, 0, TimeSpan.Zero));
        var settings = new DeskPalSettings
        {
            WorkingHours = new WorkingHours { Start = new TimeOnly(9, 0), End = new TimeOnly(11, 0) },
            Water = WaterMode.WithBreaks,
            WaterGoalMl = 2000,
        };
        var scheduler = new NudgeScheduler(time, settings);

        Assert.False(scheduler.WeeklyTrends().HasData);

        scheduler.Execute(new BreakNowCommand(NudgeKind.Stretch));
        scheduler.Execute(new DoneCommand());
        scheduler.Execute(new BreakNowCommand(NudgeKind.Eyes));
        scheduler.Execute(new DoneCommand());
        scheduler.LogWater(500);

        var todayTrends = scheduler.WeeklyTrends();
        Assert.True(todayTrends.HasData);
        Assert.Equal(1, todayTrends.Posture.Done);
        Assert.Equal(1, todayTrends.Eyes.Done);
        Assert.Equal(500, todayTrends.Hydration.Done);
        Assert.Equal(2000, todayTrends.Hydration.Goal);

        // Advance past midnight: Dec 7 is archived with its hydration data intact.
        time.Advance(TimeSpan.FromDays(1));
        var nextDayTrends = scheduler.WeeklyTrends();
        Assert.True(nextDayTrends.HasData);
        Assert.Equal(1, nextDayTrends.RecordedDays);
        Assert.Equal(new DateOnly(2026, 12, 7), nextDayTrends.Days[5].Date);
        Assert.True(nextDayTrends.Days[5].HasRecord);
        Assert.Equal(500, nextDayTrends.Days[5].WaterMl);
        Assert.False(nextDayTrends.Days[6].HasRecord);

        var json = JsonSerializer.Serialize(scheduler.Snapshot());
        var reloaded = JsonSerializer.Deserialize<DeskPalState>(json)!;
        var archived = Assert.Single(reloaded.Streaks.History);
        Assert.Equal(500, archived.WaterMl);
        Assert.Equal(2000, archived.GoalWaterMl);
    }

    [Fact]
    public void Scheduler_WaterOff_LeavesGoalWaterZero()
    {
        var time = new FakeTime(new DateTimeOffset(2026, 12, 7, 10, 0, 0, TimeSpan.Zero));
        var settings = new DeskPalSettings { Water = WaterMode.Off };
        var scheduler = new NudgeScheduler(time, settings);

        scheduler.LogWater(250);
        var trends = scheduler.WeeklyTrends();
        Assert.True(trends.HasData);
        Assert.Equal(250, trends.Hydration.Done);
        Assert.Equal(0, trends.Hydration.Goal);
        Assert.Equal(0, trends.Hydration.CompliancePercent);
    }
}
