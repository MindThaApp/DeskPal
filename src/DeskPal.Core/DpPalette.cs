namespace DeskPal.Core;

public enum DpTheme { Light, Dark, HighContrast }

// The colours of Desk Pal's own chrome: the Midnight Ink identity and the three break families, per theme.
// A value is "#RRGGBB", "#AARRGGBB" or "sys:<SystemColorName>" (high contrast: the Windows contrast theme supplies the colour).
// Appearance.cs puts these into the application resources; the contrast tests resolve them for Light, Dark and the
// four Windows contrast themes.
public static class DpPalette
{
    public const string Identity = "DpIdentityBrush";
    public const string IdentityOn = "DpIdentityOnBrush";
    public const string IdentityHover = "DpIdentityHoverBrush";
    public const string IdentityPressed = "DpIdentityPressedBrush";
    public const string IdentityBorder = "DpIdentityBorderBrush";
    public const string IdentityLink = "DpIdentityLinkBrush";
    public const string IdentityLinkHover = "DpIdentityLinkHoverBrush";
    public const string FamilyMove = "DpFamilyMoveBrush";
    public const string FamilyEyes = "DpFamilyEyesBrush";
    public const string FamilyWater = "DpFamilyWaterBrush";

    public const string SysPrefix = "sys:";
    public const string Highlight = "sys:SystemColorHighlightColor";
    public const string HighlightText = "sys:SystemColorHighlightTextColor";
    public const string Hotlight = "sys:SystemColorHotlightColor";
    public const string WindowText = "sys:SystemColorWindowTextColor";
    public const string ButtonText = "sys:SystemColorButtonTextColor";

    public static readonly IReadOnlyList<string> Keys =
    [
        Identity, IdentityOn, IdentityHover, IdentityPressed, IdentityBorder, IdentityLink, IdentityLinkHover,
        FamilyMove, FamilyEyes, FamilyWater,
    ];

    public static IReadOnlyDictionary<string, string> For(DpTheme theme) => theme switch
    {
        DpTheme.Light => new Dictionary<string, string>
        {
            [Identity] = "#012837", [IdentityOn] = "#FFFFFF",
            [IdentityHover] = "#0E3A4C", [IdentityPressed] = "#1B4A5E",
            [IdentityBorder] = "#00000000",
            [IdentityLink] = "#012837", [IdentityLinkHover] = "#0E3A4C",
            [FamilyMove] = "#B34A0A", [FamilyEyes] = "#4F52D9", [FamilyWater] = "#0A6E69",
        },
        DpTheme.Dark => new Dictionary<string, string>
        {
            [Identity] = "#A3EAF5", [IdentityOn] = "#04222C",
            [IdentityHover] = "#8FDCE9", [IdentityPressed] = "#7ACBD9",
            [IdentityBorder] = "#00000000",
            [IdentityLink] = "#A3EAF5", [IdentityLinkHover] = "#8FDCE9",
            [FamilyMove] = "#FF9F5A", [FamilyEyes] = "#9496FF", [FamilyWater] = "#45C9C0",
        },
        _ => new Dictionary<string, string>
        {
            [Identity] = Highlight, [IdentityOn] = HighlightText,
            [IdentityHover] = Highlight, [IdentityPressed] = Highlight,
            [IdentityBorder] = ButtonText,
            [IdentityLink] = Hotlight, [IdentityLinkHover] = Hotlight,
            [FamilyMove] = WindowText, [FamilyEyes] = WindowText, [FamilyWater] = WindowText,
        },
    };

    // A colour the user picked in Settings > Appearance (Blue, Teal, Violet, Rose, Orange): the same roles, other hues.
    // light = the darker shade (white label), dark = the lighter shade (near-black label).
    public static IReadOnlyDictionary<string, string> ForPreset(DpTheme theme, string lightHex, string darkHex)
    {
        var map = new Dictionary<string, string>(For(theme));
        if (theme == DpTheme.HighContrast) return map;
        var fill = theme == DpTheme.Dark ? darkHex : lightHex;
        map[Identity] = fill;
        map[IdentityOn] = theme == DpTheme.Dark ? "#101010" : "#FFFFFF";
        var rgb = fill.TrimStart('#');
        map[IdentityHover] = "#E6" + rgb;
        map[IdentityPressed] = "#CC" + rgb;
        // On the light page a link needs 4.5:1, so the light shade is darkened a little for text.
        var link = theme == DpTheme.Dark ? fill : Darken(fill, 0.8);
        map[IdentityLink] = link;
        map[IdentityLinkHover] = theme == DpTheme.Dark ? "#E6" + rgb : Darken(fill, 0.7);
        return map;
    }

    private static string Darken(string hex, double factor)
    {
        var h = hex.TrimStart('#');
        int C(int i) => (int)Math.Round(Convert.ToInt32(h.Substring(i, 2), 16) * factor);
        return $"#{C(0):X2}{C(2):X2}{C(4):X2}";
    }
}
