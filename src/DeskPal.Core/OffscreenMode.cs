namespace DeskPal.Core;

// The rules for the off-screen test and capture mode (--offscreen). The mode parks the main window far outside every
// monitor, never activates it, shows no tray icon, toast, pop-up or welcome window, and so must never run against real
// data: it is refused unless a throwaway data folder under the user's temp folder is named.
public sealed record OffscreenCheck(bool Requested, bool Allowed, string? Reason)
{
    public static readonly OffscreenCheck NotRequested = new(false, true, null);
}

public static class OffscreenMode
{
    public const string Flag = "--offscreen";
    public const string DataDirVariable = "DESKPAL_DEBUG_DATA_DIR";
    // "Light" or "Dark". Anything else (or nothing) means Light unless the throwaway settings already name a theme.
    public const string ThemeVariable = "DESKPAL_OFFSCREEN_THEME";
    // "<width>x<height>" in device-independent pixels, for example 1280x800.
    public const string SizeVariable = "DESKPAL_OFFSCREEN_SIZE";
    // Milliseconds before an --offscreen run exits cleanly on its own (1 ms..1 hour). Ignored outside --offscreen.
    public const string QuitAfterMsVariable = "DESKPAL_TEST_QUIT_AFTER_MS";
    public const int MaxQuitAfterMs = 3_600_000;
    // Far enough left of any monitor layout, still inside the 16-bit coordinate range Windows accepts.
    public const int ParkX = -30000;
    public const int ParkY = 100;
    public const int ExitRefused = 64;

    public static bool IsRequested(IEnumerable<string> args) =>
        args.Any(a => string.Equals(a, Flag, StringComparison.OrdinalIgnoreCase));

    // The throwaway data folder must be named, be an absolute path strictly inside the temp folder, and stay clear of
    // the real data root. Without it the mode is refused and the process exits before touching any data.
    public static OffscreenCheck Check(IEnumerable<string> args, string? dataDir, string tempPath, string realDataRoot)
    {
        if (!IsRequested(args)) return OffscreenCheck.NotRequested;
        if (string.IsNullOrWhiteSpace(dataDir))
            return new(true, false, DataDirVariable + " is not set; --offscreen needs a throwaway data folder.");
        if (!Path.IsPathFullyQualified(dataDir))
            return new(true, false, DataDirVariable + " must be an absolute path.");
        var dir = Normalise(dataDir);
        var temp = Normalise(tempPath);
        var real = Normalise(realDataRoot);
        if (dir.Length <= temp.Length || !dir.StartsWith(temp + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            return new(true, false, "The data folder must be inside the temp folder.");
        if (string.Equals(dir, real, StringComparison.OrdinalIgnoreCase)
            || dir.StartsWith(real + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            return new(true, false, "The data folder must not be the real Desk Pal data folder.");
        return new(true, true, null);
    }

    private static string Normalise(string path) =>
        Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

    // A clear look for captures: solid material (Mica renders empty off-screen) and an explicit theme.
    public static void ApplyLook(AppearanceSettings appearance, string? requestedTheme)
    {
        ArgumentNullException.ThrowIfNull(appearance);
        appearance.Material = MaterialChoice.Solid;
        if (string.Equals(requestedTheme, "Dark", StringComparison.OrdinalIgnoreCase)) appearance.Theme = ThemeChoice.Dark;
        else if (string.Equals(requestedTheme, "Light", StringComparison.OrdinalIgnoreCase)) appearance.Theme = ThemeChoice.Light;
        else if (appearance.Theme == ThemeChoice.System) appearance.Theme = ThemeChoice.Light;
    }

    // "1280x800" gives (1280, 800); anything out of range or malformed gives null (the caller keeps its default size).
    public static (int Width, int Height)? ParseSize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var parts = text.Trim().ToLowerInvariant().Split('x');
        if (parts.Length != 2 || !int.TryParse(parts[0], out var w) || !int.TryParse(parts[1], out var h)) return null;
        return w is >= 400 and <= 4000 && h is >= 300 and <= 3000 ? (w, h) : null;
    }

    // Milliseconds to wait before quitting cleanly in --offscreen mode; returns null outside --offscreen or on invalid values.
    public static TimeSpan? QuitAfter(bool offscreen, string? text)
    {
        if (!offscreen || string.IsNullOrWhiteSpace(text)) return null;
        if (!int.TryParse(text.Trim(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var ms))
            return null;
        return ms is > 0 and <= MaxQuitAfterMs ? TimeSpan.FromMilliseconds(ms) : null;
    }

    // The mutex name part for an off-screen run: one per data folder, so parallel throwaway runs never meet.
    public static string InstanceSuffix(string dataDir)
    {
        var bytes = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Normalise(dataDir).ToLowerInvariant()));
        return "-offscreen-" + Convert.ToHexString(bytes, 0, 4).ToLowerInvariant();
    }
}
