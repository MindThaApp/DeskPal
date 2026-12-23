using System.Text.Json;

namespace DeskPal.Core;

public enum SettingsFileStatus
{
    // The file is from this version or an older one: it loads, migrates and saves as usual.
    Normal,
    // The file was written by a newer Desk Pal. It is never written to; a copy is kept next to it and this run uses defaults.
    NewerVersion,
}

// SavedOverNewerFile: a newer file appeared in the instant between the check and the write, so the write replaced it;
// the replaced file is the settings.json.bak next to the settings, which is kept as it is from then on.
public enum SettingsSaveResult { Saved, KeptNewerFile, SavedOverNewerFile }

// Resumed: the live settings hold what the file holds, plus what the user changed meanwhile, and can be saved.
public enum SettingsResumeResult { NotNeeded, StillUnreadable, NewerVersion, Resumed }

// The one way the app reads and writes settings.json and state.json. They never go backwards: a file with a higher version
// than this build knows would lose every field this build does not know about if it were loaded and saved again, so it is
// left exactly as it is (byte for byte), copied once to a backup with a unique name, and nothing is saved over it in this
// run. The check runs again before every save, so a newer file that appears while the app runs (another, newer copy of
// Desk Pal) is never overwritten either. A file that cannot be read has no known version, so it is not written either.
public abstract class VersionedFile<T>(string path, TimeProvider time, int currentVersion, string versionName) where T : class, new()
{
    private const int SaveAttempts = 3;

    // How often a locked file is tried at start, 200 ms apart. The app loads both files on the UI thread before anything shows, so
    // with every file and backup locked the waits together stay under a second.
    protected virtual int LoadAttempts => 4;

    private string BakPath => Path + ".bak";
    private bool _missingAtLoad;

    // True once the file or its backup was there in this run. When both are gone later, that is not a first run.
    protected bool WasThere { get; private set; }

    // One save or one second reading at a time, whatever thread it comes from.
    protected Lock Gate { get; } = new();
    // True from the moment the file is read again until its values are in use: a save in between would write the old ones.
    protected bool SavesHeld { get; set; }

    public string Path { get; } = path;
    public int CurrentVersion { get; } = currentVersion;
    public SettingsFileStatus Status { get; private set; } = SettingsFileStatus.Normal;
    public int? FileVersion { get; private set; }
    public string? BackupPath { get; private set; }
    public string? BackupError { get; private set; }

    public bool IsNewerVersion => Status == SettingsFileStatus.NewerVersion;

    // True when the last Load could not read the file: the run holds defaults, and the store refuses to save them over it.
    public bool IsUnreadable { get; private set; }

    // Set when the last Load found the file damaged: where it was kept. BackupUsed: the .bak was used, because the file was damaged or gone.
    public string? DamagedKeptAs { get; private set; }
    public bool BackupUsed { get; private set; }

    // True when the file that could not be read is the .bak, needed because the file itself is damaged or gone.
    protected bool BackupUnreadable { get; private set; }

    // True when a newer file slipped in between the check and the write: it was replaced, and is kept as the .bak and as a copy.
    public bool RaceKept { get; private set; }

    // True when the newer data is in the .bak, because of such a race or because the file itself is damaged or gone.
    protected bool NewerInBak { get; private set; }

    // Runs after the version check and before the write: the window in which a newer file can appear.
    // The app leaves it empty; tests use it to put a newer file into that window.
    public Action? AfterCheckBeforeWrite { get; set; }

    // Raised when a newer file is found (once, at start or before a save) and when an unreadable file can be read after all.
    public event Action? StatusChanged;

