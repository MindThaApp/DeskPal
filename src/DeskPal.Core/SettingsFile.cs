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

// The one way the app reads and writes settings.json. Settings never go backwards: a file with a higher SettingsVersion
// than this build knows would lose every field this build does not know about if it were loaded and saved again, so it is
// left exactly as it is (byte for byte), copied once to a backup with a unique name, and the run goes on with defaults
// that are never saved over it. The check runs again before every save, so a newer file that appears while the app runs
// (another, newer copy of Desk Pal) is never overwritten either.
public sealed class SettingsFile(string path, TimeProvider time, int currentVersion = DeskPalSettings.CurrentVersion)
{
    public string Path { get; } = path;
    public int CurrentVersion { get; } = currentVersion;
    public SettingsFileStatus Status { get; private set; } = SettingsFileStatus.Normal;
    public int? FileVersion { get; private set; }
    public string? BackupPath { get; private set; }
    public string? BackupError { get; private set; }

    public bool IsNewerVersion => Status == SettingsFileStatus.NewerVersion;

    // True when a newer file slipped in between the check and the write: it was replaced, and is kept as the .bak.
    public bool RaceKept { get; private set; }

    // Runs after the version check and before the write: the window in which a newer file can appear.
    // The app leaves it empty; tests use it to put a newer file into that window.
    public Action? AfterCheckBeforeWrite { get; set; }

    // Raised once, when a newer file is found (at start or before a save).
    public event Action? StatusChanged;

    // The SettingsVersion written in a settings file, or null when the file is missing, unreadable or has none.
    public static int? ReadVersion(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var doc = JsonDocument.Parse(fs);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return null;
            foreach (var p in doc.RootElement.EnumerateObject())
                if (string.Equals(p.Name, nameof(DeskPalSettings.SettingsVersion), StringComparison.OrdinalIgnoreCase)
                    && p.Value.ValueKind == JsonValueKind.Number && p.Value.TryGetInt32(out var v))
                    return v;
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    // True when the file on disk comes from a newer Desk Pal. The first time, a copy is made and writes are blocked.
    public bool CheckNewer()
    {
        if (IsNewerVersion) return true;
        var version = ReadVersion(Path);
        if (version is not { } v || v <= CurrentVersion) return false;
        FileVersion = v;
        // Save refuses this path from now on, whatever calls it.
        JsonFileStore.BlockWrites(Path);
        try { BackupPath = BackupCopy(Path, v, time); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { BackupError = ex.Message; }
        Status = SettingsFileStatus.NewerVersion;
        StatusChanged?.Invoke();
        return true;
    }

    // Copies the file to "<name>.v<version>-<time>.json" next to it, or "... (2).json" and so on when that name is taken.
    // Never overwrites anything; the original is only read.
    public static string BackupCopy(string path, int version, TimeProvider time)
    {
        var full = System.IO.Path.GetFullPath(path);
        var dir = System.IO.Path.GetDirectoryName(full)!;
        var name = System.IO.Path.GetFileNameWithoutExtension(full);
        // A copy of these exact bytes made on an earlier run is the copy: starting the app again does not add another.
        foreach (var earlier in Directory.EnumerateFiles(dir, $"{name}.v{version}-*.json"))
            if (SameBytes(earlier, full)) return earlier;
        var stem = $"{name}.v{version}-{time.GetLocalNow():yyyyMMdd-HHmmss}";
        for (var i = 1; i <= 999; i++)
        {
            var target = System.IO.Path.Combine(dir, i == 1 ? stem + ".json" : $"{stem} ({i}).json");
            if (File.Exists(target)) continue;
            try
            {
                File.Copy(full, target, overwrite: false);
                return target;
            }
            catch (IOException) when (File.Exists(target)) { /* taken between the check and the copy: try the next name */ }
        }
        throw new IOException("No free name for a copy of " + System.IO.Path.GetFileName(full));
    }

    private static bool SameBytes(string a, string b)
    {
        var x = new FileInfo(a);
        var y = new FileInfo(b);
        return x.Length == y.Length && File.ReadAllBytes(a).AsSpan().SequenceEqual(File.ReadAllBytes(b));
    }

    // Reads the settings for this run. A newer file is not parsed into this build's class at all (the store would
    // quarantine a file it cannot parse); the run gets defaults instead.
    public DeskPalSettings Load()
    {
        if (CheckNewer()) return new DeskPalSettings { SettingsVersion = CurrentVersion };
        return JsonFileStore.Load<DeskPalSettings>(Path, time);
    }

    // Saves unless the file on disk is from a newer Desk Pal. Write errors are thrown as JsonFileStore.Save throws them.
    public SettingsSaveResult Save(DeskPalSettings settings)
    {
        if (CheckNewer()) return SettingsSaveResult.KeptNewerFile;
        AfterCheckBeforeWrite?.Invoke();
        JsonFileStore.Save(Path, settings);
        return CheckReplacedNewer() ? SettingsSaveResult.SavedOverNewerFile : SettingsSaveResult.Saved;
    }

    // The write turns the file it replaces into "<name>.bak". When that file is from a newer Desk Pal, it appeared after the
    // check: its bytes are in the .bak (the store only renames it, never edits it). Further saves are blocked, because the next
    // one would turn our own file into the .bak and lose the newer bytes, and the status line names the .bak.
    private bool CheckReplacedNewer()
    {
        var bak = Path + ".bak";
        if (ReadVersion(bak) is not { } v || v <= CurrentVersion) return false;
        FileVersion = v;
        JsonFileStore.BlockWrites(Path);
        BackupPath = System.IO.Path.GetFullPath(bak);
        BackupError = null;
        RaceKept = true;
        Status = SettingsFileStatus.NewerVersion;
        StatusChanged?.Invoke();
        return true;
    }

    // The one status line for the newer-file state (resource key and its arguments); null in the normal state.
    public (string Key, object[] Args)? StatusLine() => !IsNewerVersion
        ? null
        : RaceKept && BackupPath is not null
            ? ("Settings_Newer_StatusRaced", [FileVersion ?? 0, System.IO.Path.GetFileName(BackupPath)])
        : BackupPath is not null
            ? ("Settings_Newer_Status", [FileVersion ?? 0, System.IO.Path.GetFileName(BackupPath)])
            : ("Settings_Newer_StatusNoCopy", [FileVersion ?? 0]);

    // Everything a support mail needs, for the Copy details action: the file, both versions, the copy (or why there is none).
    public (string Key, object[] Args)? Details() => !IsNewerVersion
        ? null
        : ("Settings_Newer_Details", [System.IO.Path.GetFullPath(Path), FileVersion ?? 0, CurrentVersion, BackupPath ?? BackupError ?? "-"]);
}
