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

    /// <summary>The settings were restored, but the state was not and could not be saved either: no restart, so that nothing is lost.</summary>
    SettingsOnly,

    /// <summary>What was restored is in place, and nothing else waits to be saved.</summary>
    Restart,
}

/// <summary>
/// Why the last Restore did not end in a restart, as Home says it: a resource key and the name of the file it is about. Each try makes
/// a new one, so a view that compares references sees a second failure with the same text too.
/// </summary>
public sealed class RestoreFailure(RestoreResult result, string swappedFile)
{
    public RestoreResult Result { get; } = result;

    public string Key { get; } = result switch
    {
        RestoreResult.ChoiceNotSaved => "Restore_ChoiceNotSaved",
        RestoreResult.SettingsNotSaved => "Restore_SettingsNotSaved",
        RestoreResult.StateNotSaved => "Restore_StateNotSaved",
        RestoreResult.SettingsOnly => "Restore_SettingsOnly",
        _ => "Restore_Nothing",
    };

    /// <summary>The file whose swap was tried first; only "Restore_Nothing" names it.</summary>
    public object[] Args { get; } = result == RestoreResult.NothingRestored ? [Path.GetFileName(swappedFile)] : [];

    /// <summary>The same after the user's own switch for crash reports: turned on, there is no switched-off choice left to save.</summary>
    public static RestoreFailure? AfterChoice(RestoreFailure? failure, bool on) =>
        on && failure?.Result == RestoreResult.ChoiceNotSaved ? null : failure;
}

/// <summary>One of the two files, as the app sees it when the user presses Restore.</summary>
/// <param name="Path">The file.</param>
/// <param name="Swap">Swaps the offered version in; null when none is on offer. False: the file is as it was.</param>
/// <param name="Unsaved">True while values of this run are only in memory. Never for a newer file, which is not written.</param>
/// <param name="Save">Saves the values of this run to the file; true when nothing of it is unsaved any more.</param>
/// <param name="KeepLive">Writes the values of this run to a copy next to the file (<see cref="SettingsRestore.KeepLive{T}"/>).</param>
public sealed record RestoreFile(string Path, Func<bool>? Swap, Func<bool> Unsaved, Func<bool> Save, Func<bool> KeepLive);

/// <summary>Restores settings from a save that did not finish, without turning crash reports on: only the user's own switch does that.</summary>
public static class SettingsRestore
{
    /// <summary>
    /// Runs the swaps that are on offer and says whether the app restarts. Values of this run that are only in memory are never lost:
    /// those of a file on offer go to a copy first, those of the other file are saved. All of that comes before the first swap, so a
    /// refusal leaves both files and both offers as they were. A settings swap that fails ends the try before the state is touched.
    /// <paramref name="choiceAtRisk"/>: see <see cref="NextStartMayTurnReportsOn"/>.
    /// </summary>
    public static RestoreResult Run(RestoreFile settings, RestoreFile state, Func<bool> choiceAtRisk)
    {
        if (settings.Swap is null && state.Swap is null) return RestoreResult.NothingRestored;

        // Copies come before saves: they change neither file.
        if (settings.Swap is not null && settings.Unsaved() && !settings.KeepLive()) return RestoreResult.SettingsNotSaved;
        if (state.Swap is not null && state.Unsaved())
        {
            if (!state.KeepLive()) return RestoreResult.StateNotSaved;
            // If its swap failed after the settings swap, the state would have to be saved: not possible while the file is in use.
            if (settings.Swap is not null && !JsonFileStore.CanReplace(state.Path)) return RestoreResult.StateNotSaved;
        }
        if (settings.Swap is null && (settings.Unsaved() || choiceAtRisk()))
        {
            var saved = settings.Save();
            if (choiceAtRisk()) return RestoreResult.ChoiceNotSaved;
            if (!saved) return RestoreResult.SettingsNotSaved;
        }
        if (state.Swap is null && state.Unsaved() && !state.Save()) return RestoreResult.StateNotSaved;

        if (settings.Swap is null) return state.Swap!() ? RestoreResult.Restart : RestoreResult.NothingRestored;
        if (!settings.Swap()) return RestoreResult.NothingRestored;
        if (state.Swap is null || state.Swap()) return RestoreResult.Restart;
        // Not restored. With nothing unsaved the file is not written, and the next start offers it again.
        return !state.Unsaved() || state.Save() ? RestoreResult.Restart : RestoreResult.SettingsOnly;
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
