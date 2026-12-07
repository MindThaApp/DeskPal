using DeskPal.Core;

namespace DeskPal.Core.Tests;

public sealed class NudgeSchedulerEdgeTests : IDisposable
{
    // Wednesday 2026-11-11 09:00 UTC
    private static readonly DateTimeOffset Start = new(2026, 11, 11, 9, 0, 0, TimeSpan.Zero);
    private readonly string _tempDir;

    public NudgeSchedulerEdgeTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "deskpal-sched-edge-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }

    private static (NudgeScheduler s, FakeTime t, List<SchedulerEvent> ev) Make(
        DeskPalSettings? settings = null,
        DateTimeOffset? start = null,
        DeskPalState? state = null)
    {
        var t = new FakeTime(start ?? Start);
        var s = new NudgeScheduler(t, settings ?? new DeskPalSettings(), state);
        var ev = new List<SchedulerEvent>();
        s.Event += ev.Add;
        return (s, t, ev);
    }

    private static void Run(NudgeScheduler s, FakeTime t, TimeSpan total)
    {
        for (var elapsed = TimeSpan.Zero; elapsed < total; elapsed += TimeSpan.FromMinutes(1))
        {
            t.Advance(TimeSpan.FromMinutes(1));
            s.Tick();
        }
    }

    [Fact]
    public void Snapshot_excludes_transient_dnd_and_call_holds_but_keeps_manual_and_focus()
    {
        var (s, _, _) = Make();
        s.StartHold("dnd", "Do not disturb", Start.AddMinutes(30));
        s.StartHold(NudgeScheduler.CallSource, "In a call", Start.AddMinutes(30), seated: true);
        s.StartHold(NudgeScheduler.ManualSource, "Paused", Start.AddMinutes(30));
        s.StartHold(NudgeScheduler.FocusSource, "Focus", Start.AddMinutes(45));

        var snap = s.Snapshot();
        Assert.Equal(2, snap.Holds.Count);
        Assert.Contains(snap.Holds, h => h.Source == NudgeScheduler.ManualSource);
        Assert.Contains(snap.Holds, h => h.Source == NudgeScheduler.FocusSource);
        Assert.DoesNotContain(snap.Holds, h => h.Source is "dnd" or NudgeScheduler.CallSource);
    }

    [Fact]
    public void Constructor_drops_expired_and_transient_holds_from_loaded_state()
    {
        var state = new DeskPalState
        {
            CountersDate = DateOnly.FromDateTime(Start.Date),
            Holds =
            [
                new Hold(NudgeScheduler.ManualSource, "Expired", Start.AddMinutes(-1)),
                new Hold(NudgeScheduler.FocusSource, "ExactNow", Start),
                new Hold("dnd", "TransientDnd", Start.AddMinutes(30)),
                new Hold(NudgeScheduler.CallSource, "TransientCall", Start.AddMinutes(30), Seated: true),
                new Hold(NudgeScheduler.SnoozeSource, "ActiveSnooze", Start.AddMinutes(10)),
            ],
        };

        var (s, _, _) = Make(state: state);
        var hold = Assert.Single(s.Holds);
        Assert.Equal(NudgeScheduler.SnoozeSource, hold.Source);
    }

    [Fact]
    public void Constructor_with_previous_day_state_archives_history_and_resets_counters()
    {
        var yesterday = DateOnly.FromDateTime(Start.Date.AddDays(-1));
        var state = new DeskPalState
        {
            CountersDate = yesterday,
            StretchesToday = 5,
            EyeBreaksToday = 8,
            WalksToday = 2,
            WaterMlToday = 1500,
            CarePoints = 120,
            StretchesCompleted = 2,
        };

        var (s, _, _) = Make(state: state);
        Assert.Equal(0, s.StretchesToday);
        Assert.Equal(0, s.EyeBreaksToday);
        Assert.Equal(0, s.WalksToday);
        Assert.Equal(0, s.WaterMlToday);
        Assert.Equal(120, s.CarePoints);
        Assert.Equal(2, s.StretchesCompleted);

        var snap = s.Snapshot();
        Assert.Equal(DateOnly.FromDateTime(Start.Date), snap.CountersDate);
        var archived = Assert.Single(snap.Streaks.History);
        Assert.Equal(yesterday, archived.Date);
        Assert.Equal(5, archived.Stretches);
        Assert.Equal(8, archived.EyeBreaks);
        Assert.Equal(2, archived.Walks);
    }

