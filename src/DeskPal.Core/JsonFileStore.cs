using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DeskPal.Core;

// Writes only app-owned files in the app data folder. Nothing here deletes a data file.
//
// Damaged file: it is renamed to *.corrupt-<time>.json (never deleted or overwritten), then the .bak left by the
// last Save is tried. The .bak is only read. If the .bak is itself damaged it is copied to *.bak-corrupt-<time>.json
// before defaults are returned, because the next Saves would otherwise overwrite it.
//
// Locked or unreadable file (IOException / UnauthorizedAccessException that lasts after a few retries): the file is
// left untouched, defaults are returned so the app can start, and the path is marked write-protected. Save then
// refuses to write that path for the rest of the run, so a fresh default can never replace data we could not read.
//
// Save writes to a unique temp file under a per-path lock, then replaces the target. The old file becomes the .bak only when it
// can be read as this file's format; otherwise it is kept as *.corrupt-<time>.json and the .bak stays the last good copy.
public static class JsonFileStore
{
    // What a Load did besides reading: where the damaged file was kept, and what became of the .bak.
    internal sealed class LoadNotes
    {
        public string? DamagedKeptAs { get; set; }
        public bool BackupUsed { get; set; }
        public bool BackupUnreadable { get; set; }
        // How often a locked file is tried, 200 ms apart.
        public int Attempts { get; init; } = ReadAttempts;
    }

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private static readonly ConcurrentDictionary<string, object> Locks = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, byte> Protected = new(StringComparer.OrdinalIgnoreCase);

    private const int ReadAttempts = 6;
    private const int RetryDelayMs = 200;

    private static string Key(string path) => Path.GetFullPath(path);
    private static object LockFor(string path) => Locks.GetOrAdd(Key(path), _ => new object());

    /// <summary>True when the last Load of this path could not read it, so Save will not write it.</summary>
    public static bool IsWriteProtected(string path) => Protected.ContainsKey(Key(path));

    public static T Load<T>(string path, TimeProvider time) where T : class, new() => Load<T>(path, time, new LoadNotes());

    internal static T Load<T>(string path, TimeProvider time, LoadNotes notes) where T : class, new()
    {
        lock (LockFor(path))
        {
            if (!File.Exists(path)) return MissingMain<T>(path, time, notes);
            string text;
            try { text = ReadWithRetry(path, notes.Attempts); }
            catch (FileNotFoundException) { return MissingMain<T>(path, time, notes); }
            catch (DirectoryNotFoundException) { return MissingMain<T>(path, time, notes); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Protected[Key(path)] = 0;
                return new T();
            }

            try
            {
                var value = JsonSerializer.Deserialize<T>(text, Options) ?? throw new JsonException("null document");
                Protected.TryRemove(Key(path), out _);
                return value;
            }
            catch (Exception ex) when (ex is JsonException or NotSupportedException)
            {
                try { notes.DamagedKeptAs = QuarantineCorrupt(path, time); }
                catch (Exception qex) when (qex is IOException or UnauthorizedAccessException)
                {
                    Protected[Key(path)] = 0;
                    return new T();
                }
                Protected.TryRemove(Key(path), out _);
                return RecoverFromBackup<T>(path, time, notes) ?? new T();
            }
        }
    }

