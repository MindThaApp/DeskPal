using DeskPal.Core;
using Xunit;

namespace DeskPal.Core.Tests;

public class StreakBookDepthTests
{
    private static readonly DateOnly Mon = new(2026, 11, 2); // a Monday

    private static DayRecord Day(int offset, bool met = true, bool relaxed = false) => new()
    {
        Date = Mon.AddDays(offset),
        Stretches = met ? 1 : 0, EyeBreaks = met ? 1 : 0, Walks = met ? 1 : 0,
        GoalStretches = 1, GoalEyes = 1, GoalWalks = 1,
        Relaxed = relaxed,
    };

    public static IEnumerable<object[]> EveryDayAndFirstDay()
    {
        for (var first = 0; first < 7; first++)
            for (var dow = 0; dow < 7; dow++)
                yield return [(DayOfWeek)first, (DayOfWeek)dow];
    }

    // ---- WeekStart ----

    [Theory]
    [MemberData(nameof(EveryDayAndFirstDay))]
    public void WeekStart_LandsOnFirstDayWithinSixDaysBack(DayOfWeek first, DayOfWeek dow)
    {
        var day = Mon.AddDays(((int)dow - (int)Mon.DayOfWeek + 7) % 7);
        Assert.Equal(dow, day.DayOfWeek);
        var start = StreakMath.WeekStart(day, first);
        Assert.Equal(first, start.DayOfWeek);
        Assert.InRange(day.DayNumber - start.DayNumber, 0, 6);
    }

    [Fact]
    public void WeekStart_AcrossYearBoundary_GoesBackIntoPreviousYear()
    {
        Assert.Equal(new DateOnly(2025, 12, 29), StreakMath.WeekStart(new DateOnly(2026, 1, 1), DayOfWeek.Monday));
    }

    [Fact]
    public void WeekStart_LeapDay_StaysOnCalendarDays()
    {
        Assert.Equal(new DateOnly(2028, 2, 28), StreakMath.WeekStart(new DateOnly(2028, 3, 1), DayOfWeek.Monday));
    }

    // ---- Compute ----

    [Fact]
    public void Compute_NoHistoryAndNoToday_IsZero()
    {
        Assert.Equal((0, 0), StreakMath.Compute([], null, StreakGoal.All));
    }

    [Fact]
    public void Compute_OnlyUnmetToday_IsZero()
    {
        Assert.Equal((0, 0), StreakMath.Compute([], Day(0, met: false), StreakGoal.All));
    }

    [Fact]
    public void Compute_MetToday_StartsRunOfOne()
    {
        Assert.Equal((1, 1), StreakMath.Compute([], Day(0), StreakGoal.Stretch));
    }

    [Fact]
    public void Compute_MissingCalendarDays_DoNotBreakRun()
    {
        Assert.Equal((2, 2), StreakMath.Compute([Day(0), Day(5)], null, StreakGoal.All));
    }

    [Fact]
    public void Compute_RelaxedUnmetDayBetweenMetDays_KeepsRunGoing()
    {
        Assert.Equal((3, 3), StreakMath.Compute([Day(0), Day(1, met: false, relaxed: true), Day(2), Day(3)], null, StreakGoal.All));
    }

    [Fact]
    public void Compute_RelaxedUnmetToday_KeepsRun()
    {
        Assert.Equal((2, 2), StreakMath.Compute([Day(0), Day(1)], Day(2, met: false, relaxed: true), StreakGoal.All));
    }

    [Fact]
    public void Compute_UnmetDayAfterMiss_StillBreaksWhenNotRelaxed()
    {
        Assert.Equal((0, 2), StreakMath.Compute([Day(0), Day(1), Day(2, met: false)], null, StreakGoal.All));
    }

    [Fact]
    public void Compute_TodayReplacesPastRecordOfSameDate()
    {
        var (cur, best) = StreakMath.Compute([Day(0), Day(1, met: false)], Day(1), StreakGoal.All);
        Assert.Equal((2, 2), (cur, best));
    }