    [Fact]
    public void State_json_roundtrip_preserves_care_points_walks_last_stretch_and_streaks()
    {
        var settings = new DeskPalSettings { WalkAfterStretches = 2 };
        settings.WorkingHours.End = new TimeOnly(23, 0);
        var (s, t, _) = Make(settings);

        // Complete 2 stretches + 1 walk
        for (var i = 0; i < 3; i++)
        {
            Run(s, t, TimeSpan.FromMinutes(30));
            Assert.True(s.Execute(new DoneCommand()));
        }
        s.LogWater(350);
        var firstSnap = s.Snapshot();

        var path = Path.Combine(_tempDir, "state-roundtrip.json");
        JsonFileStore.Save(path, firstSnap);
        var loaded = JsonFileStore.Load<DeskPalState>(path, t);

        var restored = new NudgeScheduler(t, settings, loaded);
        Assert.Equal(firstSnap.CarePoints, restored.CarePoints);
        Assert.Equal(1, restored.WalksToday);
        Assert.Equal(3, restored.StretchesToday);
        Assert.Equal(350, restored.WaterMlToday);
        Assert.Equal(0, restored.StretchesCompleted);
        Assert.Equal(firstSnap.LastStretchId, restored.Snapshot().LastStretchId);
    }

    [Fact]
    public void StartHold_renewal_updates_hold_in_place_without_duplicate_HoldStarted_event()
    {
        var (s, _, ev) = Make();
        s.StartHold(NudgeScheduler.FocusSource, "Focus 1", Start.AddMinutes(15));
        s.StartHold(NudgeScheduler.FocusSource, "Focus 2", Start.AddMinutes(45));

        Assert.Single(s.Holds);
        Assert.Equal("Focus 2", s.FocusHold!.Reason);
        Assert.Equal(Start.AddMinutes(45), s.FocusHold!.Until);
        Assert.Single(ev, e => e.Type == SchedulerEventType.HoldStarted);
    }

    [Fact]
    public void EndHold_for_unknown_source_returns_false_and_raises_no_event()
    {
        var (s, _, ev) = Make();
        Assert.False(s.EndHold("nonexistent"));
        Assert.Empty(ev);
    }

    [Fact]
    public void EndHold_triggers_immediate_tick_showing_pending_nudge()
    {
        var (s, t, ev) = Make();
        s.StartHold(NudgeScheduler.ManualSource, "Paused", Start.AddMinutes(60));
        Run(s, t, TimeSpan.FromMinutes(35));
        Assert.Null(s.Current);
        Assert.Equal(1, s.PendingCount);

        Assert.True(s.EndHold(NudgeScheduler.ManualSource));
        Assert.NotNull(s.Current);
        Assert.Contains(ev, e => e.Type == SchedulerEventType.HoldEnded);
        Assert.Contains(ev, e => e.Type == SchedulerEventType.NudgeShown);
    }

    [Fact]
    public void Manual_hold_marks_day_as_relaxed_when_archived_on_day_rollover()
    {
        var (s, t, _) = Make();
        s.StartHold(NudgeScheduler.ManualSource, "Paused", Start.AddMinutes(30));
        t.Advance(TimeSpan.FromDays(1));
        var snap = s.Snapshot();
        var archived = Assert.Single(snap.Streaks.History);
        Assert.True(archived.Relaxed);
    }

    [Fact]
    public void Snooze_sets_WasSnoozed_on_returned_nudge_and_halves_care_points()
    {
        var (s, t, ev) = Make();
        Run(s, t, TimeSpan.FromMinutes(30));
        Assert.False(s.Current!.WasSnoozed);
        Assert.True(s.Execute(new SnoozeCommand()));

        Run(s, t, TimeSpan.FromMinutes(10));
        Assert.NotNull(s.Current);
        Assert.True(s.Current!.WasSnoozed);
        Assert.True(s.Execute(new DoneCommand(Completion: 1.0)));

        var expectedPoints = NudgeReward.Points(1.0, timed: true, snoozed: true);
        Assert.Equal(expectedPoints, s.CarePoints);
        Assert.Equal(expectedPoints, ev.Last(e => e.Type == SchedulerEventType.NudgeDone).Points);
    }