    // Reads a file without setting anything aside or changing what may be saved; null when it is missing or not usable.
    internal static T? ReadOnly<T>(string path) where T : class
    {
        try { return JsonSerializer.Deserialize<T>(ReadWithRetry(path), Options); }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or IOException or UnauthorizedAccessException) { return null; }
    }

    // The main file is absent (first run, or it vanished or was lost mid-replace): the last good copy may still be the .bak.
    private static T MissingMain<T>(string path, TimeProvider time, LoadNotes notes) where T : class, new()
    {
        Protected.TryRemove(Key(path), out _);
        return RecoverFromBackup<T>(path, time, notes) ?? new T();
    }

    private static string ReadWithRetry(string path, int attempts = ReadAttempts)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(fs);
                return reader.ReadToEnd();
            }
            catch (Exception ex) when (attempt < attempts && ex is IOException and not FileNotFoundException and not DirectoryNotFoundException
                                       || attempt < attempts && ex is UnauthorizedAccessException)
            {
                Thread.Sleep(RetryDelayMs);
            }
        }
    }

    // Returns the backup's content, or null when there is no usable backup. Never moves or writes the .bak.
    private static T? RecoverFromBackup<T>(string path, TimeProvider time, LoadNotes notes) where T : class
    {
        var bak = path + ".bak";
        if (!File.Exists(bak)) return null;
        string text;
        try { text = ReadWithRetry(bak, notes.Attempts); }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Cannot read the backup: do not let a later Save overwrite it with defaults.
            notes.BackupUnreadable = true;
            Protected[Key(path)] = 0;
            return null;
        }
        try
        {
            var value = JsonSerializer.Deserialize<T>(text, Options);
            notes.BackupUsed = value is not null;
            return value;
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            try { var kept = CopyAside(bak, time); notes.DamagedKeptAs ??= kept; }
            catch (Exception cex) when (cex is IOException or UnauthorizedAccessException)
            {
                notes.BackupUnreadable = true; // the line then names the .bak
                Protected[Key(path)] = 0; // could not keep a copy of the damaged backup: leave it alone
            }
            return null;
        }
    }

    // Writes a file that is not there yet; an existing one is never touched. Flushed to disk before the swap that follows, so a power
    // cut cannot leave a renamed but empty file.
    internal static void WriteNew<T>(string file, T value)
    {
        using var fs = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        using (var w = new StreamWriter(fs, new System.Text.UTF8Encoding(false), 4096, leaveOpen: true))
            w.Write(JsonSerializer.Serialize(value, Options));
        fs.Flush(flushToDisk: true);
    }

    public static void Save<T>(string path, T value) => Save(path, value, static _ => false);

    // toBak: true for a file that becomes the .bak even when T cannot hold it (one from a newer version, which the caller looks for there).
    internal static void Save<T>(string path, T value, Func<string, bool> toBak)
    {
        lock (LockFor(path))
        {
            if (IsWriteProtected(path))
                throw new IOException("Not saved: the existing file could not be read, so it is left untouched: " + Path.GetFileName(path));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var tmp = path + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
            try
            {
                WriteNew(tmp, value);
                for (var attempt = 1; ; attempt++)
                {
                    try
                    {
                        // Re-checked each attempt: a half-finished Replace can leave the main file missing.
                        if (!File.Exists(path)) File.Move(tmp, path, overwrite: false);
                        else if (Holds<T>(path) || toBak(path)) File.Replace(tmp, path, path + ".bak");
                        else File.Replace(tmp, path, UniqueAside(Path.GetDirectoryName(path)!, Path.GetFileNameWithoutExtension(path), "corrupt", TimeProvider.System));
                        return;
                    }
                    catch (Exception ex) when (attempt < 3 && ex is IOException or UnauthorizedAccessException)
                    {
                        Thread.Sleep(100);
                    }
                }
            }
            catch
            {
                // Keep the temp file when the main file is gone: it then holds the newest copy of the data.
                if (File.Exists(path)) { try { File.Delete(tmp); } catch (Exception) { /* our own temp file */ } }
                throw;
            }
        }
    }

    // True when the file can be read as a T. A file that cannot be opened now throws, and the save tries again.
    private static bool Holds<T>(string path)
    {
        try { return JsonSerializer.Deserialize<T>(ReadWithRetry(path, attempts: 1), Options) is not null; }
        catch (Exception ex) when (ex is JsonException or NotSupportedException) { return false; }
    }

    // The bytes a save of this value writes.
    internal static byte[] Bytes<T>(T value) => JsonSerializer.SerializeToUtf8Bytes(value, Options);

    // True when a save could replace the file and its .bak now. They are only opened, with nobody else in them, and nothing is written.
    internal static bool CanReplace(string path)
    {
        foreach (var file in new[] { path, path + ".bak" })
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    using var fs = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                    break;
                }
                catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { break; }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    if (attempt >= 3) return false;
                    Thread.Sleep(100);
                }
            }
        return true;
    }

    /// <summary>Stops Save writing this path (used while the app restarts to swap in a restored file). True when it could write it until now.</summary>
    public static bool BlockWrites(string path) => Protected.TryAdd(Key(path), 0);

    /// <summary>Takes back a <see cref="BlockWrites"/> that returned true. Never for a path that was blocked before: that file could not be read.</summary>
    internal static void AllowWrites(string path) => Protected.TryRemove(Key(path), out _);

    // The newest write time of the main file and its .bak: a temp older than both is stale, even when the main file is missing.
    private static DateTime Baseline(string path)
    {
        var t = DateTime.MinValue;
        if (File.Exists(path)) t = File.GetLastWriteTimeUtc(path);
        if (File.Exists(path + ".bak")) { var b = File.GetLastWriteTimeUtc(path + ".bak"); if (b > t) t = b; }
        return t;
    }

    // A temp file left by a save that never finished can hold newer data than the main file. Returns the newest one that is
    // newer than the main file (or the main file is missing) and parses as a complete document; null when there is none.
    public static string? FindNewerTemp<T>(string path) where T : class
    {
        lock (LockFor(path))
        {
            try
            {
                var dir = Path.GetDirectoryName(Path.GetFullPath(path))!;
                if (!Directory.Exists(dir)) return null;
                var mainTime = Baseline(path);
                string? best = null;
                var bestTime = mainTime;
                foreach (var tmp in Directory.EnumerateFiles(dir, Path.GetFileName(path) + ".????????.tmp"))
                {
                    var stamp = Path.GetFileName(tmp)[^12..^4]; // only names this store wrote: eight hex digits
                    if (!stamp.All(Uri.IsHexDigit)) continue;
                    var time = File.GetLastWriteTimeUtc(tmp);
                    if (time <= bestTime || time > DateTime.UtcNow.AddMinutes(5)) continue; // a future timestamp (clock error) would beat every later save
                    try
                    {
                        if (JsonSerializer.Deserialize<T>(ReadWithRetry(tmp), Options) is null) continue;
                    }
                    catch (Exception ex) when (ex is JsonException or NotSupportedException or IOException or UnauthorizedAccessException) { continue; }
                    best = tmp;
                    bestTime = time;
                }
                return best;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
        }
    }

    /// <summary>Swaps a temp file found by <see cref="FindNewerTemp{T}"/> in as the main file. The previous main file becomes the .bak.</summary>
    public static bool RestoreFromTemp<T>(string path, string tmp) where T : class
    {
        lock (LockFor(path))
        {
            try
            {
                if (File.GetLastWriteTimeUtc(tmp) <= Baseline(path)) return false; // a save has made the main file newer since it was offered
                if (JsonSerializer.Deserialize<T>(ReadWithRetry(tmp), Options) is null) return false;
                // Keep both current copies under their own names first: the next save would rotate the .bak away. A copy from an earlier
                // try that failed is used again.
                foreach (var file in new[] { path, path + ".bak" })
                    if (File.Exists(file)) SettingsFile.KeepCopy(file, Path.GetFileName(file) + SettingsRestore.BeforeRestore, TimeProvider.System);
                if (File.Exists(path)) File.Replace(tmp, path, path + ".bak");
                else File.Move(tmp, path, overwrite: false);
                return true;
            }
            catch (Exception ex) when (ex is JsonException or NotSupportedException or IOException or UnauthorizedAccessException) { return false; }
        }
    }

    private static string UniqueAside(string dir, string name, string kind, TimeProvider time)
    {
        var stamp = time.GetLocalNow().ToString("yyyyMMdd-HHmmss");
        for (var i = 0; i < 100; i++)
        {
            var target = Path.Combine(dir, $"{name}.{kind}-{stamp}{(i == 0 ? "" : $"-{i}")}.json");
            if (!File.Exists(target)) return target;
        }
        return Path.Combine(dir, $"{name}.{kind}-{stamp}-{Guid.NewGuid():N}.json");
    }

    private static string QuarantineCorrupt(string path, TimeProvider time)
    {
        var target = UniqueAside(Path.GetDirectoryName(path)!, Path.GetFileNameWithoutExtension(path), "corrupt", time);
        File.Move(path, target, overwrite: false);
        return target;
    }

    private static string CopyAside(string bakPath, TimeProvider time)
    {
        var target = UniqueAside(Path.GetDirectoryName(bakPath)!, Path.GetFileNameWithoutExtension(Path.GetFileNameWithoutExtension(bakPath)), "bak-corrupt", time);
        File.Copy(bakPath, target, overwrite: false);
        return target;
    }
}
