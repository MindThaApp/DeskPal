using System.Globalization;
using System.Text;

namespace DeskPal.Core;

/// <summary>
/// Write-ahead marker written synchronously before Store UI calls and cleared once the call returns.
/// Detects incomplete native Store calls across unexpected process termination on the next launch.
/// </summary>
public static class StoreClickMarker
{
    public const string Prefix = "store-click-started";
    private const string FileName = "store-click-started.marker";
    private static readonly object Gate = new();
    private static string? _directory;

    public static void Configure(string? logsDirectory)
    {
        lock (Gate)
        {
            _directory = string.IsNullOrWhiteSpace(logsDirectory) ? null : logsDirectory;
        }
    }

    public static string? MarkerPath
    {
        get
        {
            lock (Gate)
            {
                return _directory is null ? null : Path.Combine(_directory, FileName);
            }
        }
    }

    public static bool MarkStarted(string operation)
    {
        try
        {
            lock (Gate)
            {
                if (_directory is null) return false;
                Directory.CreateDirectory(_directory);
                var path = Path.Combine(_directory, FileName);
                var payload = $"{Prefix}|{DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture)}|{operation}";
                File.WriteAllText(path, payload, Encoding.UTF8);
                return true;
            }
        }
        catch (Exception)
        {
            return false;
        }
    }

    public static void Clear()
    {
        try
        {
            lock (Gate)
            {
                if (_directory is null) return;
                var path = Path.Combine(_directory, FileName);
                RemoveMarkerFile(path);
            }
        }
        catch (Exception)
        {
            // Best effort.
        }
    }

    public static string? ConsumeIncomplete()
    {
        try
        {
            lock (Gate)
            {
                if (_directory is null) return null;
                var path = Path.Combine(_directory, FileName);
                if (!File.Exists(path)) return null;
                var content = File.ReadAllText(path, Encoding.UTF8).Trim();
                RemoveMarkerFile(path);
                return content.Length == 0 ? Prefix : content;
            }
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static void RemoveMarkerFile(string path)
    {
        var info = new FileInfo(path);
        if (info.Exists && string.Equals(info.Name, FileName, StringComparison.Ordinal))
        {
            info.Delete();
        }
    }
}
