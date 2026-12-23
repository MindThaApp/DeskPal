using System.Text.Json;
using System.Text.Json.Nodes;

namespace DeskPal.Core;

/// <summary>How "Restore" ended. Only <see cref="Restart"/> restarts the app.</summary>
public enum RestoreResult
{
    /// <summary>No swap worked: the run goes on as before.</summary>
    NothingRestored,

    /// <summary>Crash reports are off, that could not be saved, and the next start could read "on": nothing was restored and the run goes on.</summary>
    ChoiceNotSaved,

    /// <summary>The settings of this run could not be saved and a restart could lose them: nothing was restored and the run goes on.</summary>
    SettingsNotSaved,

    /// <summary>The same for the streaks and today's breaks.</summary>
    StateNotSaved,

    /// <summary>What was restored is in place. A state file that could not be restored is as it was, and the next start offers it again.</summary>
    Restart,
}

/// <summary>
/// Why the last Restore did not end in a restart, as Home says it: a resource key and the name of the file it is about. Each try makes
/// a new one, so a view that compares references sees a second failure with the same text too.
/// </summary>
public sealed class RestoreFailure(RestoreResult result, string settingsPath, string statePath, bool settingsOffered)
{
    public RestoreResult Result { get; } = result;

    public string Key { get; } = result switch
    {
        RestoreResult.ChoiceNotSaved => "Restore_ChoiceNotSaved",
        RestoreResult.SettingsNotSaved => "Restore_SettingsNotSaved",
        RestoreResult.StateNotSaved => "Restore_StateNotSaved",
        _ => "Restore_Nothing",
    };

    /// <summary>The file that could not be saved, or the one whose swap was tried first.</summary>
    public object[] Args { get; } = result switch
    {
        RestoreResult.ChoiceNotSaved => [],
        RestoreResult.SettingsNotSaved => [Path.GetFileName(settingsPath)],
        RestoreResult.StateNotSaved => [Path.GetFileName(statePath)],
        _ => [Path.GetFileName(settingsOffered ? settingsPath : statePath)],
    };

    /// <summary>The same after the user's own switch for crash reports: turned on, there is no switched-off choice left to save.</summary>
    public static RestoreFailure? AfterChoice(RestoreFailure? failure, bool on) =>
        on && failure?.Result == RestoreResult.ChoiceNotSaved ? null : failure;
}

/// <summary>One of the two files, as the app sees it when the user presses Restore.</summary>
/// <param name="Swap">Swaps the offered version in; null when none is on offer. False: the file is as it was.</param>
/// <param name="Unsaved">True while values of this run are only in memory. Never for a newer file, which is not written. Asked about the settings only, never about the state: see <see cref="SettingsRestore.Run"/>.</param>
/// <param name="Save">Saves the values of this run to the file; true when nothing of it is unsaved any more.</param>
/// <param name="KeepLive">Writes the values of this run to a copy next to its file (<see cref="SettingsRestore.KeepLive{T}"/>).</param>
public sealed record RestoreFile(Func<bool>? Swap, Func<bool> Unsaved, Func<bool> Save, Func<bool> KeepLive);

/// <summary>Restores settings from a save that did not finish, without turning crash reports on: only the user's own switch does that.</summary>
public static class SettingsRestore
{
    /// <summary>
    /// Runs the swaps that are on offer and says whether the app restarts. Values of this run that are only in memory are never lost:
    /// those of a file on offer go to a copy first, those of the other file are saved. A state on offer is always copied, and a state not
    /// on offer is always saved: a pause made longer, a day change or a
    /// break that just ended may not be counted as unsaved yet. All of that comes before the first swap, so a refusal leaves both files
    /// and both offers as they were. A settings swap that fails ends the try before a state on offer is swapped in; one that
    /// works always ends in a restart. When the state swap then fails, the state is not saved: a save would make the file newer than its
    /// offer and end it. The breaks of this run are in the copy.
    /// <paramref name="choiceAtRisk"/>: see <see cref="NextStartMayTurnReportsOn"/>.
    /// </summary>
    public static RestoreResult Run(RestoreFile settings, RestoreFile state, Func<bool> choiceAtRisk)
    {
        if (settings.Swap is null && state.Swap is null) return RestoreResult.NothingRestored;

        // Copies come before saves: they change neither file.
        if (settings.Swap is not null && settings.Unsaved() && !settings.KeepLive()) return RestoreResult.SettingsNotSaved;
        if (state.Swap is not null && !state.KeepLive()) return RestoreResult.StateNotSaved;
        if (settings.Swap is null && (settings.Unsaved() || choiceAtRisk()))
        {
            var saved = settings.Save();
            if (choiceAtRisk()) return RestoreResult.ChoiceNotSaved;
            if (!saved) return RestoreResult.SettingsNotSaved;
        }
        if (state.Swap is null && !state.Save()) return RestoreResult.StateNotSaved;

        if (settings.Swap is null) return state.Swap!() ? RestoreResult.Restart : RestoreResult.NothingRestored;
        if (!settings.Swap()) return RestoreResult.NothingRestored;
        state.Swap?.Invoke(); // when it fails, the file stays as it is and the next start offers it again
        return RestoreResult.Restart;
    }

