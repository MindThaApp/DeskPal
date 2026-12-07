using System;
using DeskPal.Core;
using Xunit;

namespace DeskPal.Core.Tests;

public sealed class StreakMathEdgeCaseTests
{
    private static DayRecord Day(int y, int m, int d, int s = 0, int gs = 2, int e = 0, int ge = 2, int w = 0, int gw = 1, bool relaxed = false) =>
        new() { Date = new DateOnly(y, m, d), Stretches = s, GoalStretches = gs, EyeBreaks = e, GoalEyes = ge, Walks = w, GoalWalks = gw, Relaxed = relaxed };

    [Fact] public void Compute_EmptyHistoryAndNullToday_ReturnsZeroZero() => Assert.Equal((0, 0), StreakMath.Compute([], null, StreakGoal.All));
    [Fact] public void Compute_SingleMetDay_ReturnsOneOne() => Assert.Equal((1, 1), StreakMath.Compute([Day(2026, 12, 1, 2, 2, 2, 2, 1, 1)], null, StreakGoal.All));
    [Fact] public void Compute_RelaxedUnmetDay_DoesNotBreakRun() => Assert.Equal((2, 2), StreakMath.Compute([Day(2026, 12, 1, 2, 2, 2, 2, 1, 1), Day(2026, 12, 2, 0, 2, 0, 2, 0, 1, relaxed: true), Day(2026, 12, 3, 2, 2, 2, 2, 1, 1)], null, StreakGoal.All));
    [Fact] public void Compute_RelaxedMetDay_ExtendsRun() => Assert.Equal((2, 2), StreakMath.Compute([Day(2026, 12, 1, 2, 2, 2, 2, 1, 1), Day(2026, 12, 2, 2, 2, 2, 2, 1, 1, relaxed: true)], null, StreakGoal.All));
    [Fact] public void Compute_UnmetToday_DoesNotBreakPriorRun() => Assert.Equal((2, 2), StreakMath.Compute([Day(2026, 12, 1, 2, 2, 2, 2, 1, 1), Day(2026, 12, 2, 2, 2, 2, 2, 1, 1)], Day(2026, 12, 3, 0, 2, 0, 2, 0, 1), StreakGoal.All));
    [Fact] public void Compute_UnmetPastDay_ResetsCurrentPreservesBest() => Assert.Equal((1, 2), StreakMath.Compute([Day(2026, 12, 1, 2, 2, 2, 2, 1, 1), Day(2026, 12, 2, 2, 2, 2, 2, 1, 1), Day(2026, 12, 3, 0, 2, 0, 2, 0, 1), Day(2026, 12, 4, 2, 2, 2, 2, 1, 1)], null, StreakGoal.All));
    [Fact] public void Compute_NoGoalsDay_IsSkipped() => Assert.Equal((2, 2), StreakMath.Compute([Day(2026, 12, 1, 2, 2, 0, 0, 0, 0), Day(2026, 12, 2, 0, 0, 0, 0, 0, 0), Day(2026, 12, 3, 2, 2, 0, 0, 0, 0)], null, StreakGoal.Stretch));
    [Fact] public void Compute_PerGoal_StretchIndependentOfEyes() => Assert.Equal((2, 2), StreakMath.Compute([Day(2026, 12, 1, 2, 2, 0, 2, 0, 1), Day(2026, 12, 2, 3, 2, 0, 2, 0, 1)], null, StreakGoal.Stretch));
    [Fact] public void Compute_PerGoal_EyesZeroWhenMissed() => Assert.Equal((0, 0), StreakMath.Compute([Day(2026, 12, 1, 2, 2, 0, 2, 0, 1), Day(2026, 12, 2, 3, 2, 1, 2, 0, 1)], null, StreakGoal.Eyes));
    [Fact] public void Compute_PerGoal_WalkCountsExceededGoal() => Assert.Equal((1, 1), StreakMath.Compute([Day(2026, 12, 1, 0, 2, 0, 2, 5, 1)], null, StreakGoal.Walk));
    [Fact] public void Compute_DuplicateDate_LastRecordWins() => Assert.Equal((1, 1), StreakMath.Compute([Day(2026, 12, 1, 0, 2, 0, 2, 0, 1), Day(2026, 12, 1, 2, 2, 2, 2, 1, 1)], null, StreakGoal.All));
    [Fact] public void Compute_UnsortedInput_ProducesSameResultAsSorted() => Assert.Equal((2, 2), StreakMath.Compute([Day(2026, 12, 3, 2, 2, 2, 2, 1, 1), Day(2026, 12, 2, 2, 2, 2, 2, 1, 1)], null, StreakGoal.All));
    [Fact] public void DayRecord_Met_AllRequiresEveryActiveGoal() => Assert.False(Day(2026, 12, 1, 2, 2, 2, 2, 0, 1).Met(StreakGoal.All));
    [Fact] public void DayRecord_Met_AllFalseWhenNoGoalsExist() => Assert.False(Day(2026, 12, 1, 5, 0, 5, 0, 5, 0).Met(StreakGoal.All));
    [Fact] public void DayRecord_Applies_FalseWhenGoalZero() => Assert.False(Day(2026, 12, 1, 1, 0, 1, 2, 1, 1).Applies(StreakGoal.Stretch));
    [Fact] public void WeekStart_MondayFirst_ReturnsMonday() => Assert.Equal(new DateOnly(2026, 12, 7), StreakMath.WeekStart(new DateOnly(2026, 12, 9), DayOfWeek.Monday));
    [Fact] public void WeekStart_SundayFirst_ReturnsSunday() => Assert.Equal(new DateOnly(2026, 12, 6), StreakMath.WeekStart(new DateOnly(2026, 12, 9), DayOfWeek.Sunday));
    [Fact] public void WeekStart_SameDayAsFirst_ReturnsSameDate() => Assert.Equal(new DateOnly(2026, 12, 7), StreakMath.WeekStart(new DateOnly(2026, 12, 7), DayOfWeek.Monday));
    [Fact] public void BuildRecap_NoDataInPreviousWeek_ReturnsNull() => Assert.Null(StreakMath.BuildRecap([Day(2026, 12, 7, 2, 2, 2, 2, 1, 1)], new DateOnly(2026, 12, 7), DayOfWeek.Monday));
    [Fact] public void BuildRecap_SumsPreviousWeekTotals()
    {
        var recap = StreakMath.BuildRecap([Day(2026, 12, 1, 2, 2, 3, 2, 1, 1), Day(2026, 12, 2, 1, 2, 2, 2, 2, 1)], new DateOnly(2026, 12, 7), DayOfWeek.Monday);
        Assert.NotNull(recap);
        Assert.Equal(3, recap!.Stretches);
        Assert.Equal(5, recap.EyeBreaks);
        Assert.Equal(3, recap.Walks);
    }
}
