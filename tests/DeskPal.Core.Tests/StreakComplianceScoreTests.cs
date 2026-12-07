using System;
using DeskPal.Core;
using Xunit;

namespace DeskPal.Core.Tests;

public sealed class StreakComplianceScoreTests
{
    [Fact]
    public void DailyComplianceScore_NullOrNoGoals_ReturnsZero()
    {
        Assert.Equal(0, StreakMath.DailyComplianceScore(null));
        Assert.Equal(0, StreakMath.DailyComplianceScore(new DayRecord { Date = new DateOnly(2026, 12, 7) }));
    }

    [Fact]
    public void DailyComplianceScore_PartialAndFullGoals_ComputesAccuratePercentage()
    {
        var half = new DayRecord
        {
            Date = new DateOnly(2026, 12, 7),
            Stretches = 2, GoalStretches = 4,
            EyeBreaks = 1, GoalEyes = 2,
            Walks = 0, GoalWalks = 0
        };
        Assert.Equal(50, StreakMath.DailyComplianceScore(half));

        var full = new DayRecord
        {
            Date = new DateOnly(2026, 12, 7),
            Stretches = 6, GoalStretches = 4,
            EyeBreaks = 2, GoalEyes = 2,
            Walks = 2, GoalWalks = 2
        };
        Assert.Equal(100, StreakMath.DailyComplianceScore(full));
    }
}
