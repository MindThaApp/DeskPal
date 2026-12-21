using DeskPal.Core;

namespace DeskPal;

// The greeting, next-up and hold wording shared by the Home page and the tray panels.
public static class HomeInfo
{
    public static string Greeting(int hour) => hour switch
    {
        < 5 => Loc.Get("Home_Greeting_Night"),
        < 12 => Loc.Get("Home_Greeting_Morning"),
        < 17 => Loc.Get("Home_Greeting_Afternoon"),
        < 22 => Loc.Get("Home_Greeting_Evening"),
        _ => Loc.Get("Home_Greeting_Late"),
    };

    // Lower-case name of a break kind for use inside a sentence.
    public static string KindName(NudgeKind kind) => Loc.Get(kind switch
    {
        NudgeKind.Eyes => "Tray_Kind_Eyes",
        NudgeKind.Walk => "Tray_Kind_Walk",
        NudgeKind.Water => "Tray_Kind_Water",
        NudgeKind.Breathe => "Tray_Kind_Breathe",
        _ => "Tray_Kind_Stretch",
    });

    public static string NextUp(NudgeScheduler s)
    {
        if (s.NextDue is not { } next) return Loc.Get("Home_NextNothing");
        return NextAt(next.Kind, next.At);
    }

    private static string NextAt(NudgeKind kind, DateTimeOffset at)
    {
        var what = kind switch { NudgeKind.Eyes => Loc.Get("Home_Kind_Eyes"), NudgeKind.Walk => Loc.Get("Home_Kind_Walk"), _ => Loc.Get("Home_Kind_Stretch") };
        return Loc.Format("Home_NextAt", what, RegionTime.Short(at));
    }

    // The one model of the day for every surface that shows it (Today, Home, quick panel, tray menu, tray tooltip).
    public static DayState Day(NudgeScheduler s, DeskPalSettings settings) =>
        Day(s, settings, TimeProvider.System.GetLocalNow());

    public static DayState Day(NudgeScheduler s, DeskPalSettings settings, DateTimeOffset now)
    {
        var holds = s.Holds.Select(h => new DayHold(h.Source, h.Reason, h.Until)).ToList();
        var working = s.IsWorkingTime(now);
        return DayState.Evaluate(new DayInput(
            NextDue: s.NextDue,
            Holds: holds,
            NudgeShowing: s.Current is not null,
            WorkingNow: working,
            AnyReminderOn: Enum.GetValues<NudgeKind>().Any(settings.IsScheduled),
            NextWorkStart: working ? null : s.NextWorkStart(now),
            StretchesToday: s.StretchesToday,
            EyeBreaksToday: s.EyeBreaksToday,
            WalksToday: s.WalksToday));
    }

    // The single status line: what is going on and when it ends or comes next, in the region's time format.
    public static string StatusLine(DayState d, DateTimeOffset now)
    {
        var text = d.Kind switch
        {
            DayKind.Paused => Loc.Format(d.StatusKey, d.StatusTime!.Value.Date == now.Date
                ? RegionTime.Short(d.StatusTime.Value)
                : Loc.Format("Home_Tomorrow", RegionTime.Short(d.StatusTime.Value))),
            DayKind.OutsideHours => Loc.Format(d.StatusKey, d.StatusTime is { } at ? RegionTime.DayAndTime(at, now) : ""),
            DayKind.OtherHold => Loc.Format(d.StatusKey, d.StatusReason ?? ""),
            DayKind.Running when d.StatusTime is { } next && d.NextKind is { } kind => Loc.Format(d.StatusKey, NextAt(kind, next)),
            _ => Loc.Get(d.StatusKey),
        };
        return d.MoreHolds > 0 ? text + " " + Loc.Format("Day_Hold_More", d.MoreHolds) : text;
    }

    // What the tooltip of a "+N more" status line lists.
    public static string MoreHoldsTooltip(DayState d) => string.Join(", ", d.MoreReasons);

    public static string StatusLine(NudgeScheduler s, DeskPalSettings settings, DateTimeOffset now) =>
        StatusLine(Day(s, settings, now), now);

    public static string CountsLine(NudgeScheduler s) =>
        Loc.Format("Home_Counts", s.StretchesToday, s.EyeBreaksToday, s.WalksToday);
}
