namespace DeskPal.Core;

// How a resource name written in a .resw file ("Home_EyeNow.Content") is asked for from code. The resource system keeps a
// dotted name as a path ("Home_EyeNow/Content"), and the loader does not turn a dot into a slash for the caller: asking
// for the dotted form returns nothing, and the key itself ended up on screen as text.
public static class ResourceKeys
{
    public static string ToPriName(string key) => key.Replace('.', '/');

    // Looks a key up through the loader's own call (empty text means "not found", as ResourceLoader.GetString answers).
    // A dotted key is asked for as a path first; the key itself is the answer only when nothing is found.
    public static string Resolve(string key, Func<string, string?> lookup)
    {
        if (IsPropertyKey(key))
        {
            var byPath = lookup(ToPriName(key));
            if (!string.IsNullOrEmpty(byPath)) return byPath;
        }
        var value = lookup(key);
        return string.IsNullOrEmpty(value) ? key : value;
    }

    public static bool IsPropertyKey(string key) => key.Contains('.');
}
