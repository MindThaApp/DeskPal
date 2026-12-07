using System;
using System.Collections.Generic;
using System.Linq;

namespace DeskPal.Core.Services;

/// <summary>
/// Computes daily focus streaks and wellness break compliance scores.
/// </summary>
public static class WellnessStreakCalculator
{
    public static int CalculateConsecutiveDays(IEnumerable<DateOnly> completedDates, DateOnly today)
    {
        var set = completedDates.ToHashSet();
        int streak = 0;
        var cursor = today;
        while (set.Contains(cursor))
        {
            streak++;
            cursor = cursor.AddDays(-1);
        }

        return streak;
    }

    public static int CalculateFocusScore(int completedSessions, int breaksTaken, int breaksOffered)
    {
        if (completedSessions <= 0 && breaksOffered <= 0) return 0;
        double sessionPart = Math.Min(60.0, completedSessions * 15.0);
        double breakPart = breaksOffered > 0 ? Math.Min(40.0, (breaksTaken / (double)breaksOffered) * 40.0) : 40.0;
        return (int)Math.Round(sessionPart + breakPart);
    }
}