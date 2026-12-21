using Microsoft.UI.Xaml;

namespace DeskPal;

// The shared looks defined in App.xaml and Appearance.cs. Code-behind picks them here, so no page names a colour.
internal static class DpStyles
{
    private static Style Get(string key) => (Style)Application.Current.Resources[key];

    // The one main button of a surface, in the app's identity colour.
    public static Style Primary => Get("DpPrimaryButtonStyle");

    // Links and link-like buttons.
    public static Style Link => Get("DpLinkButtonStyle");

    // Secondary text, in the theme's secondary text brush (never faded by Opacity).
    public static Style Secondary => Get("SecondaryTextStyle");

    public static Style SecondaryIcon => Get("SecondaryIconStyle");
}
