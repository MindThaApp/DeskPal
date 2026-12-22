namespace DeskPal.Core;

public enum StreakGoal { Stretch = 0, Eyes = 1, Walk = 2, All = 3 }

// One finished (or in-progress) day: what was done, what the goals were, and whether the day was "relaxed".
// A relaxed day (outside the working days, or paused by the user) can add to a streak when its goal was met,
// but never breaks one.
public sealed class DayRecord
{
    public DateOnly Date { get; set; }
    public int Stretches { get; set; }
    public int EyeBreaks { get; set; }
    public int Walks { get; set; }
    public int GoalStretches { get; set; }
    public int GoalEyes { get; set; }
    public int GoalWalks { get; set; }
    public int WaterMl { get; set; }
    public int GoalWaterMl { get; set; }
    public bool Relaxed { get; set; }

    // Fields this build does not know, kept when the state is saved.
    [System.Text.Json.Serialization.JsonExtensionData]
    public Dictionary<string, System.Text.Json.JsonElement>? Extra { get; set; }

    public int Done(StreakGoal g) => g switch { StreakGoal.Stretch => Stretches, StreakGoal.Eyes => EyeBreaks, _ => Walks };
    public int Goal(StreakGoal g) => g switch { StreakGoal.Stretch => GoalStretches, StreakGoal.Eyes => GoalEyes, _ => GoalWalks };

    internal bool HasActivity => Stretches > 0 || EyeBreaks > 0 || Walks > 0 || WaterMl > 0;

    // True when the goal exists and was reached; for All, every goal that exists was reached (and at least one exists).
    public bool Met(StreakGoal g)
    {
        if (g != StreakGoal.All) return Goal(g) > 0 && Done(g) >= Goal(g);
        var any = false;
        foreach (var k in Kinds)
        {
            if (Goal(k) <= 0) continue;
            any = true;
            if (Done(k) < Goal(k)) return false;
        }
        return any;
    }

    // No goal at all means the day says nothing about this streak.
    public bool Applies(StreakGoal g) => g != StreakGoal.All ? Goal(g) > 0 : Kinds.Any(k => Goal(k) > 0);

    internal static readonly StreakGoal[] Kinds = [StreakGoal.Stretch, StreakGoal.Eyes, StreakGoal.Walk];
}

public sealed record StreakInfo(int Current, int Best, bool IsNewBest);

public sealed record StreakSummary(StreakInfo Stretch, StreakInfo Eyes, StreakInfo Walk, StreakInfo All)
{
    public StreakInfo For(StreakGoal g) => g switch { StreakGoal.Stretch => Stretch, StreakGoal.Eyes => Eyes, StreakGoal.Walk => Walk, _ => All };
    public bool AnyNewBest => Stretch.IsNewBest || Eyes.IsNewBest || Walk.IsNewBest || All.IsNewBest;
}

public sealed record WeekRecap(
    DateOnly WeekStart, int Stretches, int EyeBreaks, int Walks,
    int StretchDays, int EyeDays, int WalkDays, int AllDays, int BestStreak)
{
    public int Done(StreakGoal g) => g switch { StreakGoal.Stretch => Stretches, StreakGoal.Eyes => EyeBreaks, _ => Walks };
    public int GoalDays(StreakGoal g) => g switch { StreakGoal.Stretch => StretchDays, StreakGoal.Eyes => EyeDays, _ => WalkDays };
}

public sealed record DailyTrendPoint(
    DateOnly Date,
    int ComplianceScore,
    int Stretches,
    int EyeBreaks,
    int Walks,
    int WaterMl,
    int GoalStretches,
    int GoalEyes,
    int GoalWalks,
    int GoalWaterMl,
    bool HasRecord,
    bool GoalMet,
    bool Relaxed);

public sealed record TrendBreakdown(int Done, int Goal, int CompliancePercent);

public sealed record WeeklyTrends(
    DateOnly WindowStart,
    DateOnly WindowEnd,
    IReadOnlyList<DailyTrendPoint> Days,
    int RecordedDays,
    int AverageScore,
    int? PreviousAverageScore,
    int? WeekOverWeekDelta,
    DailyTrendPoint? BestDay,
    int CompliantDays,
    int ConsecutiveCompliantDays,
    TrendBreakdown Posture,
    TrendBreakdown Eyes,
    TrendBreakdown Walks,
    TrendBreakdown Hydration)
{
    public bool HasData => RecordedDays > 0;
}

// Pure streak and recap arithmetic over calendar dates (DateOnly only, so DST and time zones cannot shift a day).
public static class StreakMath
{
    // Run of met days ending at the last counted day. Days with no record (app not running) are skipped, as are
    // relaxed days that missed the goal and days without that goal. An unmet today never breaks the run.
    public static (int Current, int Best) Compute(IEnumerable<DayRecord> past, DayRecord? today, StreakGoal g)
    {
        int run = 0, best = 0;
        foreach (var d in Ordered(past, today))
        {
            var isToday = today is not null && d.Date == today.Date;
            if (!d.Applies(g)) continue;
            if (d.Met(g)) { run++; if (run > best) best = run; }
            else if (!d.Relaxed && !isToday) run = 0;
        }
        return (run, best);
    }

