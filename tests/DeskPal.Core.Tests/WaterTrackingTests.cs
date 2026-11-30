using DeskPal.Core;
using Xunit;

namespace DeskPal.Core.Tests;

public class WaterTrackingTests
{
    private static (NudgeScheduler S, FakeTime T) Make(DeskPalState? state = null)
    {
        var t = new FakeTime(new DateTimeOffset(2026, 11, 11, 9, 0, 0, TimeSpan.Zero));
        return (new NudgeScheduler(t, new DeskPalSettings(), state), t);
    }

    [Fact]
    public void Logging_adds_and_undo_takes_back_the_last_drink()
    {
        var (s, _) = Make();
        Assert.Equal(250, s.LogWater(250));
        Assert.Equal(750, s.LogWater(500));
        Assert.Equal(250, s.UndoWater());
        Assert.Equal(0, s.UndoWater());
        Assert.Equal(0, s.UndoWater());
    }

    [Fact]
    public void Amounts_are_clamped_and_the_day_is_capped()
    {
        var (s, _) = Make();
        Assert.Equal(WaterTracking.MaxLogMl, s.LogWater(99999));
        Assert.Equal(WaterTracking.MaxLogMl + WaterTracking.MinLogMl, s.LogWater(-5));
        for (var i = 0; i < 20; i++) s.LogWater(1000);
        Assert.Equal(WaterTracking.DayCapMl, s.WaterMlToday);
    }

    [Fact]
    public void Total_survives_a_restart_and_resets_the_next_day()
    {
        var (s, t) = Make();
        s.LogWater(250);
        var snap = s.Snapshot();
        Assert.Equal(250, snap.WaterMlToday);
        var (again, t2) = Make(snap);
        Assert.Equal(250, again.WaterMlToday);
        t.Advance(TimeSpan.FromDays(1));
        Assert.Equal(0, s.WaterMlToday);
    }
}
