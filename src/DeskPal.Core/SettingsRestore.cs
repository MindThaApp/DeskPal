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

    /// <summary>At least one file was restored.</summary>
    Restart,
}

/// <summary>Restores settings from a save that did not finish, without turning crash reports on: only the user's own switch does that.</summary>
public static class SettingsRestore
{
    /// <summary>
    /// Runs the swaps that are on offer (null: none) and says whether the app restarts. A settings swap that fails ends the try before
    /// the state file is touched, so both stay on offer. When only the state is on offer, the restart reads the settings file as it is:
    /// where <paramref name="saveBlocked"/> or <paramref name="choiceAtRisk"/> says so, <paramref name="saveLive"/> saves the settings of
    /// this run first, and while one of them still says so nothing is restored. A newer settings file, which is never written, is neither.
    /// </summary>
    public static RestoreResult Run(Func<bool>? settings, Func<bool>? state, Action saveLive, Func<bool> choiceAtRisk, Func<bool> saveBlocked)
    {
        if (settings is not null)
        {
            if (!settings()) return RestoreResult.NothingRestored;
            state?.Invoke(); // when this fails, the next start offers it again
            return RestoreResult.Restart;
        }
        if (state is null) return RestoreResult.NothingRestored;
        if (saveBlocked() || choiceAtRisk()) saveLive();
        if (choiceAtRisk()) return RestoreResult.ChoiceNotSaved;
        if (saveBlocked()) return RestoreResult.SettingsNotSaved;
        return state() ? RestoreResult.Restart : RestoreResult.NothingRestored;
    }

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
