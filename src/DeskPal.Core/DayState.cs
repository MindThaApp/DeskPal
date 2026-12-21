namespace DeskPal.Core;

// What kind of day Desk Pal is having right now. One cause per kind, so each kind has its own honest status line.
// The order of the members is the order the causes win when several are true at once.
public enum DayKind
{
    NudgeShowing,
    AllOff,
    Paused,
    Focus,
    OutsideHours,
    InCall,
    DoNotDisturb,
    FullScreen,
    OtherHold,
    Running,
}

public enum DayAction
{
    None,
    StretchNow,
    Resume,
    EndFocus,
    OpenSettings,
    ChangeHours,
}

public readonly record struct DayControl(
    bool Visible,
    bool Enabled,
    bool IsPrimary,
    string? LabelKey,
    string? DisabledReasonKey)
{
    public static readonly DayControl Hidden = new(false, false, false, null, null);

    public static DayControl Active(string? labelKey = null, bool isPrimary = false) =>
        new(true, true, isPrimary, labelKey, null);

    public static DayControl Disabled(string reasonKey, string? labelKey = null) =>
        new(true, false, false, labelKey, reasonKey);
}

public sealed record DayHold(string Source, string Reason, DateTimeOffset Until);

public sealed record DayInput(
    (NudgeKind Kind, DateTimeOffset At)? NextDue,
    IReadOnlyList<DayHold> Holds,
    bool NudgeShowing,
    bool WorkingNow,
    bool AnyReminderOn,
    DateTimeOffset? NextWorkStart,
    int StretchesToday,
    int EyeBreaksToday,
    int WalksToday);