    [Fact]
    public void Compute_DefaultDateRecordsAreIgnored()
    {
        var junk = new DayRecord { GoalStretches = 1, Stretches = 0 };
        Assert.Equal((2, 2), StreakMath.Compute([Day(0), junk, Day(1)], null, StreakGoal.Stretch));
    }

    [Fact]
    public void Compute_NullEntriesInHistoryAreIgnored()
    {
        Assert.Equal((2, 2), StreakMath.Compute([Day(0), null!, Day(1)], null, StreakGoal.Stretch));
    }

    [Fact]
    public void Compute_AllGoal_IgnoresGoalsThatDoNotExist()
    {
        var d = new DayRecord { Date = Mon, Stretches = 2, GoalStretches = 2 };
        Assert.Equal((1, 1), StreakMath.Compute([d], null, StreakGoal.All));
    }

    [Fact]
    public void Compute_BestIsLongerEarlierRun()
    {
        var past = new[] { Day(0), Day(1), Day(2), Day(3, met: false), Day(4) };
        Assert.Equal((1, 3), StreakMath.Compute(past, null, StreakGoal.All));
    }

    // ---- BuildRecap ----

    [Fact]
    public void BuildRecap_ExcludesDaysOutsidePreviousWeek()
    {
        var today = Mon.AddDays(7);
        var recap = StreakMath.BuildRecap([Day(-1), Day(0), Day(6), Day(7)], today, DayOfWeek.Monday);
        Assert.NotNull(recap);
        Assert.Equal(Mon, recap!.WeekStart);
        Assert.Equal(2, recap.Stretches);
    }

    [Fact]
    public void BuildRecap_OnlyCurrentWeekRecords_ReturnsNull()
    {
        Assert.Null(StreakMath.BuildRecap([Day(7), Day(8)], Mon.AddDays(9), DayOfWeek.Monday));
    }

    [Fact]
    public void BuildRecap_CountsGoalDaysPerKind()
    {
        var partial = new DayRecord
        {
            Date = Mon.AddDays(1), Stretches = 1, EyeBreaks = 0, Walks = 0,
            GoalStretches = 1, GoalEyes = 1, GoalWalks = 1,
        };
        var recap = StreakMath.BuildRecap([Day(0), partial], Mon.AddDays(8), DayOfWeek.Monday)!;
        Assert.Equal(2, recap.StretchDays);
        Assert.Equal(1, recap.EyeDays);
        Assert.Equal(1, recap.WalkDays);
        Assert.Equal(1, recap.AllDays);
        Assert.Equal(2, recap.GoalDays(StreakGoal.Stretch));
        Assert.Equal(1, recap.GoalDays(StreakGoal.Walk));
        Assert.Equal(1, recap.Done(StreakGoal.Eyes));
    }

    [Fact]
    public void BuildRecap_BestStreakIgnoresCurrentWeekAndLater()
    {
        // Run of 3, a miss, a run of 2 last week; a met current week must not stretch the best.
        var past = new[]
        {
            Day(-7), Day(-6), Day(-5), Day(-4, met: false), Day(0), Day(1),
            Day(7), Day(8), Day(9),
        };
        var recap = StreakMath.BuildRecap(past, Mon.AddDays(9), DayOfWeek.Monday)!;
        Assert.Equal(3, recap.BestStreak);
    }

    [Fact]
    public void BuildRecap_WeekStartFollowsFirstDayOfWeek()
    {
        var today = new DateOnly(2026, 11, 11); // Wednesday
        var monday = StreakMath.BuildRecap([Day(0)], today, DayOfWeek.Monday);
        var sunday = StreakMath.BuildRecap([Day(0)], today, DayOfWeek.Sunday);
        Assert.NotNull(monday);
        Assert.Equal(Mon, monday!.WeekStart);
        // Sunday-first: last week is 1-7 Nov, which still holds Monday 2 Nov.
        Assert.NotNull(sunday);
        Assert.Equal(new DateOnly(2026, 11, 1), sunday!.WeekStart);
    }

    // ---- StreakBook.Normalize ----

