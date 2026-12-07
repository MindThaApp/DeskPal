using DeskPal.Core;

namespace DeskPal.Core.Tests;

public sealed class CallMonitorEdgeTests
{
    // Wednesday 2026-11-11 09:00 UTC
    private static readonly DateTimeOffset Start = new(2026, 11, 11, 9, 0, 0, TimeSpan.Zero);

    private sealed class StubCallDetector : ICallDetector
    {
        public bool InCall { get; set; }
        public Exception? ThrowOnPoll { get; set; }

        public bool IsInCall()
        {
            if (ThrowOnPoll is not null) throw ThrowOnPoll;
            return InCall;
        }
    }

    private static (NudgeScheduler s, CallMonitor m, StubCallDetector d, FakeTime t, List<SchedulerEvent> ev) Make(
        DeskPalSettings? settings = null,
        DateTimeOffset? start = null,
        DeskPalState? state = null)
    {
        var t = new FakeTime(start ?? Start);
        var s = new NudgeScheduler(t, settings ?? new DeskPalSettings(), state);
        var ev = new List<SchedulerEvent>();
        s.Event += ev.Add;
        var d = new StubCallDetector();
        var m = new CallMonitor(d, s, t);
        return (s, m, d, t, ev);
    }

    [Fact]
    public void Poll_when_detector_throws_ends_active_call_hold_safely()
    {
        var (s, m, d, _, ev) = Make();
        d.InCall = true;
        m.Poll();
        Assert.Single(s.Holds, h => h.Source == NudgeScheduler.CallSource);

        d.ThrowOnPoll = new InvalidOperationException("audio endpoint unavailable");
        m.Poll();

        Assert.Empty(s.Holds);
        Assert.Contains(ev, e => e.Type == SchedulerEventType.HoldEnded && e.Hold?.Source == NudgeScheduler.CallSource);
    }

    [Fact]
    public void Poll_when_not_in_call_is_noop_when_no_call_hold_exists()
    {
        var (s, m, d, _, ev) = Make();
        d.InCall = false;
        m.Poll();
        Assert.Empty(s.Holds);
        Assert.Empty(ev);
    }

    [Fact]
    public void Poll_creates_75_second_seated_hold_and_renews_without_duplicate_HoldStarted()
    {
        var (s, m, d, t, ev) = Make();
        d.InCall = true;
        m.Poll();
        var hold1 = Assert.Single(s.Holds);
        Assert.Equal(Start + CallMonitor.HoldLength, hold1.Until);
        Assert.True(hold1.Seated);

        t.Advance(TimeSpan.FromSeconds(30));
        m.Poll();
        var hold2 = Assert.Single(s.Holds);
        Assert.Equal(Start + TimeSpan.FromSeconds(30) + CallMonitor.HoldLength, hold2.Until);
        Assert.Single(ev, e => e.Type == SchedulerEventType.HoldStarted);
    }

    [Fact]
    public void Long_call_boundary_at_19m59s_does_not_trigger_long_call_nudge()
    {
        var (s, m, d, t, ev) = Make();
        d.InCall = true;
        m.Poll();

        // Keep renewing up to 19m59s
        for (var i = 0; i < 19; i++)
        {
            t.Advance(TimeSpan.FromMinutes(1));
            m.Poll();
            s.Tick();
        }
        t.Advance(TimeSpan.FromSeconds(59));
        d.InCall = false;
        m.Poll();

        Assert.Null(s.Current);
        Assert.DoesNotContain(ev, e => e.Type == SchedulerEventType.NudgeShown);
    }

    [Fact]
    public void Long_call_boundary_at_exact_20m_triggers_long_call_nudge_with_instruction()
    {
        var (s, m, d, t, _) = Make();
        d.InCall = true;
        m.Poll();

        for (var i = 0; i < 20; i++)
        {
            t.Advance(TimeSpan.FromMinutes(1));
            m.Poll();
            s.Tick();
        }
        d.InCall = false;
        m.Poll();

        Assert.NotNull(s.Current);
        Assert.True(s.Current!.IsLongCall);
        Assert.Equal(NudgeScheduler.LongCallMessage, s.Current!.Message);
        Assert.False(string.IsNullOrEmpty(s.Current!.Instruction));
    }