    // True when the file on disk comes from a newer Desk Pal. The first time, a copy is made and writes are blocked.
    public bool CheckNewer()
    {
        if (IsNewerVersion) return true;
        var version = SettingsFile.ReadVersion(Path, versionName);
        if (version is not { } v || v <= CurrentVersion) return false;
        FileVersion = v;
        // Save refuses this path from now on, whatever calls it.
        JsonFileStore.BlockWrites(Path);
        try { BackupPath = SettingsFile.BackupCopy(Path, v, time); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { BackupError = ex.Message; }
        Status = SettingsFileStatus.NewerVersion;
        StatusChanged?.Invoke();
        return true;
    }

    // What the run uses when the file is from a newer Desk Pal. It is never saved.
    protected abstract T ForNewerFile();

    // The same when only the .bak is from a newer Desk Pal; loaded is what the store could read from it.
    protected virtual T ForNewerBackup(T loaded) => ForNewerFile();

    // What the run uses when the file cannot be read at start. It is never saved.
    protected virtual T ForUnreadableFile() => new();

    // Runs after Load reads a value so subclasses can enforce fail-closed defaults.
    protected virtual void OnLoaded(T value) { }

    // Runs when a save is refused because the file cannot be read yet.
    protected virtual void OnNotSavedYet(T value) { }

    // Reads the file for this run. A newer file never reaches the store's Load (which would set a file it cannot parse
    // aside). A file that stays locked is left alone, and the store refuses to save the defaults over it.
    public T Load()
    {
        WasThere |= File.Exists(Path) || File.Exists(BakPath);
        var readable = WaitUntilReadable(LoadAttempts, 200);
        if (CheckNewer()) return ForNewerFile();
        if (!readable)
        {
            JsonFileStore.BlockWrites(Path);
            IsUnreadable = true;
            return ForUnreadableFile();
        }
        var notes = new JsonFileStore.LoadNotes { Attempts = LoadAttempts };
        var value = JsonFileStore.Load<T>(Path, time, notes);
        DamagedKeptAs = notes.DamagedKeptAs;
        BackupUsed = notes.BackupUsed;
        BackupUnreadable = notes.BackupUnreadable;
        IsUnreadable = JsonFileStore.IsWriteProtected(Path);
        _missingAtLoad = !File.Exists(Path);
        // The file is damaged or gone and the .bak is a newer Desk Pal's: that is the newest data, so nothing is saved over it.
        if (_missingAtLoad && !IsUnreadable && SettingsFile.ReadVersion(BakPath, versionName) is { } v && v > CurrentVersion)
        {
            MarkNewerInBak(v);
            return ForNewerBackup(value);
        }
        OnLoaded(value);
        return value;
    }

    // Tries a file again that could not be read at start, without waiting. Returns its content once it can be read (from then
    // on saves work, unless it is from a newer Desk Pal), and null while it cannot.
    protected T? ReadAgain()
    {
        if (!IsUnreadable || !SettingsFile.TryReadVersion(Path, versionName, out _) || !SettingsFile.TryReadVersion(BakPath, versionName, out _)) return null;
        IsUnreadable = false;
        BackupUnreadable = false;
        var value = Load();
        if (IsUnreadable) return null;
        if (!IsNewerVersion) StatusChanged?.Invoke();
        return value;
    }

    // Back to the state before ReadAgain: nothing is written to the file.
    protected void KeepUnreadable()
    {
        JsonFileStore.BlockWrites(Path);
        IsUnreadable = true;
    }

    // Saves unless the file on disk is from a newer Desk Pal. Write errors are thrown as JsonFileStore.Save throws them;
    // a file whose version cannot be read now is not written and throws too.
    public SettingsSaveResult Save(T value)
    {
        lock (Gate) return SaveNow(value);
    }

    private SettingsSaveResult SaveNow(T value)
    {
        if (SavesHeld) throw new IOException("Not saved: the file is being read: " + System.IO.Path.GetFileName(Path));
        if (IsUnreadable) OnNotSavedYet(value);
        if (CheckNewer()) return SettingsSaveResult.KeptNewerFile;
        if (!WaitUntilReadable(SaveAttempts, 100))
            throw new IOException("Not saved: the existing file cannot be read now, so it is left untouched: " + System.IO.Path.GetFileName(Path));
        if (CheckNewer()) return SettingsSaveResult.KeptNewerFile;
        KeepWhatTheSaveWouldReplace();
        AfterCheckBeforeWrite?.Invoke();
        JsonFileStore.Save(Path, value, toBak: file => SettingsFile.ReadVersion(file, versionName) > CurrentVersion);
        _missingAtLoad = false;
        return CheckReplacedNewer() ? SettingsSaveResult.SavedOverNewerFile : SettingsSaveResult.Saved;
    }

    // A save turns the file into the .bak and drops the old .bak (not when the file is damaged: see JsonFileStore.Save). A .bak from a newer Desk Pal (kept there by an earlier run) and
    // a file that was not there at start are copied to a unique name first; without that copy nothing is written.
    private void KeepWhatTheSaveWouldReplace()
    {
        if (!WaitUntilReadable(SaveAttempts, 100, BakPath))
            throw new IOException("Not saved: the backup cannot be read now, so it is left untouched: " + System.IO.Path.GetFileName(BakPath));
        if (SettingsFile.ReadVersion(BakPath, versionName) is { } v && v > CurrentVersion) SettingsFile.BackupCopy(BakPath, v, time);
        if (_missingAtLoad && File.Exists(Path)) SettingsFile.BackupCopy(Path, SettingsFile.ReadVersion(Path, versionName) ?? 0, time);
    }

    private bool WaitUntilReadable(int attempts, int delayMs, string? file = null)
    {
        for (var attempt = 1; ; attempt++)
        {
            if (SettingsFile.TryReadVersion(file ?? Path, versionName, out _)) return true;
            if (attempt >= attempts) return false;
            Thread.Sleep(delayMs);
        }
    }

    // The write turns the file it replaces into "<name>.bak". When that file is from a newer Desk Pal, it appeared after the
    // check: its bytes are in the .bak (the store only renames it, never edits it). They are copied to a name no save uses, which
    // the status line gives, and further saves are blocked in this run.
    private bool CheckReplacedNewer()
    {
        if (SettingsFile.ReadVersion(BakPath, versionName) is not { } v || v <= CurrentVersion) return false;
        RaceKept = true;
        MarkNewerInBak(v);
        return true;
    }

    private void MarkNewerInBak(int version)
    {
        FileVersion = version;
        JsonFileStore.BlockWrites(Path);
        BackupError = null;
        NewerInBak = true;
        try { BackupPath = SettingsFile.BackupCopy(BakPath, version, time); }
        // The .bak itself stays: every later save tries the copy again first and writes nothing without it.
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { BackupPath = System.IO.Path.GetFullPath(BakPath); BackupError = ex.Message; }
        Status = SettingsFileStatus.NewerVersion;
        StatusChanged?.Invoke();
    }

    // The one status line about this file (resource key and its arguments); null in the normal state.
    public abstract (string Key, object[] Args)? StatusLine();

    // Everything a support mail needs, for the Copy details action: the file, both versions, the copy (or why there is none).
    public abstract (string Key, object[] Args)? Details();
}

// settings.json. A newer file is not parsed into this build's class at all; the run gets defaults instead.
// Any failure to read the main settings file fails closed for crash reporting: a backup may confirm "off" but never "on".
public sealed class SettingsFile(string path, TimeProvider time, int currentVersion = DeskPalSettings.CurrentVersion)
    : VersionedFile<DeskPalSettings>(path, time, currentVersion, nameof(DeskPalSettings.SettingsVersion))
{
    protected override DeskPalSettings ForNewerFile() => new() { SettingsVersion = CurrentVersion, CrashReports = CrashReportingMode.Never };

    protected override DeskPalSettings ForUnreadableFile() => new() { CrashReports = CrashReportingMode.Never, CrashChoiceGap = CrashChoiceGap.Locked };

    protected override void OnLoaded(DeskPalSettings value)
    {
        // Only a brand-new install keeps the default On. Everything else needs a choice in the settings file itself; the backup may
        // confirm "off".
        var gap =
            IsUnreadable || BackupUnreadable ? CrashChoiceGap.Locked
            : DamagedKeptAs is not null ? CrashChoiceGap.Damaged
            : BackupUsed ? CrashChoiceGap.Missing
            : File.Exists(Path) ? (HasValidCrashReportsProperty(Path) ? CrashChoiceGap.None : CrashChoiceGap.Missing)
            : TracesOfEarlierSettings() is var traces && traces == CrashChoiceGap.None && WasThere ? CrashChoiceGap.Missing : traces;
        if (gap == CrashChoiceGap.None || BackupUsed && value.CrashReports == CrashReportingMode.Never) return;
        value.CrashReports = CrashReportingMode.Never;
        value.CrashChoiceGap = gap;
    }

    // No settings file and no backup, but a copy next to it (set aside as damaged, from a newer version, before a restore or an
    // import, or from a save that did not finish): not a first run, and the choice in it is not known.
    private CrashChoiceGap TracesOfEarlierSettings()
    {
        try
        {
            var name = System.IO.Path.GetFileNameWithoutExtension(Path);
            var dir = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(Path))!;
            if (!Directory.Exists(dir)) return CrashChoiceGap.None;
            var traces = Directory.EnumerateFiles(dir, name + ".*").Select(f => System.IO.Path.GetFileName(f)).ToList();
            return traces.Count == 0 ? CrashChoiceGap.None
                : traces.Exists(f => f.StartsWith(name + ".corrupt-", StringComparison.OrdinalIgnoreCase) || f.StartsWith(name + ".bak-corrupt-", StringComparison.OrdinalIgnoreCase))
                    ? CrashChoiceGap.Damaged
                    : CrashChoiceGap.Missing;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return CrashChoiceGap.Missing; }
    }

