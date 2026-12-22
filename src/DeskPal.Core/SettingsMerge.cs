using System.Reflection;
using System.Text.Json;

namespace DeskPal.Core;

// Brings the live settings of a run that began with defaults (the file was locked) up to date with what the file holds. Each
// setting comes from the file unless the user changed it meanwhile: then it differs from what the run began with, and stays. It
// goes over the properties themselves, so a setting added later is never forgotten here.
internal static class SettingsMerge
{
    // Settings that belong together or have a rule of their own.
    private static readonly HashSet<string> OwnRule =
    [
        nameof(DeskPalSettings.CrashReports), nameof(DeskPalSettings.CrashChoiceGap), nameof(DeskPalSettings.ApprovedControlApps), nameof(DeskPalSettings.Pro),
        nameof(DeskPalSettings.Language), nameof(DeskPalSettings.PendingLanguageRevert), nameof(DeskPalSettings.PendingLanguageRevertAt), nameof(DeskPalSettings.PendingLanguageRevertText),
    ];

    // live is changed in place: the licence, the timers and the pages all hold on to it and to the objects in it.
    public static void Into(DeskPalSettings live, DeskPalSettings start, DeskPalSettings saved)
    {
        Properties(live, start, saved, OwnRule);
        Licence(live.Pro, saved.Pro);

        // A choice of the user clears the reason, so it is told apart from "off" and "on and off again".
        if (live.CrashChoiceGap == start.CrashChoiceGap)
        {
            live.CrashReports = saved.CrashReports;
            live.CrashChoiceGap = saved.CrashChoiceGap;
        }

        // Apps allowed meanwhile are added to the ones allowed before.
        foreach (var app in saved.ApprovedControlApps.AsEnumerable().Reverse())
            if (!live.ApprovedControlApps.Contains(app, StringComparer.OrdinalIgnoreCase)) live.ApprovedControlApps.Insert(0, app);

        if (live.Language == start.Language && live.PendingLanguageRevert is null)
        {
            live.Language = saved.Language;
            live.PendingLanguageRevert = saved.PendingLanguageRevert;
            live.PendingLanguageRevertAt = saved.PendingLanguageRevertAt;
            live.PendingLanguageRevertText = saved.PendingLanguageRevertText;
        }
        // The way back leads to the language the user had saved, not to the one of this run.
        else if (live.PendingLanguageRevert == start.Language) live.PendingLanguageRevert = saved.Language;
    }

    // The trial starts once: the earliest start counts. Of two Store answers the newer one counts, and a notice stays seen.
    private static void Licence(ProLicenceRecord live, ProLicenceRecord saved)
    {
        if (saved.TrialStartedAt is { } before && !(live.TrialStartedAt < before)) live.TrialStartedAt = before;
        if (live.StoreCheckedAt is null || saved.StoreCheckedAt >= live.StoreCheckedAt)
        {
            live.StoreOwned = saved.StoreOwned;
            live.StoreCheckedAt = saved.StoreCheckedAt;
        }
        live.EndingToastShown |= saved.EndingToastShown;
        live.ExpirySummaryShown |= saved.ExpirySummaryShown;
    }

    private static void Properties(object live, object start, object saved, HashSet<string>? except = null)
    {
        foreach (var p in live.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!p.CanRead || !p.CanWrite || p.GetIndexParameters().Length > 0 || except?.Contains(p.Name) == true) continue;
            var (l, s, f) = (p.GetValue(live), p.GetValue(start), p.GetValue(saved));
            // A group such as Appearance: setting by setting.
            if (l is not null && s is not null && f is not null && p.PropertyType.IsClass && p.PropertyType.Assembly == typeof(SettingsMerge).Assembly)
                Properties(l, s, f);
            else if (JsonSerializer.Serialize(l, p.PropertyType) == JsonSerializer.Serialize(s, p.PropertyType))
                p.SetValue(live, f);
        }
    }
}
