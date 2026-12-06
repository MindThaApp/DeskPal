using System.Text.Json;
using System.Text.Json.Serialization;

namespace DeskPal.Core;

// Export and import of the user's preferences as a JSON file. Only portable preferences travel: the licence record,
// language (needs a restart), pending revert state, and Automation Portal sharing and approvals stay on the machine.
public static class SettingsTransfer
{
    public const string FormatName = "deskpal-settings";
    public const int FormatVersion = 1;
    public const int MaxFileBytes = 256 * 1024;

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private sealed class Document
    {
        public string? Format { get; set; }
        public int Version { get; set; }
        public Portable? Settings { get; set; }
    }

    private sealed class Portable
    {
        public bool MovementEnabled { get; set; } = true;
        public int StretchMinutes { get; set; } = DeskPalSettings.RecommendedMovementMinutes;
        public bool EyesEnabled { get; set; } = true;
        public int EyesMinutes { get; set; } = DeskPalSettings.RecommendedEyesMinutes;
        public WaterMode Water { get; set; } = WaterMode.WithBreaks;
        public int WaterGoalMl { get; set; } = DeskPalSettings.RecommendedWaterGoalMl;
        public int WalkAfterStretches { get; set; } = DeskPalSettings.RecommendedWalkAfter;
        public bool SitStandEnabled { get; set; }
        public int SitStandMinutes { get; set; } = DeskPalSettings.RecommendedSitStandMinutes;
        public WorkingHours? WorkingHours { get; set; } = new();
        public string? AvatarStyle { get; set; } = "flat";
        public bool UseNudgeCard { get; set; } = true;
        public int HideNudgeSeconds { get; set; } = DeskPalSettings.RecommendedHideNudgeSeconds;
        public bool AnimateTray { get; set; } = true;
        public bool InteractionSounds { get; set; } = true;
        public CrashReportingMode CrashReports { get; set; } = CrashReportingMode.Always;
        public LookSettings? Look { get; set; } = new();
        public AppearanceSettings? Appearance { get; set; } = new();
        public TrayTileSettings? TrayTiles { get; set; } = new();
        public StretchWithBloopSettings? StretchWithBloop { get; set; } = new();
    }

    public static string Export(DeskPalSettings s) => JsonSerializer.Serialize(new Document
    {
        Format = FormatName,
        Version = FormatVersion,
        Settings = new Portable
        {
            MovementEnabled = s.MovementEnabled, StretchMinutes = s.StretchMinutes, EyesEnabled = s.EyesEnabled, EyesMinutes = s.EyesMinutes,
            Water = s.Water, WaterGoalMl = s.WaterGoalMl, WalkAfterStretches = s.WalkAfterStretches,
            SitStandEnabled = s.SitStandEnabled, SitStandMinutes = s.SitStandMinutes, WorkingHours = s.WorkingHours,
            AvatarStyle = s.AvatarStyle, UseNudgeCard = s.UseNudgeCard, HideNudgeSeconds = s.HideNudgeSeconds,
            AnimateTray = s.AnimateTray, InteractionSounds = s.InteractionSounds, CrashReports = s.CrashReports,
            Look = s.Look, Appearance = s.Appearance, TrayTiles = s.TrayTiles, StretchWithBloop = s.StretchWithBloop,
        },
    }, Options);

    /// <summary>
    /// Parses and checks an exported file without touching anything. On success <paramref name="candidate"/> is a copy of
    /// <paramref name="current"/> with the imported preferences applied and repaired (clamped like a loaded file);
    /// the caller then copies it over the live settings with <see cref="CopyPortable"/>. On failure nothing changed.
    /// </summary>
    public static bool TryImport(string json, DeskPalSettings current, out DeskPalSettings candidate)
    {
        candidate = new DeskPalSettings();
        if (string.IsNullOrWhiteSpace(json) || json.Length > MaxFileBytes) return false;
        Document? doc;
        try { doc = JsonSerializer.Deserialize<Document>(json, Options); }
        catch (Exception ex) when (ex is JsonException or NotSupportedException) { return false; }
        if (doc is not { Settings: { } p } || doc.Format != FormatName || doc.Version < 1 || doc.Version > FormatVersion) return false;
        if (!Enum.IsDefined(p.Water) || !Enum.IsDefined(p.CrashReports)) return false;
        if (p.WorkingHours?.Days is null) return false;

        candidate = new DeskPalSettings();
        CopyPortable(current, candidate);
        candidate.MovementEnabled = p.MovementEnabled; candidate.StretchMinutes = p.StretchMinutes;
        candidate.EyesEnabled = p.EyesEnabled; candidate.EyesMinutes = p.EyesMinutes;
        candidate.Water = p.Water; candidate.WaterGoalMl = p.WaterGoalMl; candidate.WalkAfterStretches = p.WalkAfterStretches;
        candidate.SitStandEnabled = p.SitStandEnabled; candidate.SitStandMinutes = p.SitStandMinutes;
        candidate.WorkingHours = p.WorkingHours;
        candidate.AvatarStyle = p.AvatarStyle is "flat" or "soft3d" or "3d" ? p.AvatarStyle : "flat";
        candidate.UseNudgeCard = p.UseNudgeCard; candidate.HideNudgeSeconds = p.HideNudgeSeconds;
        candidate.AnimateTray = p.AnimateTray; candidate.InteractionSounds = p.InteractionSounds;
        candidate.CrashReports = p.CrashReports;
        candidate.Look = p.Look ?? new(); candidate.Appearance = p.Appearance ?? new();
        candidate.TrayTiles = p.TrayTiles ?? new(); candidate.StretchWithBloop = p.StretchWithBloop ?? new();
        candidate.Migrate();
        return true;
    }

    /// <summary>Copies the portable preferences from one settings object to another.</summary>
    public static void CopyPortable(DeskPalSettings from, DeskPalSettings to)
    {
        to.MovementEnabled = from.MovementEnabled; to.StretchMinutes = from.StretchMinutes;
        to.EyesEnabled = from.EyesEnabled; to.EyesMinutes = from.EyesMinutes;
        to.Water = from.Water; to.WaterGoalMl = from.WaterGoalMl; to.WalkAfterStretches = from.WalkAfterStretches;
        to.SitStandEnabled = from.SitStandEnabled; to.SitStandMinutes = from.SitStandMinutes;
        to.WorkingHours = from.WorkingHours; to.AvatarStyle = from.AvatarStyle;
        to.UseNudgeCard = from.UseNudgeCard; to.HideNudgeSeconds = from.HideNudgeSeconds;
        to.AnimateTray = from.AnimateTray; to.InteractionSounds = from.InteractionSounds;
        to.CrashReports = from.CrashReports;
        to.Look = from.Look; to.Appearance = from.Appearance; to.TrayTiles = from.TrayTiles; to.StretchWithBloop = from.StretchWithBloop;
    }
}
