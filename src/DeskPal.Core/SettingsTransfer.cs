using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace DeskPal.Core;

public enum ImportOutcome { Applied, NotSaved, Failed, RollbackFailed }

// Export and import of the user's preferences as a JSON file. Only portable preferences travel: the licence record,
// language (needs a restart), pending revert state, and Automation Portal sharing and approvals stay on the machine.
public static class SettingsTransfer
{
    public const string FormatName = "deskpal-settings";
    public const int FormatVersion = 1;
    public const int MaxFileBytes = 256 * 1024;
    public const int MaxBackups = 5;
    private const int MaxLookText = 32;
    private const int MaxTileIds = 16;
    private const int MaxTileIdText = 32;
    private const string BackupPrefix = "settings.before-import-";

    private static readonly Regex BackupName = new(@"^settings\.before-import-([0-9]{8}-[0-9]{6})(?:-([0-9]{1,3}))?\.json$",
        RegexOptions.CultureInvariant);

    private static readonly UTF8Encoding Utf8 = new(false);

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        MaxDepth = 16,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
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
        public LookSettings? Look { get; set; }
        public AppearanceSettings? Appearance { get; set; }
        public TrayTileSettings? TrayTiles { get; set; }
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
            Look = s.Look, Appearance = s.Appearance, TrayTiles = s.TrayTiles,
        },
    }, Options);

    /// <summary>
    /// Parses and checks an exported file without touching anything. On success <paramref name="candidate"/> is a copy of
    /// <paramref name="current"/> with the imported preferences applied and repaired; the caller then applies it with
    /// <see cref="Apply"/>. Crash reporting never becomes less restrictive than <paramref name="current"/>, and the Pro
    /// look (colour, hat, pot) is only taken while <paramref name="proUnlocked"/>. On failure nothing changed.
    /// </summary>
    public static bool TryImport(string json, DeskPalSettings current, out DeskPalSettings candidate, bool proUnlocked = false)
    {
        candidate = new DeskPalSettings();
        if (string.IsNullOrWhiteSpace(json) || json.Length > MaxFileBytes) return false;
        Document? doc;
        try { doc = JsonSerializer.Deserialize<Document>(json, Options); }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or ArgumentException or FormatException) { return false; }
        if (doc is not { Settings: { } p } || doc.Format != FormatName || doc.Version < 1 || doc.Version > FormatVersion) return false;
        if (!Enum.IsDefined(p.Water) || !Enum.IsDefined(p.CrashReports)) return false;
        if (!TryWorkingHours(p.WorkingHours, out var hours)) return false;
        if (!TryLook(p.Look, out var look)) return false;
        if (!TryTiles(p.TrayTiles, out var tiles)) return false;

        candidate = new DeskPalSettings();
        CopyPortable(Snapshot(current), candidate);
        candidate.MovementEnabled = p.MovementEnabled; candidate.StretchMinutes = p.StretchMinutes;
        candidate.EyesEnabled = p.EyesEnabled; candidate.EyesMinutes = p.EyesMinutes;
        candidate.Water = p.Water; candidate.WaterGoalMl = p.WaterGoalMl; candidate.WalkAfterStretches = p.WalkAfterStretches;
        candidate.SitStandEnabled = p.SitStandEnabled; candidate.SitStandMinutes = p.SitStandMinutes;
        candidate.WorkingHours = hours;
        candidate.AvatarStyle = p.AvatarStyle is "flat" or "soft3d" or "3d" ? p.AvatarStyle : "flat";
        candidate.UseNudgeCard = p.UseNudgeCard; candidate.HideNudgeSeconds = p.HideNudgeSeconds;
        candidate.AnimateTray = p.AnimateTray; candidate.InteractionSounds = p.InteractionSounds;
        // Privacy opt-out: an import may turn crash reports off, never on. The retired "ask first" counts as off.
        candidate.CrashReports = current.CrashReports == CrashReportingMode.Never || p.CrashReports != CrashReportingMode.Always
            ? CrashReportingMode.Never
            : current.CrashReports;
        // A section missing from the file keeps the current values.
        var kept = Snapshot(current);
        candidate.Look = p.Look is null ? kept.Look : proUnlocked ? look : new LookSettings
        {
            BloopColour = current.Look?.BloopColour ?? "", Hat = current.Look?.Hat ?? "", Pot = current.Look?.Pot ?? "",
            Character = look.Character,
        };
        candidate.Appearance = p.Appearance is null ? kept.Appearance : CopyOf(p.Appearance);
        candidate.TrayTiles = p.TrayTiles is null ? kept.TrayTiles : tiles;
        // An export always comes from current settings: skip the one-time file upgrades, keep the range repairs.
        candidate.SettingsVersion = DeskPalSettings.CurrentVersion;
        candidate.Migrate();
        return true;
    }

    private static bool TryWorkingHours(WorkingHours? w, out WorkingHours hours)
    {
        hours = new WorkingHours();
        if (w?.Days is not { } days || days.Length > 7) return false;
        if (days.Any(d => !Enum.IsDefined(d)) || days.Distinct().Count() != days.Length) return false;
        if (w.End <= w.Start) return false;
        hours = new WorkingHours { Days = [.. days], Start = w.Start, End = w.End };
        return true;
    }

    private static bool TryLook(LookSettings? l, out LookSettings look)
    {
        look = new LookSettings();
        if (l is null) return true;
        if (!TryName<BloopColour>(l.BloopColour, out var colour) || !TryName<BloopHat>(l.Hat, out var hat)
            || !TryName<PotStyle>(l.Pot, out var pot) || !TryName<PalCharacter>(l.Character, out var character)) return false;
        look = new LookSettings { BloopColour = colour, Hat = hat, Pot = pot, Character = character };
        return true;
    }

    // Empty, or exactly one of the enum's names (any case); returns the canonical name. Numbers and anything else fail.
    private static bool TryName<T>(string? text, out string name) where T : struct, Enum
    {
        name = "";
        if (string.IsNullOrEmpty(text)) return true;
        if (text.Length > MaxLookText) return false;
        var match = Enum.GetNames<T>().FirstOrDefault(n => string.Equals(n, text, StringComparison.OrdinalIgnoreCase));
        if (match is null) return false;
        name = match;
        return true;
    }

    private static bool TryTiles(TrayTileSettings? t, out TrayTileSettings tiles)
    {
        tiles = new TrayTileSettings();
        if (t is null) return true;
        if (!ValidIds(t.Order) || !ValidIds(t.Hidden)) return false;
        tiles = new TrayTileSettings { Order = [.. t.Order ?? []], Hidden = [.. t.Hidden ?? []], Columns = t.Columns, Rows = t.Rows };
        tiles.Clamp();
        return true;

        static bool ValidIds(List<string>? ids) => ids is null || (ids.Count <= MaxTileIds && ids.All(id => id is { Length: > 0 and <= MaxTileIdText }));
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
        to.Look = from.Look; to.Appearance = from.Appearance; to.TrayTiles = from.TrayTiles;
    }

    /// <summary>A deep copy of the portable preferences, independent of later changes to <paramref name="s"/>.</summary>
    public static DeskPalSettings Snapshot(DeskPalSettings s)
    {
        var copy = new DeskPalSettings { SettingsVersion = s.SettingsVersion };
        CopyPortable(s, copy);
        var w = s.WorkingHours ?? new();
        copy.WorkingHours = new WorkingHours { Days = [.. w.Days ?? []], Start = w.Start, End = w.End };
        var l = s.Look ?? new();
        copy.Look = new LookSettings { BloopColour = l.BloopColour, Hat = l.Hat, Pot = l.Pot, Character = l.Character };
        copy.Appearance = CopyOf(s.Appearance ?? new());
        var t = s.TrayTiles ?? new();
        copy.TrayTiles = new TrayTileSettings { Order = [.. t.Order ?? []], Hidden = [.. t.Hidden ?? []], Columns = t.Columns, Rows = t.Rows };
        return copy;
    }

    private static AppearanceSettings CopyOf(AppearanceSettings a)
    {
        var copy = new AppearanceSettings
        {
            Theme = a.Theme, Accent = a.Accent, Material = a.Material, Corners = a.Corners,
            Density = a.Density, TextStep = a.TextStep, Motion = a.Motion,
        };
        copy.Clamp();
        return copy;
    }

    /// <summary>
    /// Applies a checked candidate to the live settings and saves through <paramref name="commit"/> (false = not saved).
    /// If the save fails or anything throws, the previous preferences are put back and committed again, so the live
    /// settings end as they were.
    /// </summary>
    public static ImportOutcome Apply(DeskPalSettings live, DeskPalSettings candidate, Func<bool> commit, out Exception? error,
        Func<bool>? saveSucceeded = null)
    {
        error = null;
        var before = Snapshot(live);
        ImportOutcome outcome;
        try
        {
            CopyPortable(candidate, live);
            if (commit()) return ImportOutcome.Applied;
            outcome = ImportOutcome.NotSaved;
        }
        catch (Exception ex)
        {
            error = ex;
            // The file already holds the import: a later step failing must not undo the live values.
            if (saveSucceeded?.Invoke() == true) return ImportOutcome.Applied;
            outcome = ImportOutcome.Failed;
        }
        CopyPortable(before, live);
        var restored = false;
        try { restored = commit(); }
        catch (Exception ex)
        {
            error ??= ex;
            restored = saveSucceeded?.Invoke() == true;
        }
        // NotSaved means the import never reached the file, so a failed rollback save leaves nothing inconsistent.
        return restored || outcome == ImportOutcome.NotSaved ? outcome : ImportOutcome.RollbackFailed;
    }

    /// <summary>Reads at most <see cref="MaxFileBytes"/> of UTF-8 text; null when the stream is larger or not valid UTF-8.</summary>
    public static async Task<string?> ReadLimitedAsync(Stream stream)
    {
        var buffer = new byte[MaxFileBytes + 1];
        var total = 0;
        int n;
        while (total < buffer.Length && (n = await stream.ReadAsync(buffer.AsMemory(total, buffer.Length - total))) > 0) total += n;
        if (total > MaxFileBytes) return null;
        var start = total >= 3 && buffer[0] == 0xEF && buffer[1] == 0xBB && buffer[2] == 0xBF ? 3 : 0;
        try { return new UTF8Encoding(false, true).GetString(buffer, start, total - start); }
        catch (DecoderFallbackException) { return null; }
    }

    /// <summary>
    /// Keeps the given preferences in a new app-owned file next to <paramref name="settingsPath"/>
    /// (settings.before-import-yyyyMMdd-HHmmss.json, never replacing a file). When the newest existing backup holds
    /// exactly the same bytes, nothing is written and that file's path is returned. Call <see cref="PruneBackups(string)"/>
    /// only after a successful import. Returns the backup's path.
    /// </summary>
    public static string WriteBackup(string settingsPath, DeskPalSettings snapshot, DateTime now)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(settingsPath)) ?? throw new IOException("settings folder unknown");
        var bytes = Utf8.GetBytes(Export(snapshot));
        var stamp = now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        var newest = BackupsNewestFirst(dir).FirstOrDefault();
        if (newest is not null && IsSameContent(newest, bytes)) return newest;
        for (var i = 1; i <= 999; i++)
        {
            var path = Path.Combine(dir, i == 1 ? $"{BackupPrefix}{stamp}.json" : $"{BackupPrefix}{stamp}-{i}.json");
            if (File.Exists(path)) continue;
            FileStream fs;
            try { fs = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None); }
            catch (IOException) when (File.Exists(path)) { continue; }
            try
            {
                using (fs) { fs.Write(bytes); fs.Flush(true); }
            }
            catch
            {
                // Only the file this call just created (CreateNew) is removed.
                try { File.Delete(path); } catch (Exception) { }
                throw;
            }
            return path;
        }
        throw new IOException("no free backup name");
    }

    private static List<string> BackupsNewestFirst(string dir) =>
        Directory.EnumerateFiles(dir, BackupPrefix + "*.json")
            .Select(p => (Path: p, Match: BackupName.Match(Path.GetFileName(p))))
            .Where(x => x.Match.Success)
            .OrderByDescending(x => x.Match.Groups[1].Value, StringComparer.Ordinal)
            .ThenByDescending(x => x.Match.Groups[2].Success ? int.Parse(x.Match.Groups[2].Value, CultureInfo.InvariantCulture) : 1)
            .Select(x => x.Path)
            .ToList();

    private static bool IsOwnFormat(string path) =>
        SettingsFile.TryReadVersion(path, nameof(Document.Version), out var version) && !(version > FormatVersion);

    private static bool IsSameContent(string path, byte[] bytes)
    {
        try
        {
            if (new FileInfo(path).Length != bytes.Length) return false;
            return File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>
    /// Deletes all but the <see cref="MaxBackups"/> newest files with exactly the backup name pattern. A backup from a newer
    /// Desk Pal, or one that cannot be read to tell, is never deleted and does not count.
    /// </summary>
    public static void PruneBackups(string settingsPath)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(settingsPath));
        if (dir is null) return;
        foreach (var path in BackupsNewestFirst(dir).Where(IsOwnFormat).Skip(MaxBackups))
        {
            try { File.Delete(path); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>
    /// Writes an export to the file the user picked. The text goes to a new temp file first. A missing file is created by
    /// moving it into place without overwriting; an empty regular file (made by the picker) is swapped for it; a link or a file
    /// that has content is never touched and a numbered neighbour "name (2).json" is used. Returns the path written.
    /// </summary>
    public static string WriteExportFile(string path, string json) => WriteExportFile(path, json, null);

    /// <param name="beforeSwap">Tests only: runs between the last check and the swap.</param>
    public static string WriteExportFile(string path, string json, Action? beforeSwap)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new IOException("no file path");
        path = Path.GetFullPath(path);
        var dir = Path.GetDirectoryName(path) ?? throw new IOException("no folder");
        var bytes = Utf8.GetBytes(json);

        var stem = Path.GetFileNameWithoutExtension(path);
        var ext = Path.GetExtension(path);
        var temp = Path.Combine(dir, $"{stem}.{Guid.NewGuid().ToString("N")[..8]}.tmp");
        var created = false;
        try
        {
            using (var fs = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                fs.Write(bytes);
                fs.Flush(true);
            }
            if (TryReplaceEmpty(temp, path, beforeSwap)) return path;
            for (var i = 1; i <= 999; i++)
            {
                var target = i == 1 ? path : Path.Combine(dir, $"{stem} ({i}){ext}");
                if (IsTaken(target)) continue;
                try
                {
                    File.Move(temp, target, overwrite: false);
                    return target;
                }
                catch (IOException) when (IsTaken(target)) { }
            }
            throw new IOException("no free file name");
        }
        finally
        {
            // Only the temp file this call created; it is gone already after a successful move.
            if (created && File.Exists(temp)) { try { File.Delete(temp); } catch (Exception) { } }
        }
    }

    // Swaps the finished temp file in for the empty file at the path. What was there is moved to a name of its own first and
    // removed only when it really is empty, so text written there in the last instant gets its name back.
    private static bool TryReplaceEmpty(string temp, string path, Action? beforeSwap)
    {
        if (!IsEmptyRegularFile(path)) return false;
        beforeSwap?.Invoke();
        var aside = Path.Combine(Path.GetDirectoryName(path)!, $"deskpal-{Guid.NewGuid():N}.tmp");
        try { File.Replace(temp, path, aside, ignoreMetadataErrors: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            // Locked, say. A swap that stopped half-way has only moved the file aside: move it back.
            if (IsTaken(aside) && !IsTaken(path)) File.Move(aside, path, overwrite: false);
            return false;
        }
        if (IsEmptyRegularFile(aside))
        {
            // The picker's empty file under the unique name this call gave it.
            try { File.Delete(aside); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            return true;
        }
        File.Move(path, temp, overwrite: false);
        try { File.Move(aside, path, overwrite: false); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { throw new IOException($"{Path.GetFileName(path)} is kept as {aside}. {ex.Message}", ex); }
        return false;
    }

    private static bool IsEmptyRegularFile(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Exists && info.LinkTarget is null && info.Length == 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    // Looks at the name itself, not at what a link points to, so a link to a missing file counts as taken too.
    private static bool IsTaken(string path)
    {
        try { _ = File.GetAttributes(path); return true; }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return false; }
    }
}