    [Fact]
    public void Normalize_ShortArraysArePaddedAndValuesKept()
    {
        var book = new StreakBook { Bests = [7, 8], Celebrated = [1] };
        book.Normalize();
        Assert.Equal(new[] { 7, 8, 0, 0 }, book.Bests);
        Assert.Equal(new[] { 1, 0, 0, 0 }, book.Celebrated);
    }

    [Fact]
    public void Normalize_LongArraysAreTruncated()
    {
        var book = new StreakBook { Bests = [1, 2, 3, 4, 5, 6], Celebrated = [9, 9, 9, 9, 9] };
        book.Normalize();
        Assert.Equal(new[] { 1, 2, 3, 4 }, book.Bests);
        Assert.Equal(new[] { 9, 9, 9, 9 }, book.Celebrated);
    }

    [Fact]
    public void Normalize_NullMembersBecomeEmptyDefaults()
    {
        var book = new StreakBook { History = null!, Bests = null!, Celebrated = null! };
        book.Normalize();
        Assert.Empty(book.History);
        Assert.Equal(new int[4], book.Bests);
        Assert.Equal(new int[4], book.Celebrated);
    }

    [Fact]
    public void Normalize_WellFormedBookIsUntouched()
    {
        var bests = new[] { 1, 2, 3, 4 };
        var book = new StreakBook { Bests = bests };
        book.Normalize();
        Assert.Same(bests, book.Bests);
    }

    [Fact]
    public void Summarize_AfterNormalizingShortArrays_DoesNotThrow()
    {
        var book = new StreakBook { Bests = [5], Celebrated = [] };
        book.Normalize();
        var s = book.Summarize(Day(0));
        Assert.Equal(5, s.Stretch.Best);
    }

    // ---- StreakBook.Archive ----

    [Fact]
    public void Archive_IgnoresRecordWithoutDate()
    {
        var book = new StreakBook();
        book.Archive(new DayRecord());
        Assert.Empty(book.History);
    }

    [Fact]
    public void Archive_KeepsHistorySortedWhenAddedOutOfOrder()
    {
        var book = new StreakBook();
        book.Archive(Day(3));
        book.Archive(Day(1));
        book.Archive(Day(2));
        Assert.Equal(new[] { Mon.AddDays(1), Mon.AddDays(2), Mon.AddDays(3) }, book.History.Select(d => d.Date).ToArray());
    }

    [Fact]
    public void Archive_PrunesOldestDaysBeyondMaxDays()
    {
        var book = new StreakBook();
        for (var i = 0; i < StreakBook.MaxDays + 5; i++) book.Archive(Day(i));
        Assert.Equal(StreakBook.MaxDays, book.History.Count);
        Assert.Equal(Mon.AddDays(5), book.History[0].Date);
        Assert.Equal(Mon.AddDays(StreakBook.MaxDays + 4), book.History[^1].Date);
    }

    [Fact]
    public void Archive_ExactlyMaxDays_PrunesNothing()
    {
        var book = new StreakBook();
        for (var i = 0; i < StreakBook.MaxDays; i++) book.Archive(Day(i));
        Assert.Equal(StreakBook.MaxDays, book.History.Count);
        Assert.Equal(Mon, book.History[0].Date);
    }

    [Fact]
    public void Archive_BestSurvivesWhenItsDaysArePruned()
    {
        var book = new StreakBook();
        for (var i = 0; i < 5; i++) book.Archive(Day(i));
        Assert.Equal(5, book.Summarize(Day(5, met: false)).All.Best);
        // Later days (a miss, then more history) push the early run out of the list.
        book.Archive(Day(5, met: false));
        for (var i = 6; i < 6 + StreakBook.MaxDays; i++) book.Archive(Day(i, met: false));
        var s = book.Summarize(Day(6 + StreakBook.MaxDays, met: false));
        Assert.Equal(5, s.All.Best);
        Assert.Equal(0, s.All.Current);
    }

    // ---- Summarize / new-best celebration ----

