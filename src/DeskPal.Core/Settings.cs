namespace DeskPal.Core;

public sealed class WorkingHours
{
    public DayOfWeek[] Days { get; set; } =
        [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];
    public TimeOnly Start { get; set; } = new(9, 0);
    public TimeOnly End { get; set; } = new(17, 30);
}

public enum WaterMode { WithBreaks, Hourly, Off }

public sealed class DeskPalSettings
{
    public const int CurrentVersion = 4;

    public const int RecommendedMovementMinutes = 30;
    public const int MovementMin = 15;
    public const int MovementMax = 120;
    public const int RecommendedEyesMinutes = 20;
    public const int RecommendedWalkAfter = 3;
    public const int RecommendedSitStandMinutes = 30;
    public const int HourlyWaterMinutes = 60;
    public static readonly int[] MovementChoices = [20, 30, 45, 60];
    public static readonly int[] EyesChoices = [20, 30];
    public static readonly int[] WalkChoices = [2, 3, 4];
    public static readonly int[] SitStandChoices = [30, 45, 60];
    public const int RecommendedWaterGoalMl = 2000;
    public static readonly int[] WaterGoalChoices = [1500, 2000, 2500, 3000];
    public const int RecommendedHideNudgeSeconds = 20;
    public static readonly int[] HideNudgeChoices = [10, 20, 30, 60];

    // 0 means the file was written before versions existed.
    public int SettingsVersion { get; set; }

    public bool MovementEnabled { get; set; } = true;
    public int StretchMinutes { get; set; } = RecommendedMovementMinutes;
    public bool EyesEnabled { get; set; } = true;
    public int EyesMinutes { get; set; } = RecommendedEyesMinutes;
    public WaterMode Water { get; set; } = WaterMode.WithBreaks;
    // Daily water goal in ml for the tray panel ring; files from before this existed load as the default.
    public int WaterGoalMl { get; set; } = RecommendedWaterGoalMl;
    // Completed stretches before a walk replaces the next one; 0 turns the walk off.
    public int WalkAfterStretches { get; set; } = RecommendedWalkAfter;
    public bool SitStandEnabled { get; set; }
    public int SitStandMinutes { get; set; } = RecommendedSitStandMinutes;

    public WorkingHours WorkingHours { get; set; } = new();
    public string AvatarStyle { get; set; } = "flat";
    // BCP-47 tag of the display language; empty follows Windows.
    public string Language { get; set; } = "";
    // Set while a language switch is unconfirmed: the tag to go back to (empty = follow Windows) and when the switch happened.
    // Both null when nothing is pending, which is also how files from before this existed load.
    public string? PendingLanguageRevert { get; set; }
    public DateTimeOffset? PendingLanguageRevertAt { get; set; }
    // The prompt wording in the previous language, captured while that language was still running.
    public LanguagePromptText? PendingLanguageRevertText { get; set; }

    // Growth stage of the 3D Sprout on Home (1 to 4). Fixed at 2 until growth is tracked.
    public int SproutStage { get; set; } = 2;
    public bool UseNudgeCard { get; set; } = true;
    // How long a reminder card stays up with nobody using it before it hides by itself.
    public int HideNudgeSeconds { get; set; } = RecommendedHideNudgeSeconds;
    public bool AnimateTray { get; set; } = true;
    public bool InteractionSounds { get; set; } = true;
    public CrashReportingMode CrashReports { get; set; } = CrashReportingMode.Always;
    // Set while reports are off only because the saved choice could not be read. Saved, so Settings can still say so after a restart.
    public CrashChoiceGap CrashChoiceGap { get; set; }
    // Set once when an older "ask first" setting moved to On: Home shows the one-time note with the untick option until dismissed.
    public bool CrashNoticePending { get; set; }

    // Automation Portal: both off until the user turns them on.
    public const int MaxApprovedApps = 20;
    public bool ShareEventsWithAutomationPortal { get; set; }
    public bool AllowExternalControl { get; set; }
    // Apps the user allowed once to change Desk Pal over the control pipe: "pkg:<package family>" or a full exe path.
    public List<string> ApprovedControlApps { get; set; } = [];

    // Desk Pal Evolution (Pro): trial start and the cached Store answer. See ProLicence.
    public ProLicenceRecord Pro { get; set; } = new();

