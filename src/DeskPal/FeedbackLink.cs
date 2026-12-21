using Windows.System;

namespace DeskPal;

// Helper for the "Send feedback" link used across the app.
internal static class FeedbackLink
{
    private const string FeedbackEmail = "mindthaapp@gmail.com";

    private static string AppVersion => System.Reflection.Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3) ?? "0.0.0";

    public static Uri Draft()
    {
        var subject = "Desk Pal feedback";
        var body = "\r\n\r\n" + AppVersion;
        return new Uri($"mailto:{FeedbackEmail}?subject={Uri.EscapeDataString(subject)}&body={Uri.EscapeDataString(body)}");
    }

    public static async void Open()
    {
        if (OffscreenGate.Blocked("feedback mail")) return;
        try { await Launcher.LaunchUriAsync(Draft()); }
        catch (Exception ex) { Logger.Log("feedback link failed: " + ex.Message); }
    }
}
