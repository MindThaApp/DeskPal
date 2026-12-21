namespace DeskPal.Core;

// The three break families of the ribbon. Stretch and Walk are both Move.
public enum RibbonFamily { Move, Eyes, Water }

// How a bead looks: filled (done, in the family colour), hollow (upcoming), dashed (skipped).
public enum BeadState { Done, Upcoming, Skipped }

// What the ribbon says about the day, one honest line each (Line has its own resource key per kind).
public enum RibbonKind
{
    // Every reminder is off: no beads at all.
    AllOff,
    // Not a working day: no beads, the line names when working hours start next.
    RestDay,
    // The working day is over: what was done is shown, nothing is upcoming.
    AfterHours,
    // A hold is running now (pause, focus, call, do not disturb, full-screen app): the line names why.
    Holding,
    // Nothing answered yet today and breaks are coming: upcoming beads only, "Your first break is at ...".
    EmptyDay,
    // Breaks were answered, none are left and none were skipped.
    AllDone,
    // Breaks were answered, none are left, at least one was skipped.
    WrapUp,
    // Nothing answered and nothing left to come today (the intervals do not fit in the rest of the day).
    NoneLeft,
    // Somewhere in the day: some done, some to come.
    MidDay,
}

public sealed record RibbonBead(
    string Id,
    DateTimeOffset At,
    RibbonFamily Family,
    NudgeKind Kind,
    BeadState State,
    // 0 = the start of working hours, 1 = the end.
    double Position);

// A hatched stretch of the day with its reason. Clipped to working hours; Position and EndPosition are 0..1.
public sealed record RibbonSpan(string Source, string Reason, DateTimeOffset From, DateTimeOffset To, double Position, double EndPosition, bool Active);

public sealed record DayRibbonInput(
    DateTimeOffset Now,
    // Today is one of the working days.
    bool WorkingDay,
    TimeOnly Start,
    TimeOnly End,
    IReadOnlyList<BreakLogEntry> Log,
    IReadOnlyList<HoldSpan> Holds,
    // The interval of each reminder family that is on; null = off. Water is null when it comes with the stretch.
    TimeSpan? MoveEvery,
    TimeSpan? EyesEvery,
    TimeSpan? WaterEvery,
    // The scheduler's next stretch or eye break (authoritative for the first bead of that family).
    (NudgeKind Kind, DateTimeOffset At)? NextDue,
    // The first working moment after now when it is not working time (for the rest-day line).
    DateTimeOffset? NextWorkStart,
    // Is any reminder on at all (water with breaks counts through movement).
    bool AnyReminderOn);

