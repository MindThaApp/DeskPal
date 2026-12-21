using System.Globalization;

namespace DeskPal.Core;

// Clock times shown to the user follow the Windows regional format (12-hour with AM/PM or 24-hour), never a fixed pattern.
public static class RegionTime
{
    public static string Short(DateTimeOffset at, CultureInfo? culture = null) =>
        at.ToString("t", culture ?? CultureInfo.CurrentCulture);

    public static string Short(TimeOnly at, CultureInfo? culture = null) =>
        at.ToString("t", culture ?? CultureInfo.CurrentCulture);

    // "Mon 08:00" style for a time that is not today; just the time for today.
    public static string DayAndTime(DateTimeOffset at, DateTimeOffset now, CultureInfo? culture = null)
    {
        culture ??= CultureInfo.CurrentCulture;
        var time = Short(at, culture);
        return at.Date == now.Date ? time : culture.DateTimeFormat.GetAbbreviatedDayName(at.DayOfWeek) + " " + time;
    }
}