    // Bloop and Sprout customisation (Pro). Kept when Pro lapses; read through CharacterLook.Effective.
    public LookSettings Look { get; set; } = new();

    // Settings > Appearance: theme, accent, material, corners, density, text size, motion.
    public AppearanceSettings Appearance { get; set; } = new();

    // Tray pop-up tiles: which ones show, their order and the grid size.
    public TrayTileSettings TrayTiles { get; set; } = new();


    public int MovementMinutes => Math.Clamp(StretchMinutes, MovementMin, MovementMax);

    public bool IsScheduled(NudgeKind kind) => kind switch
    {
        NudgeKind.Stretch => MovementEnabled,
        NudgeKind.Eyes => EyesEnabled,
        NudgeKind.Water => Water == WaterMode.Hourly || (Water == WaterMode.WithBreaks && MovementEnabled),
        _ => false,
    };

    public TimeSpan IntervalFor(NudgeKind kind) => TimeSpan.FromMinutes(kind switch
    {
        NudgeKind.Stretch or NudgeKind.Walk => MovementMinutes,
        NudgeKind.Eyes => EyesMinutes == 30 ? 30 : RecommendedEyesMinutes,
        NudgeKind.Water => Water == WaterMode.Hourly ? HourlyWaterMinutes : MovementMinutes,
        _ => RecommendedMovementMinutes,
    });

    // The user's own choice, from the setup, the tray menu or Settings.
    public void ChooseCrashReports(bool on)
    {
        CrashReports = on ? CrashReportingMode.Always : CrashReportingMode.Never;
        CrashChoiceGap = CrashChoiceGap.None;
    }

    // Brings a loaded file up to date and repairs out-of-range values. Returns true when something changed.
    public bool Migrate()
    {
        var changed = false;
        // Desk Pal's own colour (Midnight Ink) is the new default accent. A file still on "Windows accent" moves to it once, also
        // when an older version saved it again; the choice stays one click away in Settings > Appearance.
        if (Appearance is { Accent: AccentChoice.Windows } && (SettingsVersion < 4 || Appearance.AccentFromOldFile))
        {
            Appearance.Accent = AccentChoice.MidnightInk;
            changed = true;
        }
        if (SettingsVersion < CurrentVersion)
        {
            // The old default was 40; whether the user chose it cannot be told, so it moves to 30 once.
            if (StretchMinutes == 40) StretchMinutes = RecommendedMovementMinutes;
            // Crash reports are on by default. A file still on the old "ask first" default never chose; it moves to On and
            // is told once. An explicit Always or Never stays as it was.
            if (CrashReports == CrashReportingMode.Ask) { CrashReports = CrashReportingMode.Always; CrashNoticePending = true; }
            SettingsVersion = CurrentVersion;
            changed = true;
        }
        var movement = MovementMinutes;
        if (StretchMinutes != movement) { StretchMinutes = movement; changed = true; }
        if (Array.IndexOf(EyesChoices, EyesMinutes) < 0) { EyesMinutes = RecommendedEyesMinutes; changed = true; }
        if (WalkAfterStretches != 0 && Array.IndexOf(WalkChoices, WalkAfterStretches) < 0) { WalkAfterStretches = RecommendedWalkAfter; changed = true; }
        if (Array.IndexOf(SitStandChoices, SitStandMinutes) < 0) { SitStandMinutes = RecommendedSitStandMinutes; changed = true; }
        if (Array.IndexOf(HideNudgeChoices, HideNudgeSeconds) < 0) { HideNudgeSeconds = RecommendedHideNudgeSeconds; changed = true; }
        if (!Enum.IsDefined(Water)) { Water = WaterMode.WithBreaks; changed = true; }
        if (Array.IndexOf(WaterGoalChoices, WaterGoalMl) < 0) { WaterGoalMl = RecommendedWaterGoalMl; changed = true; }
        if (Language is null) { Language = ""; changed = true; }
        if (Pro is null) { Pro = new(); changed = true; }
        if (Appearance is null) { Appearance = new(); changed = true; }
        if (TrayTiles is null) { TrayTiles = new(); changed = true; }
        if (TrayTiles.Clamp()) changed = true;
        if (Appearance.Clamp()) changed = true;
        var apps = (ApprovedControlApps ?? [])
            .Where(a => !string.IsNullOrWhiteSpace(a) && a.Length <= 1024)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(MaxApprovedApps)
            .ToList();
        if (ApprovedControlApps is null || apps.Count != ApprovedControlApps.Count) { ApprovedControlApps = apps; changed = true; }
        return changed;
    }

