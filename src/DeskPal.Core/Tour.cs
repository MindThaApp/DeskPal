namespace DeskPal.Core;

// One stop of the "Explore Desk Pal" tour. The text lives in the string table under Tour_<Id>_Title / _Body / _Tip.
// Page is the main window page the "Show me" button opens (null when the stop has nothing to open);
// SectionKey is the string key of a Settings section heading to scroll to.
public sealed record TourStep(string Id, string? Page, string? SectionKey, string Glyph, bool IsWelcome = false);

// The tour's stops, in order. Adding a stop is one line here plus its three strings.
public static class TourSteps
{
    public const string WelcomeId = "welcome";
    public const string WelcomeEndId = "welcome-end";

    public static IReadOnlyList<TourStep> Default { get; } =
    [
        new(WelcomeId, "home", null, "", true),
        new("tray", null, null, ""),
        new("home", "home", null, ""),
        new("today", "today", null, ""),
        new("bloop", "bloop", null, ""),
        new("garden", "garden", null, ""),
        new("reminders", "settings", "Settings_Section_Reminders", ""),
        new("hours", "settings", "Settings_Section_WorkingHours", ""),
        new("appearance", "settings", "Settings_Section_Appearance", ""),
        new("language", "settings", "Settings_Section_Language", ""),
        new("privacy", "settings", "Settings_Section_Privacy", ""),
        new("pro", "pro", null, ""),
        new(WelcomeEndId, "home", null, "", true),
    ];
}

// The tour's state machine, free of any UI: position, back, next, skip and Esc. The window only draws it.
public sealed class TourFlow
{
    private readonly IReadOnlyList<TourStep> _steps;

    public TourFlow(IReadOnlyList<TourStep>? steps = null, int start = 0)
    {
        _steps = steps ?? TourSteps.Default;
        if (_steps.Count == 0) throw new ArgumentException("A tour needs at least one step.", nameof(steps));
        Index = Math.Clamp(start, 0, _steps.Count - 1);
    }

    public IReadOnlyList<TourStep> Steps => _steps;
    public int Index { get; private set; }
    public TourStep Current => _steps[Index];
    public int Count => _steps.Count;
    public bool IsFirst => Index == 0;
    public bool IsLast => Index == _steps.Count - 1;

    // True once the tour is over: finished on the last stop, or skipped or dismissed with Esc.
    public bool Ended { get; private set; }
    public bool Skipped { get; private set; }

    // Moves on; on the last stop it finishes the tour instead. Returns false when nothing changed.
    public bool Next()
    {
        if (Ended) return false;
        if (IsLast) { Ended = true; return true; }
        Index++;
        return true;
    }

    public bool Back()
    {
        if (Ended || IsFirst) return false;
        Index--;
        return true;
    }

    public void Skip()
    {
        if (Ended) return;
        Skipped = true;
        Ended = true;
    }

    // Esc is the same as Skip.
    public void Escape() => Skip();
}