    [Fact]
    public void Snooze_of_test_nudge_does_not_queue_pending_or_set_WasSnoozed_on_next_real_nudge()
    {
        var (s, t, ev) = Make();
        Assert.True(s.RequestNudge());
        Assert.True(s.Current!.IsTest);
        Assert.True(s.Execute(new SnoozeCommand()));

        Assert.Null(s.Current);
        Assert.Equal(0, s.PendingCount);
        Assert.Single(s.Holds, h => h.Source == NudgeScheduler.SnoozeSource);
        Assert.Single(ev, e => e.Type == SchedulerEventType.NudgeSnoozed);

        Run(s, t, TimeSpan.FromMinutes(10));
        Assert.Null(s.Current);

        Run(s, t, TimeSpan.FromMinutes(20)); // minute 30: real stretch arrives
        Assert.NotNull(s.Current);
        Assert.False(s.Current!.WasSnoozed);
    }

    [Fact]
    public void Snooze_with_wrong_id_or_no_current_nudge_returns_false()
    {
        var (s, t, _) = Make();
        Assert.False(s.Execute(new SnoozeCommand()));

        Run(s, t, TimeSpan.FromMinutes(30));
        Assert.False(s.Execute(new SnoozeCommand(Guid.NewGuid())));
        Assert.NotNull(s.Current);
    }

    [Fact]
    public void Snooze_of_walk_nudge_returns_as_walk_after_snooze_duration()
    {
        var settings = new DeskPalSettings { WalkAfterStretches = 1 };
        var state = new DeskPalState
        {
            CountersDate = DateOnly.FromDateTime(Start.Date),
            StretchesCompleted = 1,
        };
        var (s, t, _) = Make(settings, state: state);

        Run(s, t, TimeSpan.FromMinutes(30));
        Assert.Equal(NudgeKind.Walk, s.Current!.Primary);
        Assert.True(s.Execute(new SnoozeCommand()));

        Run(s, t, TimeSpan.FromMinutes(10));
        Assert.NotNull(s.Current);
        Assert.Equal(NudgeKind.Walk, s.Current!.Primary);
        Assert.True(s.Current!.WasSnoozed);
    }

    [Fact]
    public void Snooze_of_merged_stretch_and_water_returns_merged()
    {
        var (s, t, _) = Make();
        Run(s, t, TimeSpan.FromMinutes(30));
        Assert.Contains(NudgeKind.Stretch, s.Current!.Kinds);
        Assert.Contains(NudgeKind.Water, s.Current!.Kinds);

        Assert.True(s.Execute(new SnoozeCommand()));
        Run(s, t, TimeSpan.FromMinutes(10));

        Assert.NotNull(s.Current);
        Assert.Contains(NudgeKind.Stretch, s.Current!.Kinds);
        Assert.Contains(NudgeKind.Water, s.Current!.Kinds);
    }

    [Fact]
    public void SkipCommand_clears_current_with_zero_points_and_does_not_increment_counters()
    {
        var (s, t, ev) = Make();
        Run(s, t, TimeSpan.FromMinutes(30));
        var id = s.Current!.Id;

        Assert.True(s.Execute(new SkipCommand(id)));
        Assert.Null(s.Current);
        Assert.Equal(0, s.StretchesToday);
        Assert.Equal(0, s.StretchesCompleted);
        Assert.Equal(0, s.CarePoints);
        var skipped = Assert.Single(ev, e => e.Type == SchedulerEventType.NudgeSkipped);
        Assert.Equal(0, skipped.Points);
    }

    [Fact]
    public void SkipCommand_with_wrong_id_or_no_current_returns_false()
    {
        var (s, t, _) = Make();
        Assert.False(s.Execute(new SkipCommand()));

        Run(s, t, TimeSpan.FromMinutes(30));
        Assert.False(s.Execute(new SkipCommand(Guid.NewGuid())));
        Assert.NotNull(s.Current);
    }

