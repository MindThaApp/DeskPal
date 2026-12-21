namespace DeskPal.Core;

public enum LanguageSheetKind
{
    // The language in use is selected; nothing is waiting.
    Current,
    // Another language is selected: Desk Pal restarts to switch, and asks within 30 seconds whether to keep it.
    ChoiceWaiting,
    // The settings file is from a newer Desk Pal and cannot be written: the language cannot be saved.
    Blocked,
}

public sealed record LanguageSheetInput(string CurrentTag, string? ChosenTag, string? WindowsTag, bool SettingsReadOnly);

// The language sheet in Settings > Language: the card shows the language in use by its own name; the sheet lists every
// shipped language by its own name (the user's language first, then English, a divider, the rest A-Z) and picking one shows
// one honest line: Desk Pal restarts to apply it (the setting saves first, and there is a way back for 30 seconds).
public sealed record LanguageSheetState(
    LanguageSheetKind Kind,
    LanguageInfo Current,
    LanguageInfo? Chosen,
    string StatusKey,
    bool ApplyVisible,
    bool ApplyEnabled,
    string? ApplyDisabledReasonKey)
{
    public static LanguageSheetState Evaluate(LanguageSheetInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var all = SupportedLanguages.All;
        var current = LanguageList.Match(input.CurrentTag, all) ?? LanguageList.Match(input.WindowsTag, all) ?? all.First(l => l.Tag == SupportedLanguages.Fallback);
        var chosen = string.IsNullOrWhiteSpace(input.ChosenTag) ? null : LanguageList.Match(input.ChosenTag, all);
        if (chosen is not null && chosen.Tag == current.Tag) chosen = null;
        if (input.SettingsReadOnly)
            return new(LanguageSheetKind.Blocked, current, chosen, "Language_Sheet_Blocked", chosen is not null, false, "Language_Sheet_Blocked");
        if (chosen is null)
            return new(LanguageSheetKind.Current, current, null, "Language_Sheet_Current", false, false, null);
        return new(LanguageSheetKind.ChoiceWaiting, current, chosen, "Language_Sheet_Choice", true, true, null);
    }

    // Every row the sheet shows, in order, with the divider as null.
    public static IReadOnlyList<LanguageInfo?> Rows(string? windowsTag) =>
        LanguageList.Order(SupportedLanguages.All, windowsTag).Select(r => r.Language).ToList();
}