// The one model of the day, read by the Today page, the Home page, the quick panel, the tray menu and the tray tooltip
// (it replaces the three separate Today, quick panel and tray menu models). It says what is going on, in one honest
// status line, which single action fixes it, and which controls work right now.
public sealed record DayState(
    DayKind Kind,
    // Resource key of the one status line. Never shared between two kinds.
    string StatusKey,
    // The time the status line names: when the pause ends, the next break, the start of the next working day.
    DateTimeOffset? StatusTime,
    // The kind of the next break (Running only), so the line can name it.
    NudgeKind? NextKind,
    // The reason text of the hold the status line names (OtherHold only).
    string? StatusReason,
    // Holds the status line does not name: "+N more", the tooltip lists their reasons.
    int MoreHolds,
    IReadOnlyList<string> MoreReasons,
    DayAction PrimaryAction,
    bool ShowNextUpLine,
    bool ShowActionsBar,
    bool ShowEmptyState,
    DayControl StretchNow,
    DayControl EyeBreakNow,
    // Quick-panel tile and tray menu entry: Pause 30 min, Resume or End focus.
    DayControl PauseResume,
    DayControl Resume,
    DayControl EndFocus,
    // Open settings (all reminders off) or Change hours (outside working hours).
    DayControl SettingsAction,
    DayControl EmptyStretch)
{
    public const string BreakShowingReason = "Day_Disabled_BreakShowing";

    public static DayState Evaluate(DayInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var holds = input.Holds ?? [];
        var manual = holds.FirstOrDefault(h => h.Source == "manual");
        var focus = holds.FirstOrDefault(h => h.Source == "focus");
        var call = holds.FirstOrDefault(h => h.Source == "call");
        var dnd = holds.FirstOrDefault(h => h.Source == "dnd");
        var full = holds.FirstOrDefault(h => h.Source == "fullscreen");

        DayKind kind;
        DayHold? named = null;
        if (input.NudgeShowing) kind = DayKind.NudgeShowing;
        else if (!input.AnyReminderOn) kind = DayKind.AllOff;
        else if (manual is not null) { kind = DayKind.Paused; named = manual; }
        else if (focus is not null) { kind = DayKind.Focus; named = focus; }
        else if (!input.WorkingNow) kind = DayKind.OutsideHours;
        else if (call is not null) { kind = DayKind.InCall; named = call; }
        else if (dnd is not null) { kind = DayKind.DoNotDisturb; named = dnd; }
        else if (full is not null) { kind = DayKind.FullScreen; named = full; }
        else if (holds.Count > 0) { kind = DayKind.OtherHold; named = holds[0]; }
        else kind = DayKind.Running;

        var more = holds.Where(h => !ReferenceEquals(h, named)).Select(h => h.Reason).ToList();

        var (statusKey, statusTime, statusReason) = kind switch
        {
            DayKind.NudgeShowing => ("Day_Status_NudgeShowing", (DateTimeOffset?)null, (string?)null),
            DayKind.AllOff => ("Today_Status_NoNudges", null, null),
            DayKind.Paused => ("Home_PausedUntil", manual!.Until, null),
            DayKind.Focus => ("Today_Status_Focus", focus!.Until, null),
            DayKind.OutsideHours => ("Day_Status_OffDuty", input.NextWorkStart, null),
            DayKind.InCall => ("Day_Status_InCall", null, null),
            DayKind.DoNotDisturb => ("Day_Status_Dnd", null, null),
            DayKind.FullScreen => ("Day_Status_FullScreen", null, null),
            DayKind.OtherHold => ("Home_Held", null, named!.Reason),
            _ => input.NextDue is null ? ("Home_NextNothing", null, null) : ("Home_NextLine", input.NextDue.Value.At, null),
        };

        var paused = manual is not null;
        var focusing = focus is not null && !paused;
        var showing = input.NudgeShowing;
        var done = Math.Max(0, input.StretchesToday) + Math.Max(0, input.EyeBreaksToday) + Math.Max(0, input.WalksToday);
        var showEmpty = done == 0;

        var primary = kind switch
        {
            DayKind.Running => DayAction.StretchNow,
            DayKind.Paused => DayAction.Resume,
            DayKind.Focus => DayAction.EndFocus,
            DayKind.AllOff => DayAction.OpenSettings,
            DayKind.OutsideHours => DayAction.ChangeHours,
            _ => DayAction.None,
        };

        DayControl BreakNow(string labelKey, bool canBePrimary) => showing
            ? DayControl.Disabled(BreakShowingReason, labelKey)
            : DayControl.Active(labelKey, isPrimary: canBePrimary && primary == DayAction.StretchNow);

        // The quick panel shows one primary at a time; on the Today page the empty-day Stretch button takes it.
        var emptyStretchWins = showEmpty && !showing;
        var resume = paused ? DayControl.Active("Common_Resume", isPrimary: !emptyStretchWins) : DayControl.Hidden;
        var endFocus = focusing ? DayControl.Active("Today_EndFocus", isPrimary: !emptyStretchWins) : DayControl.Hidden;
        var settings = kind switch
        {
            DayKind.AllOff => DayControl.Active("Home_OpenSettings.Content", isPrimary: !emptyStretchWins),
            DayKind.OutsideHours => DayControl.Active("Day_Action_ChangeHours", isPrimary: !emptyStretchWins),
            _ => DayControl.Hidden,
        };

        DayControl pauseResume;
        if (paused) pauseResume = DayControl.Active("Common_Resume", isPrimary: true);
        else if (focusing) pauseResume = DayControl.Active("Today_EndFocus", isPrimary: true);
        else if (kind is DayKind.AllOff or DayKind.OutsideHours) pauseResume = DayControl.Hidden;
        else pauseResume = DayControl.Active("Common_Pause30");

        return new DayState(
            Kind: kind,
            StatusKey: statusKey,
            StatusTime: statusTime,
            NextKind: kind == DayKind.Running ? input.NextDue?.Kind : null,
            StatusReason: statusReason,
            MoreHolds: more.Count,
            MoreReasons: more,
            PrimaryAction: primary,
            ShowNextUpLine: input.NextDue is not null && kind is not (DayKind.AllOff or DayKind.OutsideHours or DayKind.Running),
            ShowActionsBar: resume.Visible || endFocus.Visible || settings.Visible,
            ShowEmptyState: showEmpty,
            StretchNow: BreakNow("Palette_Stretch", canBePrimary: true),
            EyeBreakNow: BreakNow("Palette_Eye", canBePrimary: false),
            PauseResume: pauseResume,
            Resume: resume,
            EndFocus: endFocus,
            SettingsAction: settings,
            EmptyStretch: showEmpty
                ? (showing ? DayControl.Disabled(BreakShowingReason, "Palette_Stretch") : DayControl.Active("Palette_Stretch", isPrimary: true))
                : DayControl.Hidden);
    }
}

// The entries of the tray right-click menu, for the route table and its walk test.
public static class TrayMenuItems
{
    public static readonly IReadOnlyList<string> All =
    [
        "OpenMainButton", "StretchNowButton", "PauseExpander", "ResumeButton", "StyleExpander",
        "AnimateIconToggle", "CrashReportsToggle", "SendFeedbackButton", "SettingsButton", "ExitButton",
    ];
}