    // What ResetRemindersToRecommended sets.
    public static readonly string[] ReminderSettings =
    [
        nameof(MovementEnabled), nameof(StretchMinutes), nameof(EyesEnabled), nameof(EyesMinutes), nameof(Water),
        nameof(WaterGoalMl), nameof(WalkAfterStretches), nameof(SitStandEnabled), nameof(SitStandMinutes),
    ];

    public void ResetRemindersToRecommended()
    {
        MovementEnabled = true;
        StretchMinutes = RecommendedMovementMinutes;
        EyesEnabled = true;
        EyesMinutes = RecommendedEyesMinutes;
        Water = WaterMode.WithBreaks;
        WaterGoalMl = RecommendedWaterGoalMl;
        WalkAfterStretches = RecommendedWalkAfter;
        SitStandEnabled = false;
        SitStandMinutes = RecommendedSitStandMinutes;
    }
}

public sealed class DeskPalState
{
    // Raise this when an older build must not save over the file (see StateFile). Files from before this existed are version 1.
    public const int CurrentVersion = 1;

    public int StateVersion { get; set; } = CurrentVersion;
    // Fields this build does not know, kept when the state is saved.
    [System.Text.Json.Serialization.JsonExtensionData]
    public Dictionary<string, System.Text.Json.JsonElement>? Extra { get; set; }

    public List<Hold> Holds { get; set; } = [];
    public int StretchesCompleted { get; set; }
    public string? LastStretchId { get; set; }
    public DateOnly CountersDate { get; set; }
    public int StretchesToday { get; set; }
    public int EyeBreaksToday { get; set; }
    public int WalksToday { get; set; }
    // Water logged today, in ml; files from before this existed load as 0.
    public int WaterMlToday { get; set; }
    // Total care points earned (see NudgeReward); files from before this existed load as 0.
    public int CarePoints { get; set; }
    // Daily history, best streaks and weekly recap bookkeeping; files from before this existed load empty.
    public StreakBook Streaks { get; set; } = new();
    // Today's answered breaks and finished holds for the day ribbon; files from before this existed load empty.
    public List<BreakLogEntry> BreakLog { get; set; } = [];
    public List<HoldSpan> HoldSpans { get; set; } = [];
    // When each running hold began (for the ribbon's hatched span).
    public Dictionary<string, DateTimeOffset> HoldStarts { get; set; } = [];
    public MainWindowUi Ui { get; set; } = new();
}

// Main window bits that live in state.json next to the counters; the app copies them onto every snapshot it saves.
public sealed class MainWindowUi
{
    // Fills in what was saved when the state could only be read after the start; what happened since then stays.
    public void TakeFrom(MainWindowUi saved)
    {
        FirstRunShown |= saved.FirstRunShown;
        CloseHintShown |= saved.CloseHintShown;
        DiscoverTipSeen |= saved.DiscoverTipSeen;
        if (string.IsNullOrEmpty(WhatsNewSeen)) WhatsNewSeen = saved.WhatsNewSeen ?? "";
        if (Width == 0) (X, Y, Width, Height) = (saved.X, saved.Y, saved.Width, saved.Height);
        Extra ??= saved.Extra;
    }

    public bool FirstRunShown { get; set; }
    public bool CloseHintShown { get; set; }
    // The one-time tip about search, longer pauses and the water card has been dismissed.
    public bool DiscoverTipSeen { get; set; }
    // The version whose What's new was last shown; empty until the first run has finished.
    public string WhatsNewSeen { get; set; } = "";
    public int X { get; set; }
    public int Y { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    // Fields this build does not know, kept when the state is saved.
    [System.Text.Json.Serialization.JsonExtensionData]
    public Dictionary<string, System.Text.Json.JsonElement>? Extra { get; set; }
}

// Numbers for the hand-logged water count shown on the tray panel.
public static class WaterTracking
{
    public const int GlassMl = 250;
    public const int MinLogMl = 50;
    public const int MaxLogMl = 1000;
    public const int DayCapMl = 10_000;
}