    [Fact]
    public void DoneCommand_with_partial_completion_scales_timed_care_points()
    {
        var (s, t, ev) = Make();
        Run(s, t, TimeSpan.FromMinutes(30));
        Assert.True(s.Current!.TimedSeconds > 0);

        Assert.True(s.Execute(new DoneCommand(Completion: 0.5)));
        var expected = NudgeReward.Points(0.5, timed: true, snoozed: false);
        Assert.Equal(expected, s.CarePoints);
        Assert.Equal(expected, ev.Last(e => e.Type == SchedulerEventType.NudgeDone).Points);
    }

    [Fact]
    public void DoneCommand_on_test_nudge_does_not_increment_counters_or_care_points()
    {
        var (s, _, ev) = Make();
        Assert.True(s.RequestNudge());
        Assert.True(s.Execute(new DoneCommand()));

        Assert.Null(s.Current);
        Assert.Equal(0, s.StretchesToday);
        Assert.Equal(0, s.StretchesCompleted);
        Assert.Equal(0, s.CarePoints);
        Assert.Equal(0, ev.Last(e => e.Type == SchedulerEventType.NudgeDone).Points);
    }

    [Fact]
    public void BreakNowCommand_rejects_breathe_and_rejects_while_current_nudge_is_active()
    {
        var (s, _, _) = Make();
        Assert.False(s.Execute(new BreakNowCommand(NudgeKind.Breathe)));
        Assert.Null(s.Current);

        Assert.True(s.Execute(new BreakNowCommand(NudgeKind.Water)));
        Assert.NotNull(s.Current);
        Assert.False(s.Execute(new BreakNowCommand(NudgeKind.Stretch)));
    }

    [Fact]
    public void BreakNowCommand_for_eyes_increments_EyeBreaksToday_and_awards_untimed_points()
    {
        var (s, _, _) = Make();
        Assert.True(s.Execute(new BreakNowCommand(NudgeKind.Eyes)));
        Assert.Null(s.Current!.TimedSeconds);
        Assert.True(s.Execute(new DoneCommand(Completion: 0.2)));

        Assert.Equal(1, s.EyeBreaksToday);
        Assert.Equal(0, s.StretchesToday);
        Assert.Equal(NudgeReward.Points(0.2, timed: false, snoozed: false), s.CarePoints);
    }

