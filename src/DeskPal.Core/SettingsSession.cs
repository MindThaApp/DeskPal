namespace DeskPal.Core;

// The Revert baseline of one visit to Settings. When the Settings surface opens, the preferences as they are right then are
// kept (in memory and in settings.revert.json next to settings.json), every change the user makes applies live, and one
// Revert puts all of them back through SettingsTransfer.Apply (which also restores them if the save fails). Leaving
// Settings with Back keeps the changes and removes the baseline file. If Desk Pal restarts while Settings is open (a language
// switch, an exit), the next visit within ResumeWindow resumes the same baseline, so Revert still works after a restart.
// Only the portable preferences travel (SettingsTransfer): the licence, the language and the Automation Portal approvals do not.
public sealed class SettingsSession
{
    public static readonly TimeSpan ResumeWindow = TimeSpan.FromHours(1);
    public const string FileName = "settings.revert.json";

    private readonly DeskPalSettings _live;
    private readonly string? _path;
    private readonly TimeProvider _time;
    private readonly int _currentVersion;
    private DeskPalSettings? _baseline;

    // The same enum spelling the settings store writes.
    private static readonly System.Text.Json.JsonSerializerOptions ReadOptions = new() { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };

    public SettingsSession(DeskPalSettings live, string? persistPath, TimeProvider? time = null, int currentVersion = DeskPalSettings.CurrentVersion)
    {
        _live = live ?? throw new ArgumentNullException(nameof(live));
        _path = persistPath;
        _time = time ?? TimeProvider.System;
        _currentVersion = currentVersion;
    }

    public bool IsActive => _baseline is not null;

    // True when this visit picked up the baseline an earlier run of Desk Pal left behind.
    public bool Resumed { get; private set; }

    // Opens the visit. Idempotent while a visit is open.
    public void Begin()
    {
        if (_baseline is not null) return;
        Resumed = false;
        if (TryResume(out var earlier))
        {
            _baseline = earlier;
            Resumed = true;
        }
        else
        {
            _baseline = SettingsTransfer.Snapshot(_live);
            Persist(_baseline);
        }
    }

    // True when Revert would change something.
    public bool IsChanged => _baseline is not null && SettingsTransfer.Export(_live) != SettingsTransfer.Export(Target(_baseline));

    // True when crash reports were on when the visit opened and are off now: Revert leaves that as it is, and the bar says so.
    public bool CrashReportsStayOff =>
        _baseline is not null && _live.CrashReports == CrashReportingMode.Never && _baseline.CrashReports != CrashReportingMode.Never;

    // What Revert puts back: the baseline, except that crash reports that are off now stay off. Only the user's own switch turns
    // them on. Worked out from the live settings each time, so it also holds for a baseline from before a restart.
    private DeskPalSettings Target(DeskPalSettings baseline)
    {
        var target = SettingsTransfer.Snapshot(baseline);
        if (_live.CrashReports == CrashReportingMode.Never) target.CrashReports = CrashReportingMode.Never;
        return target;
    }

    // Puts every preference back. The live settings end as the baseline when the save works, and as they were when it does not.
    public ImportOutcome Revert(Func<bool> commit, out Exception? error, Func<bool>? saveSucceeded = null)
    {
        error = null;
        if (_baseline is null) return ImportOutcome.Failed;
        var outcome = SettingsTransfer.Apply(_live, Target(_baseline), commit, out error, saveSucceeded);
        if (outcome == ImportOutcome.Applied) Resumed = false;
        return outcome;
    }

    // Leaves Settings: the changes stay, the baseline goes.
    public void End()
    {
        _baseline = null;
        Resumed = false;
        Clear();
    }

