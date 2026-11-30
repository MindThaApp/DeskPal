namespace DeskPal.Core;

public enum WhatsNewGroup { Fixed, New }

// One card of the What's new window. Key is the resource prefix: <Key>_Title and <Key>_Body.
public sealed record WhatsNewCard(WhatsNewGroup Group, string Key, string? Page);

// The cards of this release, problems people ran into first and new things after. The window shows them in this order.
public static class WhatsNewPlan
{
    public const int MaxCards = 6;

    public static IReadOnlyList<WhatsNewCard> Cards { get; } =
    [
        new(WhatsNewGroup.Fixed, "WhatsNew_Fix1", null),
        new(WhatsNewGroup.Fixed, "WhatsNew_Fix2", null),
        new(WhatsNewGroup.New, "WhatsNew_New1", "settings"),
        new(WhatsNewGroup.New, "WhatsNew_New2", "settings"),
        new(WhatsNewGroup.New, "WhatsNew_New3", "settings"),
        new(WhatsNewGroup.New, "WhatsNew_New4", "settings"),
    ];

    // Once per version, and only for someone who has finished first run (a new install gets the welcome instead).
    public static bool ShouldShow(string seenVersion, string currentVersion, bool firstRunShown) =>
        firstRunShown && seenVersion != currentVersion;
}