    // Set while the file cannot be read: what the user set in this run.
    private SettingsTouched? _touched;
    private SettingsTouched Touched => _touched ??= new SettingsTouched(ForUnreadableFile());

    protected override void OnNotSavedYet(DeskPalSettings value) => Touched.Look(value);

    // For a reset, before it is saved: these settings were set on purpose, even where they had that value already.
    public void Touch(params string[] names)
    {
        lock (Gate)
            if (IsUnreadable) Touched.Add(names);
    }

    // Apps that are no longer allowed because TryResume found more than the list can hold.
    public IReadOnlyList<string> AppsOverLimit { get; private set; } = [];

    // Reads a file that could not be opened at start again, without waiting, and brings the live settings up to date with it before
    // anything can be saved: all that the file holds, except what the user changed in the meantime (see SettingsMerge). The caller
    // then saves. While this gives anything but Resumed, the live settings stay as they are and no save goes through.
    public SettingsResumeResult TryResume(DeskPalSettings live, DateTimeOffset now)
    {
        lock (Gate)
        {
            if (!IsUnreadable || SavesHeld) return SettingsResumeResult.NotNeeded;
            SavesHeld = true;
            try
            {
                if (ReadAgain() is not { } saved) return SettingsResumeResult.StillUnreadable;
                if (IsNewerVersion) return SettingsResumeResult.NewerVersion;
                // The same steps as at a start.
                saved.Migrate();
                if (LanguageRevert.Evaluate(saved, now).Action == RevertAction.RevertNow) LanguageRevert.Revert(saved);
                Touched.Look(live);
                AppsOverLimit = SettingsMerge.Into(live, ForUnreadableFile(), saved, Touched);
                live.Migrate();
                _touched = null;
                return SettingsResumeResult.Resumed;
            }
            catch (Exception)
            {
                // Not all of it is in use, so nothing may be written. The next try starts over.
                KeepUnreadable();
                return SettingsResumeResult.StillUnreadable;
            }
            finally { SavesHeld = false; }
        }
    }