    [Fact]
    public void BreakNowCommand_for_walk_resets_StretchesCompleted_and_increments_both_walks_and_stretches()
    {
        var state = new DeskPalState
        {
            CountersDate = DateOnly.FromDateTime(Start.Date),
            StretchesCompleted = 2,
        };
        var (s, _, _) = Make(state: state);

        Assert.True(s.Execute(new BreakNowCommand(NudgeKind.Walk)));
        Assert.Equal("bloop-walk", s.Current!.AssetName);
        Assert.True(s.Execute(new DoneCommand()));

        Assert.Equal(0, s.StretchesCompleted);
        Assert.Equal(1, s.WalksToday);
        Assert.Equal(1, s.StretchesToday);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-15)]
    [InlineData(null)]
    public void PauseCommand_rejects_non_positive_minutes_when_not_until_tomorrow(int? minutes)
    {
        var (s, _, _) = Make();
        Assert.False(s.Execute(new PauseCommand(Minutes: minutes, UntilTomorrow: false)));
        Assert.Null(s.ManualHold);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    public void FocusCommand_rejects_non_positive_minutes_and_FocusOff_returns_false_when_inactive(int minutes)
    {
        var (s, _, _) = Make();
        Assert.False(s.Execute(new FocusCommand(minutes)));
        Assert.Null(s.FocusHold);
        Assert.False(s.Execute(new FocusOffCommand()));
    }

    [Fact]
    public void Expire_with_mismatched_id_leaves_current_nudge_intact()
    {
        var (s, t, _) = Make();
        Run(s, t, TimeSpan.FromMinutes(30));
        var current = s.Current!;

        s.Expire(Guid.NewGuid());
        Assert.Same(current, s.Current);
    }

    [Fact]
    public void Expire_of_test_nudge_clears_current_without_rescheduling_real_due_time()
    {
        var (s, _, _) = Make();
        var dueBefore = s.NextDue;

        Assert.True(s.RequestNudge());
        s.Expire(s.Current!.Id);
        Assert.Null(s.Current);
        Assert.Equal(dueBefore, s.NextDue);
    }

    [Fact]
    public void WorkingHours_with_empty_days_never_triggers_nudges_and_NextWorkStart_falls_back_cleanly()
    {
        var settings = new DeskPalSettings
        {
            WorkingHours = new WorkingHours { Days = [] },
        };
        var (s, t, ev) = Make(settings);

        Assert.False(s.IsWorkingTime(Start));
        Run(s, t, TimeSpan.FromMinutes(60));
        Assert.Empty(ev);
        Assert.NotNull(s.NextDue);
        Assert.True(s.NextDue!.Value.At > t.GetLocalNow());
    }

    [Fact]
    public void Tick_outside_working_hours_preserves_active_Current_nudge()
    {
        var settings = new DeskPalSettings
        {
            WorkingHours = new WorkingHours { Start = new TimeOnly(9, 0), End = new TimeOnly(9, 35) },
        };
        var (s, t, _) = Make(settings);

        Run(s, t, TimeSpan.FromMinutes(30));
        var current = s.Current!;
        Assert.NotNull(current);

        Run(s, t, TimeSpan.FromMinutes(15)); // 09:45, past working hours
        Assert.Same(current, s.Current);
    }

    [Fact]
    public void NextDue_returns_null_when_all_reminders_disabled_and_Walk_when_walk_is_due()
    {
        var disabled = new DeskPalSettings { MovementEnabled = false, EyesEnabled = false };
        var (s1, _, _) = Make(disabled);
        Assert.Null(s1.NextDue);

        var walkSettings = new DeskPalSettings { EyesEnabled = false, WalkAfterStretches = 1 };
        var state = new DeskPalState
        {
            CountersDate = DateOnly.FromDateTime(Start.Date),
            StretchesCompleted = 1,
        };
        var (s2, _, _) = Make(walkSettings, state: state);
        Assert.Equal(NudgeKind.Walk, s2.NextDue!.Value.Kind);
    }

    [Fact]
    public void ApplySettings_resets_posture_timer_and_drops_disabled_pending_kind()
    {
        var settings = new DeskPalSettings { SitStandEnabled = true, SitStandMinutes = 60, WalkAfterStretches = 0 };
        settings.WorkingHours.End = new TimeOnly(23, 0);
        var (s, t, _) = Make(settings);

        // First stretch triggers standing prompt at minute 30
        Run(s, t, TimeSpan.FromMinutes(30));
        Assert.StartsWith("Switch to standing", s.Current!.Message);
        s.Execute(new DoneCommand());

        // ApplySettings resets _lastPosture so next stretch at minute 60 triggers sitting prompt (even though only 30m passed)
        s.ApplySettings();
        Run(s, t, TimeSpan.FromMinutes(30));
        Assert.StartsWith("Time to sit for a bit", s.Current!.Message);
        s.Execute(new DoneCommand());

        // Queue stretch as pending during a hold, then disable MovementEnabled
        s.StartHold(NudgeScheduler.ManualSource, "Paused", t.GetLocalNow().AddMinutes(60));
        Run(s, t, TimeSpan.FromMinutes(35));
        Assert.Equal(1, s.PendingCount);
        settings.MovementEnabled = false;
        s.ApplySettings();
        Assert.Equal(0, s.PendingCount);
    }

    [Fact]
    public void SitStand_posture_respects_five_minute_slack_and_skips_test_nudges()
    {
        var settings = new DeskPalSettings
        {
            SitStandEnabled = true,
            SitStandMinutes = 60,
            StretchMinutes = 55,
            WalkAfterStretches = 0,
            Water = WaterMode.Off,
        };
        settings.WorkingHours.End = new TimeOnly(23, 0);
        var (s, t, _) = Make(settings);

        // Test nudge never includes posture prompt
        Assert.True(s.RequestNudge());
        Assert.DoesNotContain("standing", s.Current!.Message);
        s.Execute(new DoneCommand());

        // First real stretch at 55m -> standing prompt with stretch instruction in Instruction
        Run(s, t, TimeSpan.FromMinutes(55));
        Assert.StartsWith("Switch to standing", s.Current!.Message);
        Assert.False(string.IsNullOrEmpty(s.Current!.Instruction));
        s.Execute(new DoneCommand());

        // Second real stretch at +55m (exactly SitStandMinutes - 5m PostureSlack) -> sitting prompt
        Run(s, t, TimeSpan.FromMinutes(55));
        Assert.StartsWith("Time to sit for a bit", s.Current!.Message);
    }

    [Fact]
    public void Hourly_water_defers_when_stretch_is_within_merge_window_then_merges()
    {
        // Stretch every 63 minutes -> due at 10:03; Hourly water due at 10:00 (within 5m MergeWindow of 10:03)
        var settings = new DeskPalSettings
        {
            Water = WaterMode.Hourly,
            StretchMinutes = 63,
            EyesEnabled = false,
        };
        var (s, t, ev) = Make(settings);

        Run(s, t, TimeSpan.FromMinutes(60)); // 10:00: water defers because stretch is due at 10:03 (<= +5m)
        Assert.Null(s.Current);
        Assert.Equal(0, ev.Count(e => e.Type == SchedulerEventType.NudgeShown));

        Run(s, t, TimeSpan.FromMinutes(3)); // 10:03: stretch arrives and merges water
        Assert.NotNull(s.Current);
        Assert.Contains(NudgeKind.Stretch, s.Current!.Kinds);
        Assert.Contains(NudgeKind.Water, s.Current!.Kinds);
    }

    [Fact]
    public void Water_undo_after_state_restore_is_noop_and_partial_cap_add_undoes_exact_amount()
    {
        var state = new DeskPalState
        {
            CountersDate = DateOnly.FromDateTime(Start.Date),
            WaterMlToday = WaterTracking.DayCapMl - 100,
        };
        var (s, _, _) = Make(state: state);

        // Restored state has empty session undo stack -> UndoWater is a no-op
        Assert.Equal(WaterTracking.DayCapMl - 100, s.UndoWater());

        // Logging 500 ml near cap only adds 100 ml; logging again at cap adds 0 ml
        Assert.Equal(WaterTracking.DayCapMl, s.LogWater(500));
        Assert.Equal(WaterTracking.DayCapMl, s.LogWater(250));

        // Undoing pops the 100 ml (not 500 ml and not 0 ml)
        Assert.Equal(WaterTracking.DayCapMl - 100, s.UndoWater());
        Assert.Equal(WaterTracking.DayCapMl - 100, s.UndoWater());
    }

    [Fact]
    public void Streaks_DailyComplianceScore_and_WeekRecap_delegate_through_scheduler()
    {
        var settings = new DeskPalSettings
        {
            WorkingHours = new WorkingHours { Start = new TimeOnly(9, 0), End = new TimeOnly(10, 0) },
        };
        var (s, t, _) = Make(settings);

        Assert.Equal(0, s.DailyComplianceScore);

        // Reach daily goals for Wednesday
        var goals = DailyGoals.For(settings);
        for (var i = 0; i < goals.Stretches; i++)
        {
            s.Execute(new BreakNowCommand(NudgeKind.Stretch));
            s.Execute(new DoneCommand());
        }
        for (var i = 0; i < goals.EyeBreaks; i++)
        {
            s.Execute(new BreakNowCommand(NudgeKind.Eyes));
            s.Execute(new DoneCommand());
        }
        for (var i = 0; i < goals.Walks; i++)
        {
            s.Execute(new BreakNowCommand(NudgeKind.Walk));
            s.Execute(new DoneCommand());
        }

        Assert.Equal(100, s.DailyComplianceScore);
        var summary = s.Streaks;
        Assert.True(summary.All.Current >= 1);
        s.AcknowledgeStreakBests();
        Assert.False(s.Streaks.AnyNewBest);

        // Advance to next Monday so last week's recap is due
        t.Advance(TimeSpan.FromDays(5)); // Monday 2026-11-16
        Assert.True(s.RecapDue(DayOfWeek.Monday));
        var recap = s.LastWeekRecap(DayOfWeek.Monday);
        Assert.NotNull(recap);
        s.MarkRecapShown(DayOfWeek.Monday);
        Assert.False(s.RecapDue(DayOfWeek.Monday));
    }
}
