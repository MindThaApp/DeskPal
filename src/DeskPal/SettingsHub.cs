using DeskPal.Core;

namespace DeskPal;

// Single owner of the live settings object: saves it, restarts the timers and tells every view to refresh.
public sealed class SettingsHub(DeskPalSettings settings, NudgeScheduler scheduler)
{
    public DeskPalSettings Settings { get; } = settings;

    public event Action? Changed;

    // Raised when the settings file could not be written, so the app can say so (once) instead of losing changes silently.
    public event Action? SaveFailed;

    // Set once the Automation Portal link is running; the settings page reads its skipped-events count.
    public AutomationPortalLink? Link { get; set; }

    // Saves the new language and restarts Desk Pal. With revert the user must confirm within 30 seconds after the restart.
    public Action<string, bool>? ChangeLanguage { get; set; }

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
        try { JsonFileStore.Save(AppData.SettingsPath, Settings); }
        catch (Exception ex) { saved = false; Logger.Log("settings save failed: " + ex.Message); SaveFailed?.Invoke(); }
        LastSaveSucceeded = saved;
        if (reminders) scheduler.ApplySettings();
        Changed?.Invoke();
        return saved;
    }
}
