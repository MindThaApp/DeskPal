using DeskPal.Core;
using Xunit;

namespace DeskPal.Core.Tests;

public sealed class DailyGoalsAndAutoHideTests
{
    [Fact]
    public void DailyGoals_SubtractsAwayMinutesAtSixHoursAndAbove()
    {
        var shortDay = new DeskPalSettings
        {
            WorkingHours = new WorkingHours { Start = new TimeOnly(9, 0), End = new TimeOnly(14, 59) },
            MovementEnabled = true,
            EyesEnabled = true,
            WalkAfterStretches = 2,
        };
        var fullDay = new DeskPalSettings
        {
            WorkingHours = new WorkingHours { Start = new TimeOnly(9, 0), End = new TimeOnly(15, 0) },
            MovementEnabled = true,
            EyesEnabled = true,
            WalkAfterStretches = 2,
        };

        // 359 min (<360) has more effective minutes than 360 min (>=360 -> 360-60 = 300)
        Assert.True(DailyGoals.For(shortDay).Stretches >= DailyGoals.For(fullDay).Stretches);
    }

    [Fact]
    public void DailyGoals_DisabledCategoriesReturnZero()
    {
        var s = new DeskPalSettings
        {
            MovementEnabled = false,
            EyesEnabled = false,
            WalkAfterStretches = 2,
        };
        var goals = DailyGoals.For(s);
        Assert.Equal(0, goals.Stretches);
        Assert.Equal(0, goals.EyeBreaks);
        Assert.Equal(0, goals.Walks);
    }

    [Fact]
    public void DailyGoals_ZeroWalkAfterStretchesDisablesWalks()
    {
        var s = new DeskPalSettings
        {
            MovementEnabled = true,
            WalkAfterStretches = 0,
        };
        var goals = DailyGoals.For(s);
        Assert.True(goals.Stretches >= 1);
        Assert.Equal(0, goals.Walks);
    }

    [Fact]
    public void DailyGoals_InvertedWorkingHoursClampsToAtLeastOneWhenEnabled()
    {
        var s = new DeskPalSettings
        {
            WorkingHours = new WorkingHours { Start = new TimeOnly(17, 0), End = new TimeOnly(9, 0) },
            MovementEnabled = true,
            EyesEnabled = true,
            WalkAfterStretches = 3,
        };
        var goals = DailyGoals.For(s);
        Assert.Equal(1, goals.Stretches);
        Assert.Equal(1, goals.EyeBreaks);
        Assert.Equal(1, goals.Walks);
    }

    [Fact]
    public void NudgeAutoHide_InitialStateIsStopped()
    {
        var h = new NudgeAutoHide();
        Assert.False(h.Running);
        Assert.False(h.Paused);
        Assert.False(h.Engaged);
        Assert.Equal(-1, h.ExerciseEndMs);
        Assert.Equal(0, h.LeftMs(1000));
        Assert.Equal(0, h.Fraction(1000));
        Assert.False(h.Expired(1000));
    }

    [Fact]
    public void NudgeAutoHide_ExpiresOnceAtDeadline()
    {
        var h = new NudgeAutoHide();
        h.Start(now: 1000, hideSeconds: 10);

        Assert.True(h.Running);
        Assert.Equal(10_000, h.LeftMs(1000));
        Assert.Equal(1.0, h.Fraction(1000), 3);
        Assert.Equal(0.5, h.Fraction(6000), 3);
        Assert.False(h.Expired(10_999));

        Assert.True(h.Expired(11_000));
        Assert.False(h.Running);
        Assert.False(h.Expired(12_000)); // fires only once
    }

    [Fact]
    public void NudgeAutoHide_PauseFreezesCountdownAndResumeEnforcesMinResume()
    {
        var h = new NudgeAutoHide();
        h.Start(now: 0, hideSeconds: 10);
        h.Pause(now: 9_000); // 1s left (< MinResumeMs 5s)

        Assert.True(h.Paused);
        Assert.Equal(1_000, h.LeftMs(50_000));
        Assert.False(h.Expired(50_000));

        h.Resume(now: 50_000);
        Assert.False(h.Paused);
        Assert.Equal(NudgeAutoHide.MinResumeMs, h.LeftMs(50_000));
        Assert.False(h.Expired(54_999));
        Assert.True(h.Expired(55_000));
    }

    [Fact]
    public void NudgeAutoHide_ResumeCapsMinResumeByHideDuration()
    {
        var h = new NudgeAutoHide();
        h.Start(now: 0, hideSeconds: 2); // hideMs = 2000 < MinResumeMs
        h.Pause(now: 1_500);
        h.Resume(now: 10_000);

        Assert.Equal(2_000, h.LeftMs(10_000));
    }

    [Fact]
    public void NudgeAutoHide_EngageStartsTimedExerciseOnceAndExtendsDeadline()
    {
        var h = new NudgeAutoHide();
        h.Start(now: 1000, hideSeconds: 10, timedSeconds: 20);

        Assert.True(h.Engage(now: 2000));
        Assert.True(h.Engaged);
        Assert.Equal(22_000, h.ExerciseEndMs);
        Assert.False(h.Engage(now: 3000)); // second engage returns false

        // Deadline is 22_000 + 10_000 = 32_000
        Assert.Equal(1.0, h.Fraction(10_000), 3); // clamped to 1 while exercise runs
        Assert.False(h.Expired(31_999));
        Assert.True(h.Expired(32_000));
    }

    [Fact]
    public void NudgeAutoHide_EngageReturnsFalseForUntimedOrStopped()
    {
        var h = new NudgeAutoHide();
        Assert.False(h.Engage(0));

        h.Start(now: 0, hideSeconds: 10, timedSeconds: 0);
        Assert.False(h.Engage(1000));
    }

    [Fact]
    public void NudgeAutoHide_StopClearsRunningAndPaused()
    {
        var h = new NudgeAutoHide();
        h.Start(now: 0, hideSeconds: 10);
        h.Pause(now: 2000);
        h.Stop();

        Assert.False(h.Running);
        Assert.False(h.Paused);
        Assert.Equal(0, h.LeftMs(2000));
    }

    [Theory]
    [InlineData(0, 1000)]
    [InlineData(-5, 1000)]
    [InlineData(-100, 1000)]
    [InlineData(1, 1000)]
    [InlineData(5, 5_000)]
    [InlineData(15, 15_000)]
    [InlineData(30, 30_000)]
    [InlineData(60, 60_000)]
    [InlineData(120, 120_000)]
    public void NudgeAutoHide_StartClampsHideSecondsToAtLeastOne(int hideSeconds, long expectedMs)
    {
        var h = new NudgeAutoHide();
        h.Start(now: 0, hideSeconds: hideSeconds);
        Assert.Equal(expectedMs, h.LeftMs(0));
    }
}
