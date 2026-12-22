using DeskPal.Core;

namespace DeskPal;

// Single owner of the live settings object: saves it, restarts the timers and tells every view to refresh.
public sealed class SettingsHub
{
    private readonly NudgeScheduler _scheduler;

    public SettingsHub(DeskPalSettings settings, NudgeScheduler scheduler, SettingsFile file)
    {
        Settings = settings;
        _scheduler = scheduler;
        File = file;
        SaveBlocked = JsonFileStore.IsWriteProtected(AppData.SettingsPath) && !file.IsNewerVersion;
        // Removing an allowed app is two steps (Remove with Undo): out of use at once, deleted from the settings when the toast
        // runs out. The delete is this app's own settings list, saved through Commit; if the save fails the app goes back in.
        Removals = new RemoveUndoModel<string>(
            keyOf: app => app,
            find: app => settings.ApprovedControlApps.FirstOrDefault(a => string.Equals(a, app, StringComparison.OrdinalIgnoreCase)),
            delete: apps =>
            {
                var before = settings.ApprovedControlApps.ToList();
                foreach (var app in apps) settings.ApprovedControlApps.RemoveAll(a => string.Equals(a, app, StringComparison.OrdinalIgnoreCase));
                if (Commit(false)) return true;
                settings.ApprovedControlApps.Clear();
                settings.ApprovedControlApps.AddRange(before);
                return false;
            });
    }

    public DeskPalSettings Settings { get; }

    // Remove with Undo for the apps allowed to control Desk Pal: a removal waiting for its toast is out of use already.
    public RemoveUndoModel<string> Removals { get; }

    // The allowed apps in use now: the saved list without the removals that are waiting for their Undo toast.
    public IReadOnlyList<string> AllowedApps() => Settings.ApprovedControlApps.Where(a => !Removals.IsPending(a)).ToList();

    public bool IsAllowedApp(string appId) => Settings.ApprovedControlApps.Contains(appId, StringComparer.OrdinalIgnoreCase) && !Removals.IsPending(appId);

    // The settings file and its newer-version guard: when the file comes from a newer Desk Pal nothing is saved over it.
    public SettingsFile File { get; }

    public event Action? Changed;

    // Raised when the settings file could not be written, so the app can say so (once) instead of losing changes silently.
    public event Action? SaveFailed;

    // Set once the Automation Portal link is running; the settings page reads its skipped-events count.
    public AutomationPortalLink? Link { get; set; }

    // Saves the new language and restarts Desk Pal. With revert the user must confirm within 30 seconds after the restart.
    public Action<string, bool>? ChangeLanguage { get; set; }

    // Retries creating the system tray icon if startup retries exhausted.
    public Action? RetryTray { get; set; }

    // Restarts Desk Pal (e.g. after a settings rollback failure or restore).
    public Action? RestartApp { get; set; }

    // Checks for and restores newer unsaved temp files on startup.
    public Func<bool>? HasPendingRestore { get; set; }
    public Action? RestorePending { get; set; }

    // True when settings could not be read/written cleanly and changes may not persist.
    // A newer file is its own state with its own status line (SettingsFile.StatusLine), not "could not save".
    public bool SaveBlocked { get; private set; }
    public DeskPal.Models.PortalErrorCode? LastSaveErrorCode { get; private set; }
    public string? LastSaveErrorDetail { get; private set; }

    // System tray icon status, updated by App so pages can show a Retry action when creation exhausts.
    public bool TrayIconCreated { get; private set; }
    public bool TrayIconFailed { get; private set; }

    public void SetTrayStatus(bool created, bool failed)
    {
        if (TrayIconCreated == created && TrayIconFailed == failed) return;
        TrayIconCreated = created;
        TrayIconFailed = failed;
        Changed?.Invoke();
    }

    // Bloop's interaction sounds. Setting it saves and tells every view (speaker toggles bind to this).
    public bool InteractionSounds
    {
        get => Settings.InteractionSounds;
        set
        {
            if (Settings.InteractionSounds == value) return;
            Settings.InteractionSounds = value;
            Commit(false);
        }
    }

    // Tells every view to refresh without saving anything.
    public void RaiseChanged() => Changed?.Invoke();

    // True when the latest Commit wrote the file, even if a later step of that Commit threw.
    public bool LastSaveSucceeded { get; private set; }

    // False when the settings file could not be written.
    public bool Commit(bool reminders)
    {
        var saved = true;
        LastSaveSucceeded = false;
        try
        {
            saved = File.Save(Settings) == SettingsSaveResult.Saved;
            if (saved)
            {
                LastSaveErrorCode = null;
                LastSaveErrorDetail = null;
            }
        }
        catch (Exception ex)
        {
            saved = false;
            LastSaveErrorCode = PortalErrorInfo.FromException(ex) ?? DeskPal.Models.PortalErrorCode.FileInUse;
            LastSaveErrorDetail = ex.Message;
            Logger.Log("settings save failed: " + ex.Message);
            SaveFailed?.Invoke();
        }
        LastSaveSucceeded = saved;
        SaveBlocked = !File.IsNewerVersion && (!saved || JsonFileStore.IsWriteProtected(AppData.SettingsPath));
        if (SaveBlocked && LastSaveErrorCode is null)
            LastSaveErrorCode = DeskPal.Models.PortalErrorCode.AccessDenied;
        if (reminders) _scheduler.ApplySettings();
        Changed?.Invoke();
        return saved;
    }
}
