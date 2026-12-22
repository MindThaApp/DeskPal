namespace DeskPal.Core;

// Whether a selection reported by a Settings choice is the user's change. A list can report its first selection late,
// after the load guard is lifted, and a choice that is turned off shows what actually happens instead of what is
// saved; neither may write over the saved value. Only a different, available option chosen outside loading saves.
public static class SettingsChoiceSave
{
    public static bool ShouldSave(int selectedIndex, int savedIndex, bool choiceAvailable, bool loading) =>
        !loading && choiceAvailable && selectedIndex >= 0 && selectedIndex != savedIndex;
}
