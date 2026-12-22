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
    public const string RingTrack = "DpRingTrackBrush";
    // The room switcher: its track, the selected room's card with its identity underline, and the labels.
    public const string SwitcherTrack = "DpSwitcherTrackBrush";
    public const string SwitcherTrackBorder = "DpSwitcherTrackBorderBrush";
    public const string SwitcherText = "DpSwitcherTextBrush";
    public const string SwitcherIndicator = "DpSwitcherIndicatorBrush";
    public const string SwitcherIndicatorBorder = "DpSwitcherIndicatorBorderBrush";
    public const string SwitcherIndicatorText = "DpSwitcherIndicatorTextBrush";
    public const string SwitcherUnderline = "DpSwitcherUnderlineBrush";

    // The Today stage: the wall, the Midnight Ink desk with its edge, and the label on the desk. The scene art itself
    // (window, shelf, clock, mug, lamp) is drawn in the mascot's art colours and is switched off in high contrast.
    public const string Wall = "DpWallBrush";
    public const string Desk = "DpDeskBrush";
    public const string DeskEdge = "DpDeskEdgeBrush";
    public const string DeskText = "DpDeskTextBrush";
    // The day ribbon: the track line (and the dashed outline of a skipped break) and the hatching of a hold.
    public const string RibbonTrack = "DpRibbonTrackBrush";
    public const string RibbonHold = "DpRibbonHoldBrush";
    // The Garden shelf: the sky behind the pots, the soil band they stand on, the sill line between them and the text on both.
    public const string ShelfSky = "DpShelfSkyBrush";
    public const string ShelfSoil = "DpShelfSoilBrush";
    public const string ShelfSill = "DpShelfSillBrush";
    public const string ShelfText = "DpShelfTextBrush";
    // The Undo toast: its fill, the text on it and its Undo action (the identity link colour is for the page, not for this fill).
    public const string Toast = "DpToastBrush";
    public const string ToastText = "DpToastTextBrush";
    public const string ToastAction = "DpToastActionBrush";

    public const string SysPrefix = "sys:";
    public const string Highlight = "sys:SystemColorHighlightColor";
    public const string HighlightText = "sys:SystemColorHighlightTextColor";
    public const string Hotlight = "sys:SystemColorHotlightColor";
    public const string WindowText = "sys:SystemColorWindowTextColor";
    public const string ButtonText = "sys:SystemColorButtonTextColor";
    public const string Window = "sys:SystemColorWindowColor";
    public const string ButtonFace = "sys:SystemColorButtonFaceColor";
    public const string GrayText = "sys:SystemColorGrayTextColor";

    public static readonly IReadOnlyList<string> Keys =
    [
        Identity, IdentityOn, IdentityHover, IdentityPressed, IdentityBorder, IdentityLink, IdentityLinkHover,
        FamilyMove, FamilyEyes, FamilyWater, RingTrack,
        SwitcherTrack, SwitcherTrackBorder, SwitcherText, SwitcherIndicator, SwitcherIndicatorBorder, SwitcherIndicatorText, SwitcherUnderline,
        Wall, Desk, DeskEdge, DeskText, RibbonTrack, RibbonHold,
        ShelfSky, ShelfSoil, ShelfSill, ShelfText, Toast, ToastText, ToastAction,
    ];

    public static IReadOnlyDictionary<string, string> For(DpTheme theme) => theme switch
    {
        DpTheme.Light => new Dictionary<string, string>
        {
            [Identity] = "#012837", [IdentityOn] = "#FFFFFF",
            [IdentityHover] = "#0E3A4C", [IdentityPressed] = "#1B4A5E",
            [IdentityBorder] = "#00000000",
            [IdentityLink] = "#012837", [IdentityLinkHover] = "#0E3A4C",
            [FamilyMove] = "#B34A0A", [FamilyEyes] = "#4F52D9", [FamilyWater] = "#0A6E69", [RingTrack] = "#DCDCDC",
            [SwitcherTrack] = "#EAEAEA", [SwitcherTrackBorder] = "#D4D4D4", [SwitcherText] = "#3B3B3B",
            [SwitcherIndicator] = "#FFFFFF", [SwitcherIndicatorBorder] = "#D4D4D4", [SwitcherIndicatorText] = "#1A1A1A",
            [SwitcherUnderline] = "#012837",
            [Wall] = "#F4EBE3", [Desk] = "#012837", [DeskEdge] = "#001B26", [DeskText] = "#FFFFFF",
            [RibbonTrack] = "#767676", [RibbonHold] = "#6B6B6B",
            [ShelfSky] = "#E7F2E8", [ShelfSoil] = "#E6D5BF", [ShelfSill] = "#8A6A47", [ShelfText] = "#3A2A18",
            [Toast] = "#1F2A30", [ToastText] = "#FFFFFF", [ToastAction] = "#A3EAF5",
        },
        DpTheme.Dark => new Dictionary<string, string>
        {
            [Identity] = "#A3EAF5", [IdentityOn] = "#04222C",
            [IdentityHover] = "#8FDCE9", [IdentityPressed] = "#7ACBD9",
            [IdentityBorder] = "#00000000",
            [IdentityLink] = "#A3EAF5", [IdentityLinkHover] = "#8FDCE9",
            [FamilyMove] = "#FF9F5A", [FamilyEyes] = "#9496FF", [FamilyWater] = "#45C9C0", [RingTrack] = "#3E3E3E",
            [SwitcherTrack] = "#2A2A2A", [SwitcherTrackBorder] = "#3A3A3A", [SwitcherText] = "#D6D6D6",
            [SwitcherIndicator] = "#3D3D3D", [SwitcherIndicatorBorder] = "#4A4A4A", [SwitcherIndicatorText] = "#FFFFFF",
            [SwitcherUnderline] = "#A3EAF5",
            [Wall] = "#222B31", [Desk] = "#12303C", [DeskEdge] = "#A3EAF5", [DeskText] = "#E8F6F8",
            [RibbonTrack] = "#8C8C8C", [RibbonHold] = "#9A9A9A",
            [ShelfSky] = "#1C2A2B", [ShelfSoil] = "#3B3026", [ShelfSill] = "#A88B67", [ShelfText] = "#F2E8DA",
            [Toast] = "#E9F6F8", [ToastText] = "#10242B", [ToastAction] = "#012837",
        },
        _ => new Dictionary<string, string>
        {
            [Identity] = Highlight, [IdentityOn] = HighlightText,
            [IdentityHover] = Highlight, [IdentityPressed] = Highlight,
            [IdentityBorder] = ButtonText,
            [IdentityLink] = Hotlight, [IdentityLinkHover] = Hotlight,
            [FamilyMove] = WindowText, [FamilyEyes] = WindowText, [FamilyWater] = WindowText, [RingTrack] = GrayText,
            // High contrast: the track is the window with a ButtonText edge, the selected room is Highlight / HighlightText.
            [SwitcherTrack] = Window, [SwitcherTrackBorder] = ButtonText, [SwitcherText] = WindowText,
            [SwitcherIndicator] = Highlight, [SwitcherIndicatorBorder] = ButtonText, [SwitcherIndicatorText] = HighlightText,
            [SwitcherUnderline] = HighlightText,
            // High contrast: no scene art; the desk is the window with a WindowText rule.
            [Wall] = Window, [Desk] = Window, [DeskEdge] = WindowText, [DeskText] = WindowText,
            [RibbonTrack] = WindowText, [RibbonHold] = WindowText,
            // High contrast: the shelf and the toast are the window, edged and written in the system colours.
            [ShelfSky] = Window, [ShelfSoil] = Window, [ShelfSill] = WindowText, [ShelfText] = WindowText,
            [Toast] = Window, [ToastText] = WindowText, [ToastAction] = Hotlight,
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
        // The selected room's underline is the accent too (one accent per surface).
        map[SwitcherUnderline] = fill;
        map[IdentityOn] = theme == DpTheme.Dark ? "#101010" : "#FFFFFF";
        var rgb = fill.TrimStart('#');
        map[IdentityHover] = "#E6" + rgb;
        map[IdentityPressed] = "#CC" + rgb;
        // On the light page a link needs 4.5:1, so the light shade is darkened a little for text.
        var link = theme == DpTheme.Dark ? fill : Darken(fill, 0.8);
        map[IdentityLink] = link;
        map[IdentityLinkHover] = theme == DpTheme.Dark ? "#E6" + rgb : Darken(fill, 0.7);
        // The desk follows the chosen colour: its fill in light, its edge in dark.
        if (theme == DpTheme.Dark) map[DeskEdge] = fill;
        else { map[Desk] = fill; map[DeskEdge] = Darken(fill, 0.7); map[DeskText] = map[IdentityOn]; }
        return map;
    }

    private static string Darken(string hex, double factor)
    {
        var h = hex.TrimStart('#');
        int C(int i) => (int)Math.Round(Convert.ToInt32(h.Substring(i, 2), 16) * factor);
        return $"#{C(0):X2}{C(2):X2}{C(4):X2}";
    }

    // Resolves the WinUI ThemeDictionaries key for an element's requested and actual theme, giving High Contrast precedence.
    public static string ThemeDictionaryKey(bool highContrast, bool? requestedDark, bool actualDark)
    {
        if (highContrast) return "HighContrast";
        if (requestedDark.HasValue) return requestedDark.Value ? "Dark" : "Light";
        return actualDark ? "Dark" : "Light";
    }

    // The theme a window root may request. A forced Light or Dark must never override the High Contrast palette, so while
    // High Contrast is on the root follows the system (Default); it goes back to the forced theme when High Contrast ends.
    public static RequestedThemeKind RequestedTheme(ThemeChoice choice, bool highContrast)
    {
        if (highContrast) return RequestedThemeKind.Default;
        return choice switch
        {
            ThemeChoice.Light => RequestedThemeKind.Light,
            ThemeChoice.Dark => RequestedThemeKind.Dark,
            _ => RequestedThemeKind.Default,
        };
    }
}

public enum RequestedThemeKind { Default, Light, Dark }
