using System.Text.Json;
using System.Text.Json.Serialization;

namespace DeskPal.Core;

// Writes only app-owned files in the app data folder. Corrupt files are renamed (never deleted or overwritten),
// then the .bak left by the last Save is tried. The .bak is never moved. Read errors such as a locked file
// (IOException / UnauthorizedAccessException) propagate: the file is left untouched and no default is returned,
// so the caller cannot overwrite it with a fresh Save.
public static class JsonFileStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static T Load<T>(string path, TimeProvider time) where T : class, new()
    {
        if (!File.Exists(path)) return new T();
        try
        {
            var text = File.ReadAllText(path);
            return JsonSerializer.Deserialize<T>(text, Options) ?? throw new JsonException("null document");
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            QuarantineCorrupt(path, time);
            return TryReadBackup<T>(path + ".bak") ?? new T();
        }
    }

    private static T? TryReadBackup<T>(string bakPath) where T : class
    {
        try
        {
            if (!File.Exists(bakPath)) return null;
            return JsonSerializer.Deserialize<T>(File.ReadAllText(bakPath), Options);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static void Save<T>(string path, T value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(value, Options));
        if (File.Exists(path))
            File.Replace(tmp, path, path + ".bak");
        else
            File.Move(tmp, path);
    }

    private static void QuarantineCorrupt(string path, TimeProvider time)
    {
        var dir = Path.GetDirectoryName(path)!;
        var name = Path.GetFileNameWithoutExtension(path);
        var stamp = time.GetLocalNow().ToString("yyyyMMdd-HHmmss");
        for (var i = 0; i < 100; i++)
        {
            var target = Path.Combine(dir, $"{name}.corrupt-{stamp}{(i == 0 ? "" : $"-{i}")}.json");
            if (File.Exists(target)) continue;
            File.Move(path, target, overwrite: false);
            return;
        }
        File.Move(path, Path.Combine(dir, $"{name}.corrupt-{stamp}-{Guid.NewGuid():N}.json"), overwrite: false);
    }
}
