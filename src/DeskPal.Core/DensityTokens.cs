namespace DeskPal.Core;

// Shared sizing and spacing tokens for the 4 UI density presets.
// Monotonic from Dense < Compact (default) < Comfortable < Spacious, with Compact smaller than the legacy Standard defaults.
public sealed record DensityTokens(
    double ButtonMinHeight,
    double ButtonPaddingH,
    double ButtonPaddingV,
    double ButtonFontSize,
    double ButtonIconSize,
    double ButtonContentSpacing,
    double IconButtonSize,
    double TileHeight,
    double TileMinWidth,
    double TileGap,
    double TilePaddingH,
    double TilePaddingV,
    double TileIconSize,
    double TileLabelFontSize,
    double TileContentSpacing,
    double TileCornerRadius,
    double CardPaddingH,
    double CardPaddingV,
    double RowSpacing,
    double ActionGap,
    double PanelPadding)
{
    // Legacy Standard defaults before the 4-tier density scale was introduced.
    public const double LegacyButtonMinHeight = 32;
    public const double LegacyIconButtonSize = 32;
    public const double LegacyTileHeight = 96;
    public const double LegacyTileMinWidth = 96;
    public const double LegacyCardPaddingH = 16;
    public const double LegacyCardPaddingV = 12;
    public const double LegacyRowSpacing = 8;

    public static readonly DensityTokens Dense = new(
        ButtonMinHeight: 24,
        ButtonPaddingH: 7,
        ButtonPaddingV: 2,
        ButtonFontSize: 12,
        ButtonIconSize: 12,
        ButtonContentSpacing: 4,
        IconButtonSize: 24,
        TileHeight: 64,
        TileMinWidth: 72,
        TileGap: 6,
        TilePaddingH: 8,
        TilePaddingV: 6,
        TileIconSize: 16,
        TileLabelFontSize: 11,
        TileContentSpacing: 4,
        TileCornerRadius: 12,
        CardPaddingH: 10,
        CardPaddingV: 6,
        RowSpacing: 4,
        ActionGap: 4,
        PanelPadding: 10);

    public static readonly DensityTokens Compact = new(
        ButtonMinHeight: 28,
        ButtonPaddingH: 9,
        ButtonPaddingV: 3,
        ButtonFontSize: 13,
        ButtonIconSize: 13,
        ButtonContentSpacing: 5,
        IconButtonSize: 28,
        TileHeight: 76,
        TileMinWidth: 82,
        TileGap: 8,
        TilePaddingH: 12,
        TilePaddingV: 10,
        TileIconSize: 18,
        TileLabelFontSize: 12,
        TileContentSpacing: 6,
        TileCornerRadius: 16,
        CardPaddingH: 12,
        CardPaddingV: 8,
        RowSpacing: 6,
        ActionGap: 6,
        PanelPadding: 12);

    public static readonly DensityTokens Comfortable = new(
        ButtonMinHeight: 34,
        ButtonPaddingH: 12,
        ButtonPaddingV: 5,
        ButtonFontSize: 14,
        ButtonIconSize: 14,
        ButtonContentSpacing: 6,
        IconButtonSize: 34,
        TileHeight: 96,
        TileMinWidth: 96,
        TileGap: 10,
        TilePaddingH: 16,
        TilePaddingV: 14,
        TileIconSize: 22,
        TileLabelFontSize: 13,
        TileContentSpacing: 8,
        TileCornerRadius: 20,
        CardPaddingH: 16,
        CardPaddingV: 12,
        RowSpacing: 10,
        ActionGap: 8,
        PanelPadding: 16);

    public static readonly DensityTokens Spacious = new(
        ButtonMinHeight: 40,
        ButtonPaddingH: 16,
        ButtonPaddingV: 8,
        ButtonFontSize: 15,
        ButtonIconSize: 16,
        ButtonContentSpacing: 8,
        IconButtonSize: 40,
        TileHeight: 112,
        TileMinWidth: 112,
        TileGap: 12,
        TilePaddingH: 20,
        TilePaddingV: 18,
        TileIconSize: 26,
        TileLabelFontSize: 14,
        TileContentSpacing: 10,
        TileCornerRadius: 24,
        CardPaddingH: 20,
        CardPaddingV: 16,
        RowSpacing: 14,
        ActionGap: 12,
        PanelPadding: 20);

    public static DensityTokens For(DensityChoice density) => density switch
    {
        DensityChoice.Dense => Dense,
        DensityChoice.Comfortable => Comfortable,
        DensityChoice.Spacious => Spacious,
        _ => Compact,
    };
}
