namespace DeskPal.Core;

public enum NotificationRegistrationKind { NotYet, Registered, Failed, TestCopy }

// What the start step that sets up Windows notifications found. Detail is for "Copy details" and the log only.
public readonly record struct NotificationRegistration(NotificationRegistrationKind Kind, int HResult = 0, string? Detail = null)
{
    public static NotificationRegistration NotYet => new(NotificationRegistrationKind.NotYet);
    public static NotificationRegistration Registered => new(NotificationRegistrationKind.Registered);
    public static NotificationRegistration TestCopy => new(NotificationRegistrationKind.TestCopy);
    public static NotificationRegistration Failed(int hresult, string? detail) => new(NotificationRegistrationKind.Failed, hresult, detail);

    public bool ToastsAvailable => Kind == NotificationRegistrationKind.Registered;
}

// Reminders never depend on Windows notifications: without them they appear in Desk Pal's own card, and Settings says
// why with one line per cause.
public static class NotificationAvailability
{
    public static bool UseInAppCard(bool preferCard, NotificationRegistration registration) =>
        preferCard || !registration.ToastsAvailable;

    // A notice about the user's own data (the streaks file) is never dropped: without Windows notifications it appears in
    // Desk Pal's card instead.
    public static bool DataNoticeInApp(NotificationRegistration registration) => !registration.ToastsAvailable;

    // The card or notification choice only means something while Windows notifications work.
    public static bool StyleChoiceEnabled(NotificationRegistration registration) =>
        registration.Kind is NotificationRegistrationKind.Registered or NotificationRegistrationKind.NotYet;

    public static (string Key, object[] Args)? StatusLine(NotificationRegistration registration) => registration.Kind switch
    {
        NotificationRegistrationKind.Failed => ("Settings_Notifications_Failed", [Code(registration.HResult)]),
        NotificationRegistrationKind.TestCopy => ("Settings_Notifications_TestCopy", []),
        _ => null,
    };

    public static string? Details(NotificationRegistration registration) =>
        registration.Kind == NotificationRegistrationKind.Failed
            ? "Windows notifications: " + (string.IsNullOrWhiteSpace(registration.Detail) ? Code(registration.HResult) : registration.Detail.Trim())
            : null;

    public static string Code(int hresult) => "0x" + hresult.ToString("X8", System.Globalization.CultureInfo.InvariantCulture);
}