    // Why crash reports are off when the user did not turn them off (resource key and its arguments); null otherwise.
    public (string Key, object[] Args)? CrashReportsLine(DeskPalSettings live) =>
        live.CrashReports != CrashReportingMode.Never ? null
        : IsNewerVersion ? StatusLine()
        : live.CrashChoiceGap switch
        {
            CrashChoiceGap.Locked => ("Settings_CrashReports_Locked", []),
            CrashChoiceGap.Damaged => ("Settings_CrashReports_Damaged", []),
            CrashChoiceGap.Missing => ("Settings_CrashReports_Missing", []),
            _ => null,
        };

    private static bool HasValidCrashReportsProperty(string path)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var doc = JsonDocument.Parse(fs);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return false;
            if (!doc.RootElement.TryGetProperty(nameof(DeskPalSettings.CrashReports), out var prop)) return false;
            return prop.ValueKind switch
            {
                JsonValueKind.String => prop.GetString() is { } text
                    && !int.TryParse(text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out _)
                    && Enum.TryParse<CrashReportingMode>(text, ignoreCase: true, out var mode)
                    && Enum.IsDefined(mode),
                JsonValueKind.Number => prop.TryGetInt32(out var number) && Enum.IsDefined((CrashReportingMode)number),
                _ => false,
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        // InvalidOperationException: the text holds half a character or a byte that is not UTF-8.
        {
            return false;
        }
    }