    [Fact]
    public void Summarize_RunOfTwo_IsNotCelebrated()
    {
        var book = new StreakBook();
        book.Archive(Day(0));
        var s = book.Summarize(Day(1));
        Assert.Equal(2, s.All.Current);
        Assert.False(s.AnyNewBest);
    }

    [Fact]
    public void Summarize_RunOfThree_IsNewBestUntilAcknowledged()
    {
        var book = new StreakBook();
        book.Archive(Day(0));
        book.Archive(Day(1));
        Assert.True(book.Summarize(Day(2)).All.IsNewBest);
        Assert.True(book.Summarize(Day(2)).AnyNewBest);
        book.AcknowledgeBests();
        Assert.False(book.Summarize(Day(2)).AnyNewBest);
    }

    [Fact]
    public void Summarize_ExtendingAfterAcknowledge_CelebratesAgain()
    {
        var book = new StreakBook();
        for (var i = 0; i < 2; i++) book.Archive(Day(i));
        book.Summarize(Day(2));
        book.AcknowledgeBests();
        book.Archive(Day(2));
        var s = book.Summarize(Day(3));
        Assert.Equal(4, s.Stretch.Best);
        Assert.True(s.Stretch.IsNewBest);
    }

    [Fact]
    public void Summarize_CurrentBelowBest_IsNotNewBest()
    {
        var book = new StreakBook();
        for (var i = 0; i < 4; i++) book.Archive(Day(i));
        book.Archive(Day(4, met: false));
        var s = book.Summarize(Day(5));
        Assert.Equal(1, s.All.Current);
        Assert.Equal(4, s.All.Best);
        Assert.False(s.All.IsNewBest);
    }

    [Fact]
    public void AcknowledgeBests_NeverLowersCelebratedValues()
    {
        var book = new StreakBook { Bests = [1, 1, 1, 1], Celebrated = [5, 0, 5, 0] };
        book.AcknowledgeBests();
        Assert.Equal(new[] { 5, 1, 5, 1 }, book.Celebrated);
    }

    [Fact]
    public void StreakSummary_For_MapsEachGoal()
    {
        var book = new StreakBook();
        var s = book.Summarize(Day(0));
        Assert.Same(s.Stretch, s.For(StreakGoal.Stretch));
        Assert.Same(s.Eyes, s.For(StreakGoal.Eyes));
        Assert.Same(s.Walk, s.For(StreakGoal.Walk));
        Assert.Same(s.All, s.For(StreakGoal.All));
    }

    // ---- RecapDue / MarkRecapShown ----

    [Fact]
    public void RecapDue_EmptyHistory_IsFalse()
    {
        Assert.False(new StreakBook().RecapDue(Mon.AddDays(7), DayOfWeek.Monday));
    }

    [Fact]
    public void RecapDue_MarkShown_SuppressesUntilNextWeek()
    {
        var book = new StreakBook();
        book.Archive(Day(0));
        var today = Mon.AddDays(8);
        Assert.True(book.RecapDue(today, DayOfWeek.Monday));
        book.MarkRecapShown(today, DayOfWeek.Monday);
        Assert.Equal(Mon.AddDays(7), book.RecapShownWeek);
        Assert.False(book.RecapDue(Mon.AddDays(13), DayOfWeek.Monday));
        // Next week there is nothing recorded for the week before, so still nothing to show.
        Assert.False(book.RecapDue(Mon.AddDays(14), DayOfWeek.Monday));
        book.Archive(Day(8));
        Assert.True(book.RecapDue(Mon.AddDays(14), DayOfWeek.Monday));
    }

    [Fact]
    public void RecapDue_ChangingFirstDayOfWeek_ReopensTheRecap()
    {
        var book = new StreakBook();
        book.Archive(Day(0));
        var today = Mon.AddDays(8); // Tuesday
        book.MarkRecapShown(today, DayOfWeek.Monday);
        Assert.False(book.RecapDue(today, DayOfWeek.Monday));
        Assert.True(book.RecapDue(today, DayOfWeek.Sunday));
    }
}