    public static DateOnly WeekStart(DateOnly day, DayOfWeek first)
    {
        var back = ((int)day.DayOfWeek - (int)first + 7) % 7;
        return day.AddDays(-back);
    }

    // Totals of the week before the one that contains `today`; null when no day of it was recorded.
    public static WeekRecap? BuildRecap(IEnumerable<DayRecord> past, DateOnly today, DayOfWeek first)
    {
        var thisWeek = WeekStart(today, first);
        var start = thisWeek.AddDays(-7);
        var days = Ordered(past, null).Where(d => d.Date >= start && d.Date < thisWeek).ToList();
        if (days.Count == 0) return null;
        var before = Ordered(past, null).Where(d => d.Date < thisWeek).ToList();
        var best = Compute(before, null, StreakGoal.All).Best;
        return new WeekRecap(start,
            days.Sum(d => d.Stretches), days.Sum(d => d.EyeBreaks), days.Sum(d => d.Walks),
            days.Count(d => d.Met(StreakGoal.Stretch)), days.Count(d => d.Met(StreakGoal.Eyes)),
            days.Count(d => d.Met(StreakGoal.Walk)), days.Count(d => d.Met(StreakGoal.All)), best);
    }

    /// <summary>
    /// Computes a 0–100 daily wellness compliance score across all configured goals on <paramref name="day"/>.
    /// </summary>
    public static int DailyComplianceScore(DayRecord? day)
    {
        if (day is null) return 0;
        double totalRatio = 0;
        int activeGoals = 0;
        foreach (var kind in DayRecord.Kinds)
        {
            var goal = day.Goal(kind);
            if (goal <= 0) continue;
            activeGoals++;
            totalRatio += Math.Clamp(day.Done(kind) / (double)goal, 0.0, 1.0);
        }

        return activeGoals == 0 ? 0 : (int)Math.Round((totalRatio / activeGoals) * 100.0);
    }

    /// <summary>
    /// Builds a rolling 7-day wellness trends summary ending on <paramref name="referenceDate"/>,
    /// including daily compliance scores, week-over-week average delta, best day, consecutive compliant days,
    /// and category breakdowns for posture (stretches), eyes, walks, and hydration.
    /// </summary>
    public static WeeklyTrends BuildWeeklyTrends(IEnumerable<DayRecord>? past, DayRecord? today, DateOnly referenceDate)
    {
        if (referenceDate == default)
            throw new ArgumentOutOfRangeException(nameof(referenceDate), "Reference date must be specified.");

        var windowStart = referenceDate.AddDays(-6);
        var prevStart = referenceDate.AddDays(-13);
        var prevEnd = referenceDate.AddDays(-7);

        var byDate = new Dictionary<DateOnly, DayRecord>();
        if (past is not null)
        {
            foreach (var d in past)
                if (d is not null && d.Date != default) byDate[d.Date] = d;
        }

        // An unarchived today with zero logged activity leaves an empty-history state untouched until the user logs a break or water.
        var includeToday = today is not null && today.Date != default && (today.HasActivity || byDate.ContainsKey(today.Date));
        if (includeToday)
            byDate[today!.Date] = today;

        var days = new List<DailyTrendPoint>(7);
        var windowRecords = new List<DayRecord>(7);
        for (var i = 0; i < 7; i++)
        {
            var date = windowStart.AddDays(i);
            if (byDate.TryGetValue(date, out var rec))
            {
                windowRecords.Add(rec);
                days.Add(new DailyTrendPoint(
                    date,
                    DailyComplianceScore(rec),
                    rec.Stretches,
                    rec.EyeBreaks,
                    rec.Walks,
                    rec.WaterMl,
                    rec.GoalStretches,
                    rec.GoalEyes,
                    rec.GoalWalks,
                    rec.GoalWaterMl,
                    HasRecord: true,
                    GoalMet: rec.Met(StreakGoal.All),
                    Relaxed: rec.Relaxed));
            }
            else
            {
                days.Add(new DailyTrendPoint(date, 0, 0, 0, 0, 0, 0, 0, 0, 0, HasRecord: false, GoalMet: false, Relaxed: false));
            }
        }

        var recordedDays = windowRecords.Count;
        var avgScore = recordedDays == 0
            ? 0
            : (int)Math.Round(days.Where(d => d.HasRecord).Average(d => d.ComplianceScore));

        var prevRecords = byDate.Values.Where(d => d.Date >= prevStart && d.Date <= prevEnd).ToList();
        int? prevAvg = prevRecords.Count == 0
            ? null
            : (int)Math.Round(prevRecords.Average(DailyComplianceScore));
        int? delta = prevAvg.HasValue && recordedDays > 0 ? avgScore - prevAvg.Value : null;

        DailyTrendPoint? bestDay = null;
        foreach (var point in days)
        {
            if (!point.HasRecord) continue;
            if (bestDay is null
                || point.ComplianceScore > bestDay.ComplianceScore
                || (point.ComplianceScore == bestDay.ComplianceScore && point.Date > bestDay.Date))
            {
                bestDay = point;
            }
        }

        var compliantDays = days.Count(d => d.HasRecord && d.GoalMet);
        var consecutive = Compute(
            byDate.Values.Where(d => d.Date <= referenceDate && (today is null || d.Date != today.Date)),
            today is not null && today.Date <= referenceDate ? today : null,
            StreakGoal.All).Current;

        return new WeeklyTrends(
            windowStart,
            referenceDate,
            days,
            recordedDays,
            avgScore,
            prevAvg,
            delta,
            bestDay,
            compliantDays,
            consecutive,
            SummarizeBreakdown(windowRecords, r => r.Stretches, r => r.GoalStretches),
            SummarizeBreakdown(windowRecords, r => r.EyeBreaks, r => r.GoalEyes),
            SummarizeBreakdown(windowRecords, r => r.Walks, r => r.GoalWalks),
            SummarizeBreakdown(windowRecords, r => r.WaterMl, r => r.GoalWaterMl));
    }