    // The version written in a file (SettingsVersion unless another name is given), or null when the file is missing,
    // unreadable or has none. A number no version can hold counts as the highest one.
    public static int? ReadVersion(string path, string name = nameof(DeskPalSettings.SettingsVersion)) =>
        TryReadVersion(path, name, out var version) ? version : null;

    // False when the file is there but cannot be read now (locked, no access), so its version is not known.
    public static bool TryReadVersion(string path, string name, out int? version)
    {
        version = null;
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var doc = JsonDocument.Parse(fs);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return true;
            foreach (var p in doc.RootElement.EnumerateObject())
                if (p.Value.ValueKind == JsonValueKind.Number && HasName(p, name))
                {
                    version = p.Value.TryGetInt32(out var v) ? v : (int)Math.Clamp(Math.Ceiling(p.Value.GetDouble()), int.MinValue, int.MaxValue);
                    return true;
                }
            return true;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException or JsonException) { return true; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    // A name with half a character or a byte that is not UTF-8 throws when it is read. It is none of ours, so the search goes on.
    private static bool HasName(JsonProperty p, string name)
    {
        try { return string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase); }
        catch (InvalidOperationException) { return false; }
    }

    // Copies the file to "<name>.v<version>-<time>.json" next to it, or "... (2).json" and so on when that name is taken.
    // Never overwrites anything; the original is only read.
    public static string BackupCopy(string path, int version, TimeProvider time) =>
        KeepCopy(path, $"{System.IO.Path.GetFileNameWithoutExtension(path)}.v{version}-", time);

    // The same for any name: "<prefix><time>.json" next to the file.
    internal static string KeepCopy(string path, string prefix, TimeProvider time)
    {
        var full = System.IO.Path.GetFullPath(path);
        return Keep(full, prefix, time, earlier => SameBytes(earlier, full), target => File.Copy(full, target, overwrite: false));
    }

    // The same for content that is only in memory, flushed to disk.
    internal static string KeepBytes(string path, string prefix, byte[] content, TimeProvider time) =>
        Keep(System.IO.Path.GetFullPath(path), prefix, time, earlier => SameBytes(earlier, content), target =>
        {
            var created = false;
            try
            {
                using var fs = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                created = true;
                fs.Write(content);
                fs.Flush(flushToDisk: true);
            }
            catch (Exception) when (created)
            {
                File.Delete(target); // the half-written file made just above
                throw;
            }
        });

