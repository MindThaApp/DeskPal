namespace DeskPal.Core;

public readonly record struct SettingsCardLayoutResult(bool Stack, double ControlColumnWidth);

// Chooses whether a settings card places its control column beside the label or stacks full-width below it,
// letting the control column grow for longer locales (such as Russian or German) while keeping the label readable.
public static class SettingsCardLayout
{
    public const double BaseControlWidth = 340;
    public const double MinLabelWidth = 200;
    public const double ColumnSpacing = 16;

    public static SettingsCardLayoutResult Evaluate(double cardContentWidth, double desiredControlWidth, int textStep, bool forceNarrow)
    {
        var scaledBase = BaseControlWidth + 36 * Math.Max(0, textStep);
        var wanted = Math.Max(scaledBase, Math.Ceiling(desiredControlWidth));
        if (forceNarrow || cardContentWidth <= 0)
            return new(true, 0);

        var maxSideBySide = cardContentWidth - MinLabelWidth - ColumnSpacing;
        if (maxSideBySide < scaledBase - 0.5 || wanted > maxSideBySide + 0.5)
            return new(true, 0);

        return new(false, wanted);
    }
}
