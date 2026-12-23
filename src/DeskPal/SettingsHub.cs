using DeskPal.Core;

namespace DeskPal;

// Single owner of the live settings object: saves it, restarts the timers and tells every view to refresh.
public sealed class SettingsHub
{
    private readonly NudgeScheduler _scheduler;

    public SettingsHub(DeskPalSettings settings, NudgeScheduler scheduler, SettingsFile file, StateFile stateFile)
    {
        Settings = settings;
        _scheduler = scheduler;
        File = file;
        StateFile = stateFile;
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

    // The streaks and care points file, behind the same guard. The settings file's line comes first in the shell's one status line.
    public StateFile StateFile { get; }

    public event Action? Changed;

    // Raised when the settings file could not be written, so the app can say so (once) instead of losing changes silently.
    // True when the lost change is switching crash reports off: that is said again, also after an earlier notice.
    public event Action<bool>? SaveFailed;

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

    // Why the last Restore did not work; null when none was tried, after a save that worked and once the offer is another one or gone.
    public RestoreFailure? RestoreFailed { get; set; }

    // True when settings could not be read/written cleanly and changes may not persist.
    // A newer file is its own state with its own status line (SettingsFile.StatusLine), not "could not save".
    public bool SaveBlocked { get; private set; }

    // System tray icon status, updated by App so pages can show a Retry action when creation exhausts.
    public bool TrayIconCreated { get; private set; }
    public bool TrayIconFailed { get; private set; }
    public string? TrayLastError { get; private set; }

    public void SetTrayStatus(bool created, bool failed, string? error = null)
    {
        if (TrayIconCreated == created && TrayIconFailed == failed && string.Equals(TrayLastError, error, StringComparison.Ordinal)) return;
        TrayIconCreated = created;
        TrayIconFailed = failed;
        TrayLastError = failed ? error : null;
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

    private void RefreshSaveBlocked() =>
        SaveBlocked = JsonFileStore.IsWriteProtected(AppData.SettingsPath) && !File.IsNewerVersion;

    // A settings file that was locked at start is read again as soon as it opens: what it holds and what was changed meanwhile come
    // together in the live settings (SettingsFile.TryResume), which are then saved. False while there is nothing new.
    public bool ResumeSettings()
    {
        var result = File.TryResume(Settings, DateTimeOffset.Now);
        if (result is SettingsResumeResult.NotNeeded or SettingsResumeResult.StillUnreadable) return false;
        Logger.Log("settings file could be read after all: " + result);
        if (result == SettingsResumeResult.Resumed) Commit(reminders: true);
        else
        {
            RestoreFailed = null; // a newer file: nothing of this run waits to be saved
            RefreshSaveBlocked();
            RaiseChanged();
        }
        return true;
    }

    // "Try again" on the notice that settings are not saved.
    public void RetrySave()
    {
        if (!ResumeSettings()) Commit(reminders: true);
    }

    // True when the latest Commit wrote the file, even if a later step of that Commit threw.
    public bool LastSaveSucceeded { get; private set; }

    // Apps that lost their place in a full list when the settings file was read late, without the ones allowed again since.
    public IReadOnlyList<string> AppsOverLimit() => File.AppsOverLimit.Except(Settings.ApprovedControlApps, StringComparer.OrdinalIgnoreCase).ToList();

    private bool _turningCrashReportsOff;

    // The user's own choice, wherever it is made. Off stops the sending first and is saved after that: a slow or failed save
    // lets no report out, and reports stay off for this run.
    public bool ChooseCrashReports(bool on)
    {
        Settings.ChooseCrashReports(on);
        if (!on) CrashReporting.TurnOff();
        else CrashReporting.TurnOn();
        _turningCrashReportsOff = !on;
        RestoreFailed = RestoreFailure.AfterChoice(RestoreFailed, on); // also when the save below fails
        try { return Commit(false); }
        finally { _turningCrashReportsOff = false; }
    }

    // False when the settings file could not be written. A reset names what it sets: the values may be the same as before.
    public bool Commit(bool reminders, params string[] reset)
    {
        if (reset.Length > 0) File.Touch(reset);
        var saved = true;
        LastSaveSucceeded = false;
        try { saved = File.Save(Settings) == SettingsSaveResult.Saved; }
        catch (Exception ex) { saved = false; Logger.Log("settings save failed: " + ex.Message); SaveFailed?.Invoke(_turningCrashReportsOff); }
        LastSaveSucceeded = saved;
        if (saved) RestoreFailed = null;
        SaveBlocked = !File.IsNewerVersion && (!saved || JsonFileStore.IsWriteProtected(AppData.SettingsPath));
        if (reminders) _scheduler.ApplySettings();
        Changed?.Invoke();
        return saved;
    }
}