public sealed record DayRibbon(
    RibbonKind Kind,
    // Resource key of the one line under the ribbon, and its arguments (already formatted; times are in the region's format).
    string LineKey,
    IReadOnlyList<string> LineArgs,
    IReadOnlyList<RibbonBead> Beads,
    IReadOnlyList<RibbonSpan> Spans,
    // The Now marker: 0..1 inside working hours; NowInside tells whether Now really lies in them (outside, it is pinned to an end).
    double NowPosition,
    bool NowInside,
    DateTimeOffset DayStart,
    DateTimeOffset DayEnd,
    int Done,
    int Skipped,
    int Upcoming)
{
    public const string AllOffKey = "Ribbon_Line_AllOff";
    public const string RestDayKey = "Ribbon_Line_RestDay";
    public const string AfterHoursKey = "Ribbon_Line_AfterHours";
    public const string AfterHoursNoneKey = "Ribbon_Line_AfterHoursNone";
    public const string HoldingKey = "Ribbon_Line_Holding";
    public const string EmptyDayKey = "Ribbon_Line_EmptyDay";
    public const string AllDoneKey = "Ribbon_Line_AllDone";
    public const string WrapUpKey = "Ribbon_Line_WrapUp";
    public const string NoneLeftKey = "Ribbon_Line_NoneLeft";
    public const string MidDayKey = "Ribbon_Line_MidDay";
    public const string MidDaySkippedKey = "Ribbon_Line_MidDaySkipped";

    public static RibbonFamily FamilyOf(NudgeKind kind) => kind switch
    {
        NudgeKind.Eyes => RibbonFamily.Eyes,
        NudgeKind.Water => RibbonFamily.Water,
        _ => RibbonFamily.Move,
    };

    // The time shown for a bead or a span edge, in the region's format (injected so the model stays testable).
    public static DayRibbon Evaluate(DayRibbonInput input, Func<DateTimeOffset, string>? time = null, Func<NudgeKind, string>? kindName = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        time ??= t => RegionTime.Short(t);
        kindName ??= k => k.ToString().ToLowerInvariant();
        var now = input.Now;
        var offset = now.Offset;
        var dayStart = new DateTimeOffset(now.Date + input.Start.ToTimeSpan(), offset);
        var dayEnd = new DateTimeOffset(now.Date + input.End.ToTimeSpan(), offset);
        var span = (dayEnd - dayStart).TotalMinutes;
        double Pos(DateTimeOffset at) => span <= 0 ? 0 : Math.Clamp((at - dayStart).TotalMinutes / span, 0, 1);
        var nowInside = input.WorkingDay && now >= dayStart && now < dayEnd;
        var nowPos = !input.WorkingDay || now < dayStart ? 0 : now >= dayEnd ? 1 : Pos(now);

        DayRibbon Empty(RibbonKind kind, string key, params string[] args) =>
            new(kind, key, args, [], [], nowPos, nowInside, dayStart, dayEnd, 0, 0, 0);

        if (!input.AnyReminderOn) return Empty(RibbonKind.AllOff, AllOffKey);
        if (!input.WorkingDay || span <= 0)
            return Empty(RibbonKind.RestDay, RestDayKey, input.NextWorkStart is { } next ? RegionTime.DayAndTime(next, now) : "");

        var beads = new List<RibbonBead>();
        foreach (var e in input.Log.Where(e => e.At.Date == now.Date).OrderBy(e => e.At))
            beads.Add(new RibbonBead($"{Family(e.Kind)}-{e.At:HHmmss}-{beads.Count}".ToLowerInvariant(), e.At, FamilyOf(e.Kind), e.Kind,
                e.Outcome == BreakOutcome.Done ? BeadState.Done : BeadState.Skipped, Pos(e.At)));

        // Upcoming beads: each family on its grid (counted from the start of the working day), after now, up to the end.
        void Grid(RibbonFamily family, NudgeKind kind, TimeSpan? every)
        {
            if (every is not { } step || step <= TimeSpan.Zero) return;
            var firstDue = input.NextDue is { } nd && FamilyOf(nd.Kind) == family ? nd.At : (DateTimeOffset?)null;
            var first = (long)Math.Floor((now - dayStart) / step) + 1;
            if (first < 1) first = 1;
            for (var i = first; ; i++)
            {
                var at = dayStart + TimeSpan.FromTicks(step.Ticks * i);
                if (at > dayEnd) break;
                if (at <= now) continue;
                if (firstDue is { } due && at < due) continue;
                beads.Add(new RibbonBead($"{Family(kind)}-{at:HHmmss}-up", at, family, kind, BeadState.Upcoming, Pos(at)));
            }
            // The scheduler's own next break wins over the grid (a snooze or a long call moves it off the grid).
            if (firstDue is { } d && d > now && d <= dayEnd && !beads.Any(b => b.State == BeadState.Upcoming && b.Family == family && b.At == d))
                beads.Add(new RibbonBead($"{Family(input.NextDue!.Value.Kind)}-{d:HHmmss}-up", d, family, input.NextDue!.Value.Kind, BeadState.Upcoming, Pos(d)));
        }
        Grid(RibbonFamily.Move, NudgeKind.Stretch, input.MoveEvery);
        Grid(RibbonFamily.Eyes, NudgeKind.Eyes, input.EyesEvery);
        Grid(RibbonFamily.Water, NudgeKind.Water, input.WaterEvery);
        beads = beads.OrderBy(b => b.At).ThenBy(b => b.Family).ToList();

        var spans = new List<RibbonSpan>();
        foreach (var h in input.Holds.OrderBy(h => h.From))
        {
            var from = h.From < dayStart ? dayStart : h.From;
            var to = h.Until > dayEnd ? dayEnd : h.Until;
            if (to <= from) continue;
            spans.Add(new RibbonSpan(h.Source, h.Reason, from, to, Pos(from), Pos(to), h.Active));
        }

        var done = beads.Count(b => b.State == BeadState.Done);
        var skipped = beads.Count(b => b.State == BeadState.Skipped);
        var upcoming = beads.Count(b => b.State == BeadState.Upcoming);
        var firstUp = beads.FirstOrDefault(b => b.State == BeadState.Upcoming);
        var activeHold = input.Holds.Where(h => h.Active && h.From <= now && h.Until > now).OrderBy(h => h.From).ToList();

        DayRibbon Make(RibbonKind kind, string key, params string[] args) =>
            new(kind, key, args, beads, spans, nowPos, nowInside, dayStart, dayEnd, done, skipped, upcoming);

        if (now >= dayEnd)
            return done + skipped == 0
                ? Make(RibbonKind.AfterHours, AfterHoursNoneKey)
                : Make(RibbonKind.AfterHours, AfterHoursKey, done.ToString(), (done + skipped).ToString());
        if (activeHold.Count > 0 && nowInside)
        {
            var first = activeHold[0];
            var more = activeHold.Count > 1 ? $" (+{activeHold.Count - 1})" : "";
            return Make(RibbonKind.Holding, HoldingKey, first.Reason + more, time(first.Until));
        }
        if (done + skipped == 0)
            return firstUp is null
                ? Make(RibbonKind.NoneLeft, NoneLeftKey)
                : Make(RibbonKind.EmptyDay, EmptyDayKey, time(firstUp.At));
        if (upcoming == 0)
            return skipped == 0
                ? Make(RibbonKind.AllDone, AllDoneKey, done.ToString())
                : Make(RibbonKind.WrapUp, WrapUpKey, done.ToString(), skipped.ToString());
        return skipped == 0
            ? Make(RibbonKind.MidDay, MidDayKey, done.ToString(), kindName(firstUp!.Kind), time(firstUp.At))
            : Make(RibbonKind.MidDay, MidDaySkippedKey, done.ToString(), skipped.ToString(), kindName(firstUp!.Kind), time(firstUp.At));
    }

    private static string Family(NudgeKind kind) => FamilyOf(kind).ToString();
}
