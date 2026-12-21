namespace DeskPal.Core;

// How a resource name written in a .resw file ("Home_EyeNow.Content") is asked for from code. The resource system keeps a
// dotted name as a path ("Home_EyeNow/Content"), and the loader does not turn a dot into a slash for the caller: asking
// for the dotted form returns nothing, and the key itself ended up on screen as text.
public static class ResourceKeys
{
    public static string ToPriName(string key) => key.Replace('.', '/');

    public static bool IsPropertyKey(string key) => key.Contains('.');
}
