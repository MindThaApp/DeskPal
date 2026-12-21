namespace DeskPal;

// Everything that would reach outside the parked test window (a toast, a pop-up, a browser, Explorer) asks here first.
// In --offscreen mode the answer is always "blocked", so a test or capture run can never show anything on the
// owner's screen or take focus. Outside that mode it costs one bool check.
internal static class OffscreenGate
{
    public static bool Blocked(string what)
    {
        if (!AppData.OffScreen) return false;
        Logger.Log("offscreen: blocked " + what);
        return true;
    }

    // Opens the data folder in Explorer (never in --offscreen mode).
    public static async Task OpenDataFolder()
    {
        if (Blocked("open data folder")) return;
        try { await Windows.System.Launcher.LaunchFolderPathAsync(AppData.Dir); }
        catch (Exception ex) { Logger.Log("open data folder failed: " + ex.Message); }
    }
}