    /// <summary>
    /// Writes values that are only in memory to "&lt;file&gt;.before-restore-&lt;time&gt;.json" next to <paramref name="path"/>. No existing
    /// file is touched, and a copy with the same content is used again. False: there is no such copy.
    /// </summary>
    public static bool KeepLive<T>(string path, T live) where T : class
    {
        try
        {
            SettingsFile.KeepBytes(path, Path.GetFileName(path) + BeforeRestore, JsonFileStore.Bytes(live), TimeProvider.System);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException or NotSupportedException) { return false; }
    }

    internal const string BeforeRestore = ".before-restore-";

    /// <summary>Runs a swap with saves to <paramref name="path"/> blocked. The block stays when it worked and is taken back when it did not.</summary>
    public static bool WithSavesBlocked(string path, Func<bool> swap)
    {
        var blockedHere = JsonFileStore.BlockWrites(path);
        var done = false;
        try { return done = swap(); }
        finally { if (!done && blockedHere) JsonFileStore.AllowWrites(path); }
    }

    /// <summary>
    /// True when crash reports are off now and the next start could have them on: the settings file does not say off. Not while they
    /// are only off because the file cannot be opened: the choice in it is the user's own.
    /// </summary>
    public static bool NextStartMayTurnReportsOn(string path, DeskPalSettings live) =>
        live.CrashReports == CrashReportingMode.Never && live.CrashChoiceGap != CrashChoiceGap.Locked
        && JsonFileStore.ReadOnly<DeskPalSettings>(path)?.CrashReports != CrashReportingMode.Never;

    /// <summary>
    /// Swaps in a temp file found by <see cref="JsonFileStore.FindNewerTemp{T}"/>. While crash reports are off in
    /// <paramref name="live"/> and the temp has them on, a copy that says off is swapped in instead, in one step, and the temp itself
    /// stays as it was. Block writes to <paramref name="path"/> first, so no save comes in between. False: nothing was restored.
    /// </summary>
    public static bool FromTemp(string path, string temp, DeskPalSettings live)
    {
        if (live.CrashReports != CrashReportingMode.Never || JsonFileStore.ReadOnly<DeskPalSettings>(temp)?.CrashReports == CrashReportingMode.Never)
            return JsonFileStore.RestoreFromTemp<DeskPalSettings>(path, temp);

        // The copy is newer than anything, so whether the temp still is the newest is checked here.
        if (!string.Equals(JsonFileStore.FindNewerTemp<DeskPalSettings>(path), temp, StringComparison.OrdinalIgnoreCase)) return false;
        var copy = path + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
        try
        {
            // Changed as JSON, so names this version does not know stay in it.
            if (JsonFileStore.ReadOnly<JsonObject>(temp) is not { } json) return false;
            json[nameof(DeskPalSettings.CrashReports)] = nameof(CrashReportingMode.Never);
            json[nameof(DeskPalSettings.CrashChoiceGap)] = ReasonAfterRestore(live.CrashChoiceGap).ToString();
            _ = json.ToJsonString(); // text that cannot be written shows here, before there is a file
            if (File.Exists(copy)) return false; // not ours
            // Written straight to its own name: a save would go through a second temp file, which could stay behind.
            JsonFileStore.WriteNew(copy, json);
            // Newer than the temp, which would otherwise be offered again after the restart.
            var time = File.GetLastWriteTimeUtc(temp);
            if (File.GetLastWriteTimeUtc(copy) <= time) File.SetLastWriteTimeUtc(copy, time.AddSeconds(1));
            if (JsonFileStore.RestoreFromTemp<DeskPalSettings>(path, copy)) return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException or InvalidOperationException) { }
        RemoveOwnCopy(path, copy);
        return false;
    }

    // The restored file can be read, so "cannot open your settings file" is no longer the reason.
    private static CrashChoiceGap ReasonAfterRestore(CrashChoiceGap gap) => gap == CrashChoiceGap.Locked ? CrashChoiceGap.Missing : gap;

    // Only the copy made above. It stays when a swap was cut short and the settings file is gone: then it is the newest one.
    private static void RemoveOwnCopy(string path, string copy)
    {
        try { if (File.Exists(path) && File.Exists(copy)) File.Delete(copy); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
