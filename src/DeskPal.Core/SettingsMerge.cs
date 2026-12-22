using System.Reflection;

namespace DeskPal.Core;

// Brings the live settings of a run that began with defaults (the file was locked) up to date with the file once it opens: what the
// user set in this run stays, whatever its value (SettingsTouched); all the rest comes from the file. It goes over the properties
// themselves, so a setting added later is not forgotten here.
internal static class SettingsMerge
{
    // Settings that belong together or have a rule of their own.
    private static readonly HashSet<string> OwnRule =
    [
        nameof(DeskPalSettings.CrashReports), nameof(DeskPalSettings.CrashChoiceGap), nameof(DeskPalSettings.ApprovedControlApps), nameof(DeskPalSettings.Pro),
        nameof(DeskPalSettings.Language), nameof(DeskPalSettings.PendingLanguageRevert), nameof(DeskPalSettings.PendingLanguageRevertAt), nameof(DeskPalSettings.PendingLanguageRevertText),
        StartName, EndName,
    ];

    private const string StartName = nameof(DeskPalSettings.WorkingHours) + "." + nameof(WorkingHours.Start);
    private const string EndName = nameof(DeskPalSettings.WorkingHours) + "." + nameof(WorkingHours.End);

    // live is changed in place: the licence, the timers and the pages all hold on to it and to the objects in it. Returns the apps
    // that are no longer allowed because the list is full.
    public static IReadOnlyList<string> Into(DeskPalSettings live, DeskPalSettings start, DeskPalSettings saved, SettingsTouched touched)
    {
        var hours = Hours(live.WorkingHours, saved.WorkingHours, touched.Has(StartName, EndName));
        Properties(live, saved, touched, "");
        live.WorkingHours ??= new WorkingHours();
        (live.WorkingHours.Start, live.WorkingHours.End) = hours;
        Licence(live.Pro, saved.Pro);

        if (!touched.Has(nameof(live.CrashReports), nameof(live.CrashChoiceGap)))
        {
            live.CrashReports = saved.CrashReports;
            live.CrashChoiceGap = saved.CrashChoiceGap;
        }

        if (!touched.Has(nameof(live.Language), nameof(live.PendingLanguageRevert), nameof(live.PendingLanguageRevertAt), nameof(live.PendingLanguageRevertText)))
        {
            live.Language = saved.Language;
            live.PendingLanguageRevert = saved.PendingLanguageRevert;
            live.PendingLanguageRevertAt = saved.PendingLanguageRevertAt;
            live.PendingLanguageRevertText = saved.PendingLanguageRevertText;
        }
        // The way back leads to the language the user had saved, not to the one of this run.
        else if (live.PendingLanguageRevert == start.Language) live.PendingLanguageRevert = saved.Language;

        // A full list makes room as it always does: the app allowed longest ago goes.
        var apps = touched.Apps(saved.ApprovedControlApps);
        var over = apps.Take(Math.Max(0, apps.Count - DeskPalSettings.MaxApprovedApps)).ToList();
        live.ApprovedControlApps.Clear();
        live.ApprovedControlApps.AddRange(apps.Skip(over.Count));
        return over;
    }

    // Start and end are one choice: half of one and half of the other can end before it starts.
    private static (TimeOnly Start, TimeOnly End) Hours(WorkingHours? live, WorkingHours? saved, bool touched)
    {
        foreach (var hours in touched ? new[] { live, saved } : [saved])
            if (hours is not null && hours.End > hours.Start) return (hours.Start, hours.End);
        var standard = new WorkingHours();
        return (standard.Start, standard.End);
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

    private static void Properties(object live, object saved, SettingsTouched touched, string prefix)
    {
        foreach (var p in PropertiesOf(live))
        {
            var name = prefix + p.Name;
            if (OwnRule.Contains(name)) continue;
            var (l, s) = (p.GetValue(live), p.GetValue(saved));
            if (l is not null && s is not null && IsGroup(p)) Properties(l, s, touched, name + ".");
            else if (!touched.Has(name)) p.SetValue(live, s);
        }
    }

    internal static IEnumerable<PropertyInfo> PropertiesOf(object group) =>
        group.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(static p => p.CanRead && p.CanWrite && p.GetIndexParameters().Length == 0);

    // A group such as Appearance goes setting by setting.
    internal static bool IsGroup(PropertyInfo p) => p.PropertyType.IsClass && p.PropertyType.Assembly == typeof(SettingsMerge).Assembly;
}
