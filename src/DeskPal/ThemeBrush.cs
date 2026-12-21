using DeskPal.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI.ViewManagement;

namespace DeskPal;

// Resolves brushes from ThemeDictionaries against the element's own theme (Light, Dark, HighContrast), rather than
// Application.Current.Resources which resolves once against the Windows theme.
internal static class ThemeBrush
{
    public static Brush? Resolve(FrameworkElement element, string brushKey)
    {
        bool highContrast;
        try { highContrast = new AccessibilitySettings().HighContrast; } catch { highContrast = false; }
        bool? requestedDark = element.RequestedTheme switch
        {
            ElementTheme.Dark => true,
            ElementTheme.Light => false,
            _ => null,
        };
        var theme = DpPalette.ThemeDictionaryKey(highContrast, requestedDark, element.ActualTheme == ElementTheme.Dark);
        var root = Application.Current.Resources;
        if (Find(root, brushKey, theme) is Brush themed) return themed;
        if (Find(root, brushKey, "Default") is Brush fallback) return fallback;
        return root.TryGetValue(brushKey, out var value) ? value as Brush : null;
    }

    private static object? Find(ResourceDictionary dictionary, string key, string theme)
    {
        if (dictionary.ThemeDictionaries.TryGetValue(theme, out var found) && found is ResourceDictionary themed && themed.TryGetValue(key, out var value))
            return value;
        for (var i = dictionary.MergedDictionaries.Count - 1; i >= 0; i--)
        {
            if (Find(dictionary.MergedDictionaries[i], key, theme) is { } result)
                return result;
        }
        return null;
    }
}