    private static string Keep(string full, string prefix, TimeProvider time, Func<string, bool> same, Action<string> write)
    {
        var dir = System.IO.Path.GetDirectoryName(full)!;
        // A copy of these exact bytes made earlier is the copy: starting the app or trying again does not add another.
        foreach (var earlier in Directory.EnumerateFiles(dir, prefix + "*.json"))
            if (same(earlier)) return earlier;
        var stem = prefix + time.GetLocalNow().ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);
        for (var i = 1; i <= 999; i++)
        {
            var target = System.IO.Path.Combine(dir, i == 1 ? stem + ".json" : $"{stem} ({i}).json");
            if (File.Exists(target)) continue;
            try
            {
                write(target);
                return target;
            }
            catch (IOException) when (File.Exists(target)) { /* taken between the check and the copy: try the next name */ }
        }
        throw new IOException("No free name for a copy of " + System.IO.Path.GetFileName(full));
    }

    private static bool SameBytes(string a, string b)
    {
        try { return new FileInfo(a).Length == new FileInfo(b).Length && ReadShared(a).AsSpan().SequenceEqual(ReadShared(b)); }
        // An earlier copy that cannot be read now is no reason to make none.
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    private static bool SameBytes(string file, byte[] content)
    {
        try { return new FileInfo(file).Length == content.Length && ReadShared(file).AsSpan().SequenceEqual(content); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    // Also while another program has the file open for writing.
    private static byte[] ReadShared(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var bytes = new MemoryStream();
        fs.CopyTo(bytes);
        return bytes.ToArray();
    }

    // The one status line for the newer-file state or a start from the backup (resource key and its arguments); null in the normal state.
    public override (string Key, object[] Args)? StatusLine() => !IsNewerVersion
        ? !BackupUsed ? null
            : DamagedKeptAs is not null ? ("Settings_Damaged_Status_Backup", [System.IO.Path.GetFileName(DamagedKeptAs)])
            : ("Settings_Missing_Status_Backup", [])
        : RaceKept && BackupPath is not null
            ? ("Settings_Newer_StatusRaced", [FileVersion ?? 0, System.IO.Path.GetFileName(BackupPath)])
        : BackupPath is not null
            ? ("Settings_Newer_Status", [FileVersion ?? 0, System.IO.Path.GetFileName(BackupPath)])
            : ("Settings_Newer_StatusNoCopy", [FileVersion ?? 0]);

    // Everything a support mail needs, for the Copy details action: the file, both versions, the copy (or why there is none).
    public override (string Key, object[] Args)? Details() => !IsNewerVersion
        ? null
        : ("Settings_Newer_Details", [System.IO.Path.GetFullPath(Path), FileVersion ?? 0, CurrentVersion, BackupPath ?? BackupError ?? "-"]);
}

// state.json: streaks, care points, pauses and today's log. A file without a StateVersion is version 1. A newer file is read as
// far as this build understands it (only read), so streaks show and the setup does not start again.
public sealed class StateFile(string path, TimeProvider time, int currentVersion = DeskPalState.CurrentVersion)
    : VersionedFile<DeskPalState>(path, time, currentVersion, nameof(DeskPalState.StateVersion))
{
    protected override DeskPalState ForNewerFile() => JsonFileStore.ReadOnly<DeskPalState>(Path) ?? new DeskPalState();
    protected override DeskPalState ForNewerBackup(DeskPalState loaded) => loaded;

    // Tries a file again that could not be read at start. The caller adds what was counted meanwhile (NudgeScheduler.Adopt).
    public DeskPalState? TryLoadAgain() { lock (Gate) return ReadAgain(); }

    // One short wait: the app tries again every 30 seconds and before each save, and adds what was counted meanwhile.
    protected override int LoadAttempts => 2;

    public override (string Key, object[] Args)? StatusLine() => IsNewerVersion
        // The newer bytes are in the file itself, or (after a race, or when the file is damaged or gone) in the copy of the .bak.
        ? ("State_Newer_Status", [FileVersion ?? 0, System.IO.Path.GetFileName(NewerInBak && BackupPath is not null ? BackupPath : Path)])
        : IsUnreadable ? ("State_Unreadable_Status", [System.IO.Path.GetFileName(BackupUnreadable ? Path + ".bak" : Path)])
        : DamagedKeptAs is not null ? (BackupUsed ? "State_Damaged_Status_Backup" : "State_Damaged_Status_Fresh", [System.IO.Path.GetFileName(DamagedKeptAs)])
        : BackupUsed ? ("State_Missing_Status_Backup", [])
        : null;

    public override (string Key, object[] Args)? Details() => IsUnreadable && !IsNewerVersion
        ? ("State_Unreadable_Details", [System.IO.Path.GetFullPath(BackupUnreadable ? Path + ".bak" : Path)])
        : IsNewerVersion
        ? ("State_File_Details", [System.IO.Path.GetFullPath(Path), FileVersion?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "-", CurrentVersion, BackupPath ?? DamagedKeptAs ?? BackupError ?? "-"])
        : DamagedKeptAs is not null ? ("State_Damaged_Details", [System.IO.Path.GetFullPath(Path), DamagedKeptAs]) : null;
}
