using DeskPal.Core;

namespace DeskPal;

public static class AppData
{
    // --offscreen: test and capture runs. The main window is parked far off every monitor and never activated; there is
    // no tray icon, toast, pop-up, welcome window or Automation Portal link, and no crash report. It is only honoured
    // with a throwaway data folder in DESKPAL_DEBUG_DATA_DIR (App refuses to start otherwise, before touching any data).
    public static readonly OffscreenCheck OffscreenRequest = OffscreenMode.Check(
        Environment.GetCommandLineArgs().Skip(1),
        Environment.GetEnvironmentVariable(OffscreenMode.DataDirVariable),
        Path.GetTempPath(),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DeskPal"));
    public static readonly bool OffScreen = OffscreenRequest is { Requested: true, Allowed: true };
    public static readonly TimeSpan? OffscreenQuitAfter = OffScreen ? OffscreenMode.QuitAfter(OffScreen, Environment.GetEnvironmentVariable(OffscreenMode.QuitAfterMsVariable)) : null;

    // In --offscreen mode every flag that would open a pop-up, toast or second window is ignored.
    public static readonly bool DebugEyeCue = !OffScreen && HasArg("--debug-eyecue");
    public static readonly bool DebugNudge = !OffScreen && HasArg("--debug-nudge");
    // --debug-approval: shows the approval card once with a made-up app; the answer is discarded.
    public static readonly bool DebugApproval = !OffScreen && HasArg("--debug-approval");
    public static readonly bool DebugCrash = !OffScreen && HasArg("--debug-crash");
    public static readonly bool DebugTray = !OffScreen && HasArg("--debug-tray");
    public static readonly bool Debug3DFail = HasArg("--debug-3d-fail");
    public static readonly bool Debug3D = HasArg("--debug-3d") || Debug3DFail;
    public static readonly bool DebugPoke = HasArg("--debug-poke");
    public static readonly bool Debug3DDump = HasArg("--debug-3d-dump");
    public static readonly bool DebugSettings = !OffScreen && HasArg("--debug-settings");
    public static readonly bool DebugMain = HasArg("--debug-main");
    public static readonly bool DebugQuickPanel = !OffScreen && HasArg("--debug-quickpanel");
    public static readonly bool DebugTrayMenu = !OffScreen && HasArg("--debug-traymenu");
#if DEBUG
    // Forces Desk Pal Evolution (Pro) on without the Store; the forced state is never saved. Debug builds only, so a
    // Release, Store or portable build can never unlock Pro from a command line flag.
    public static readonly bool DebugPro = HasArg("--debug-pro");
#else
    public const bool DebugPro = false;
#endif
    // With --debug-quickpanel: drag Bloop away through the drag code (no real input), and optionally close the
    // panel while it is away.
    public static readonly bool DebugBloopDrag = HasArg("--debug-bloop-drag");
    public static readonly bool DebugBloopActivate = HasArg("--debug-bloop-activate");
    public static readonly bool DebugBloopExit =HasArg("--debug-bloop-exit");
    // --debug-gesture=<region>:<gesture>[,...] (or "all"): synthetic gestures fed to the Home Bloop's own touch handler.
    public static readonly string? DebugGesture = ArgValue("--debug-gesture=");
    // --debug-page=<home|bloop|garden|settings>: with --debug-main, opens the main window on that page.
    public static readonly string? DebugPage = ArgValue("--debug-page=");
    // --debug-wizard-page=<0-2>: opens the welcome wizard on that page.
    // --debug-wizard-hc: draws the welcome wizard with a high-contrast palette (a stand-in for Windows contrast themes).
    public static readonly bool DebugWizardHc = HasArg("--debug-wizard-hc");
    public static readonly int DebugWizardPage = !OffScreen && int.TryParse(ArgValue("--debug-wizard-page="), out var wizardPage) ? wizardPage : -1;
#if DEBUG
    // --debug-tour=<step>: opens the Explore Desk Pal tour at that step (0-based). Debug builds only.
    public static readonly int DebugTour = !OffScreen && int.TryParse(ArgValue("--debug-tour="), out var tourStep) ? tourStep : -1;
#else
    public const int DebugTour = -1;
#endif
    // --debug-scene=<language-sheet|remove-undo|day-bottom|tour:<step>>: with --debug-main, puts the main window in that state a moment after it
    // is up (the capture run uses it for states that need a click: the sheet, the toast, the scrolled day column). It calls the same
    // code a click calls; it never sends input.
    public static readonly string? DebugScene = IsDebugRunStart() ? ArgValue("--debug-scene=") : null;
    private static bool IsDebugRunStart() => OffScreen || HasArg("--debug-main");
    // --debug-whatsnew: opens the What's new window at start (UI checks).
    public static readonly bool DebugWhatsNew = !OffScreen && HasArg("--debug-whatsnew");
    public static readonly bool IsDebugRun = OffScreen || DebugWhatsNew || DebugSettings || DebugMain || DebugEyeCue || DebugNudge || DebugApproval || DebugCrash || DebugTray || DebugQuickPanel || DebugTrayMenu || Debug3D || DebugPoke || DebugPro || DebugTour >= 0 || DebugWizardPage >= 0 || DebugGesture is not null;

    // Debug runs keep their own state and log so they never touch the real ones.
    // DESKPAL_DEBUG_DATA_DIR moves the data root to a test folder. It wins even without a debug flag, so a mistyped
    // flag in a test launch can never fall through to the real profile.
    public static readonly string Dir = Environment.GetEnvironmentVariable("DESKPAL_DEBUG_DATA_DIR") is { Length: > 0 } custom
        ? custom
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DeskPal", IsDebugRun ? "debug" : "");
    // A test copy: its own data root (DESKPAL_DEBUG_DATA_DIR) or a debug run. It leaves no notification or link registration behind.
    public static readonly bool TestDataRoot = NotificationRegistrationPolicy.IsTestDataRoot(
        Environment.GetEnvironmentVariable(OffscreenMode.DataDirVariable), IsDebugRun);
    public static readonly string SettingsPath = Path.Combine(Dir, "settings.json");
    public static readonly string StatePath = Path.Combine(Dir, "state.json");

    private static string? ArgValue(string prefix) =>
        Environment.GetCommandLineArgs().Skip(1).FirstOrDefault(a => a.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))?[prefix.Length..];

    private static bool HasArg(string name) =>
        Environment.GetCommandLineArgs().Skip(1).Any(a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));
}

public static class Logger
{
    private static readonly object LogLock = new();

    public static void Log(string message)
    {
        CrashReporting.Breadcrumb(message);
        try
        {
            var dir = Path.Combine(AppData.Dir, "logs");
            Directory.CreateDirectory(dir);
            lock (LogLock)
                File.AppendAllText(Path.Combine(dir, "deskpal.log"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}{Environment.NewLine}");
        }
        catch { }
    }
}