    [Fact]
    public void Long_call_when_movement_disabled_does_not_queue_stretch()
    {
        var settings = new DeskPalSettings { MovementEnabled = false };
        var (s, m, d, t, ev) = Make(settings);
        d.InCall = true;
        m.Poll();

        for (var i = 0; i < 25; i++)
        {
            t.Advance(TimeSpan.FromMinutes(1));
            m.Poll();
            s.Tick();
        }
        d.InCall = false;
        m.Poll();

        Assert.Null(s.Current);
        Assert.Equal(0, s.PendingCount);
        Assert.DoesNotContain(ev, e => e.Type == SchedulerEventType.NudgeShown);
    }

    [Fact]
    public void Long_call_takes_precedence_over_walk_escalation_and_skips_sit_stand_posture()
    {
        var settings = new DeskPalSettings
        {
            WalkAfterStretches = 1,
            SitStandEnabled = true,
            SitStandMinutes = 30,
        };
        var state = new DeskPalState
        {
            CountersDate = DateOnly.FromDateTime(Start.Date),
            StretchesCompleted = 1,
        };
        var (s, m, d, t, _) = Make(settings, state: state);
        d.InCall = true;
        m.Poll();

        for (var i = 0; i < 25; i++)
        {
            t.Advance(TimeSpan.FromMinutes(1));
            m.Poll();
            s.Tick();
        }
        d.InCall = false;
        m.Poll();

        Assert.NotNull(s.Current);
        Assert.True(s.Current!.IsLongCall);
        Assert.Equal(NudgeKind.Stretch, s.Current!.Primary);
        Assert.Equal(NudgeScheduler.LongCallMessage, s.Current!.Message);
    }

    [Fact]
    public void Long_call_ending_outside_working_hours_clears_flag_before_next_morning()
    {
        // Start at 17:15 (working hours end at 17:30)
        var late = new DateTimeOffset(2026, 11, 11, 17, 15, 0, TimeSpan.Zero);
        var (s, m, d, t, _) = Make(start: late);
        d.InCall = true;
        m.Poll();

        // Call lasts 25 minutes, ending at 17:40 (outside working hours)
        for (var i = 0; i < 25; i++)
        {
            t.Advance(TimeSpan.FromMinutes(1));
            m.Poll();
            s.Tick();
        }
        d.InCall = false;
        m.Poll();
        Assert.Null(s.Current);

        // Next morning 09:30 -> normal stretch, NOT flagged as IsLongCall
        t.Advance(new DateTimeOffset(2026, 11, 12, 9, 30, 0, TimeSpan.Zero) - t.GetLocalNow());
        s.Tick();
        Assert.NotNull(s.Current);
        Assert.False(s.Current!.IsLongCall);
    }

    [Fact]
    public void Call_hold_expiring_via_tick_after_long_call_still_triggers_long_call_nudge()
    {
        var (s, m, d, t, _) = Make();
        d.InCall = true;
        m.Poll();

        // Renew for 20 minutes
        for (var i = 0; i < 20; i++)
        {
            t.Advance(TimeSpan.FromMinutes(1));
            m.Poll();
            s.Tick();
        }

        // Stop polling; let the 75-second call hold expire naturally via Tick()
        t.Advance(TimeSpan.FromSeconds(80));
        s.Tick();

        Assert.Empty(s.Holds);
        Assert.NotNull(s.Current);
        Assert.True(s.Current!.IsLongCall);
    }

    [Fact]
    public void Renewing_call_hold_does_not_reset_call_start_timestamp()
    {
        var (s, m, d, t, _) = Make();
        d.InCall = true;
        m.Poll();

        // Renew every 30 seconds for 21 minutes (42 renewals)
        for (var i = 0; i < 42; i++)
        {
            t.Advance(TimeSpan.FromSeconds(30));
            m.Poll();
            s.Tick();
        }
        d.InCall = false;
        m.Poll();

        Assert.NotNull(s.Current);
        Assert.True(s.Current!.IsLongCall);
    }
}