    private bool TryResume(out DeskPalSettings baseline)
    {
        baseline = new DeskPalSettings();
        if (_path is null) return false;
        try
        {
            if (!File.Exists(_path)) return false;
            // Never read, migrate, overwrite or delete a baseline written by a newer version of Desk Pal.
            if (IsNewerBaselineOnDisk()) return false;
            var age = _time.GetUtcNow() - File.GetLastWriteTimeUtc(_path);
            if (age > ResumeWindow || age < TimeSpan.FromMinutes(-5)) { Clear(); return false; }
            // Read only (never JsonFileStore.Load, which sets a damaged file aside): a file that does not parse is simply not a baseline.
            var loaded = System.Text.Json.JsonSerializer.Deserialize<DeskPalSettings>(File.ReadAllText(_path), ReadOptions);
            if (loaded is null) { Clear(); return false; }
            if (loaded.SettingsVersion > _currentVersion) return false;
            if (loaded.SettingsVersion < _currentVersion || loaded.SettingsVersion == DeskPalSettings.CurrentVersion) loaded.Migrate();
            baseline = SettingsTransfer.Snapshot(loaded);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException) { Clear(); return false; }
    }

    private void Persist(DeskPalSettings baseline)
    {
        if (_path is null || IsNewerBaselineOnDisk()) return;
        // A baseline that cannot be written costs only the "after a restart" part; Revert still works in this run.
        try { JsonFileStore.Save(_path, baseline); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    // Removes this session's own baseline file (and the .bak the store keeps next to it); nothing else is touched.
    private void Clear()
    {
        if (_path is null || IsNewerBaselineOnDisk()) return;
        foreach (var file in new[] { _path, _path + ".bak" })
        {
            try { if (File.Exists(file)) File.Delete(file); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    private bool IsNewerBaselineOnDisk() =>
        _path is not null && SettingsFile.ReadVersion(_path) is { } v && v > _currentVersion;
}

public enum SettingsRevertKind { Clean, Changed, ChangedBeforeRestart, NewerFile, SaveBlocked }

public sealed record SettingsRevertInput(bool SessionActive, bool Changed, bool Resumed, bool NewerFile, bool SaveBlocked, bool CrashReportsStayOff = false);

// The Revert bar at the top of the Settings surface: one status line for the state the surface is in and one button.
public sealed record SettingsRevertState(
    SettingsRevertKind Kind,
    string StatusKey,
    bool RevertVisible,
    bool RevertEnabled,
    bool RevertIsPrimary,
    string RevertTipKey)
{
    public const string ButtonKey = "Settings_Revert_Button";

    public static SettingsRevertState Evaluate(SettingsRevertInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        // A settings file from a newer Desk Pal is never written: nothing here can change, so there is nothing to put back.
        if (input.NewerFile)
            return new(SettingsRevertKind.NewerFile, "Settings_Revert_Line_Newer", false, false, false, "Settings_Revert_Tip_Blocked");
        if (input.SaveBlocked)
            return new(SettingsRevertKind.SaveBlocked, "Settings_Revert_Line_SaveBlocked", true, false, false, "Settings_Revert_Tip_Blocked");
        // One sentence for the line and the tooltip where crash reports are the exception.
        var crashOff = input.SessionActive && input.CrashReportsStayOff;
        if (!input.SessionActive || !input.Changed)
            return crashOff
                ? new(SettingsRevertKind.Clean, "Settings_Revert_OnlyCrashOff", true, false, false, "Settings_Revert_OnlyCrashOff")
                : new(SettingsRevertKind.Clean, "Settings_Revert_Line_Clean", true, false, false, "Settings_Revert_Tip_Clean");
        if (crashOff)
            return new(input.Resumed ? SettingsRevertKind.ChangedBeforeRestart : SettingsRevertKind.Changed, "Settings_Revert_ExceptCrashOff", true, true, true, "Settings_Revert_ExceptCrashOff");
        return input.Resumed
            ? new(SettingsRevertKind.ChangedBeforeRestart, "Settings_Revert_Line_Resumed", true, true, true, "Settings_Revert_Tip")
            : new(SettingsRevertKind.Changed, "Settings_Revert_Line_Changed", true, true, true, "Settings_Revert_Tip");
    }
}