    private static TrendBreakdown SummarizeBreakdown(
        IReadOnlyList<DayRecord> records, Func<DayRecord, int> doneSelector, Func<DayRecord, int> goalSelector)
    {
        if (records.Count == 0) return new TrendBreakdown(0, 0, 0);
        int totalDone = 0, totalGoal = 0, goalDays = 0;
        double ratioSum = 0;
        foreach (var r in records)
        {
            var done = Math.Max(0, doneSelector(r));
            var goal = Math.Max(0, goalSelector(r));
            totalDone += done;
            totalGoal += goal;
            if (goal > 0)
            {
                goalDays++;
                ratioSum += Math.Clamp(done / (double)goal, 0.0, 1.0);
            }
        }
        var pct = goalDays == 0 ? 0 : (int)Math.Round((ratioSum / goalDays) * 100.0);
        return new TrendBreakdown(totalDone, totalGoal, pct);
    }

    private static List<DayRecord> Ordered(IEnumerable<DayRecord> past, DayRecord? today)
    {
        var byDate = new Dictionary<DateOnly, DayRecord>();
        foreach (var d in past) if (d is not null && d.Date != default) byDate[d.Date] = d;
        if (today is not null) byDate[today.Date] = today;
        var list = byDate.Values.ToList();
        list.Sort((a, b) => a.Date.CompareTo(b.Date));
        return list;
    }
}

// What is kept in state.json for streaks and the weekly recap. Additive: files from before this existed load empty.
public sealed class StreakBook
{
    public const int MaxDays = 800;

    public List<DayRecord> History { get; set; } = [];
    // Best streaks seen so far (indexed by StreakGoal) and the best already celebrated.
    public int[] Bests { get; set; } = new int[4];
    public int[] Celebrated { get; set; } = new int[4];
    // The day the user last paused by hand; that day never breaks a streak.
    public DateOnly PausedDate { get; set; }
    // The week (its first day) whose "last week" recap was already shown.
    public DateOnly RecapShownWeek { get; set; }
    // Fields this build does not know, kept when the state is saved.
    [System.Text.Json.Serialization.JsonExtensionData]
    public Dictionary<string, System.Text.Json.JsonElement>? Extra { get; set; }

    public void Normalize()
    {
        History ??= [];
        if (Bests is null || Bests.Length != 4) Bests = Resize(Bests);
        if (Celebrated is null || Celebrated.Length != 4) Celebrated = Resize(Celebrated);
    }

    private static int[] Resize(int[]? src)
    {
        var a = new int[4];
        if (src is not null) Array.Copy(src, a, Math.Min(4, src.Length));
        return a;
    }

    public void Archive(DayRecord day)
    {
        if (day.Date == default || History.Any(d => d.Date == day.Date)) return;
        History.Add(day);
        History.Sort((a, b) => a.Date.CompareTo(b.Date));
        // Bests are kept separately, so only very old days drop out of the list.
        if (History.Count > MaxDays) History.RemoveRange(0, History.Count - MaxDays);
    }

    public StreakSummary Summarize(DayRecord today)
    {
        StreakInfo Info(StreakGoal g)
        {
            var (cur, best) = StreakMath.Compute(History, today, g);
            var i = (int)g;
            if (best > Bests[i]) Bests[i] = best;
            var isNew = cur >= 3 && cur == Bests[i] && Bests[i] > Celebrated[i];
            return new StreakInfo(cur, Bests[i], isNew);
        }
        return new StreakSummary(Info(StreakGoal.Stretch), Info(StreakGoal.Eyes), Info(StreakGoal.Walk), Info(StreakGoal.All));
    }

    public void AcknowledgeBests()
    {
        for (var i = 0; i < 4; i++) Celebrated[i] = Math.Max(Celebrated[i], Bests[i]);
    }

    public bool RecapDue(DateOnly today, DayOfWeek first) =>
        RecapShownWeek != StreakMath.WeekStart(today, first) && StreakMath.BuildRecap(History, today, first) is not null;

    public void MarkRecapShown(DateOnly today, DayOfWeek first) => RecapShownWeek = StreakMath.WeekStart(today, first);
}
