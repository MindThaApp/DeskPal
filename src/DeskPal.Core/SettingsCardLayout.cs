namespace DeskPal.Core;

public readonly record struct SettingsCardLayoutResult(bool Stack, double ControlColumnWidth);

// Chooses whether a settings card places its control column beside the label or stacks full-width below it,
// letting the control column grow for longer locales (such as Russian or German) while keeping the label readable.
public static class SettingsCardLayout
{
    public const double BaseControlWidth = 340;
    public const double MinLabelWidth = 200;
    public const double ColumnSpacing = 16;
    public const double BaseSidePaneWidth = 210;
    public const double SidePaneMaxFraction = 0.38;
    public const double MinTimePickerWidth = 242;
    public const double WorkingHoursSpacing = 12;
    public const double MinDayChipWidth = 44;
    public const double DayChipSpacing = 4;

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

    public static double EvaluateSidePaneWidth(double pageWidth, double desiredItemWidth, int textStep)
    {
        var scaledBase = BaseSidePaneWidth + 18 * Math.Max(0, textStep);
        var wanted = Math.Max(scaledBase, Math.Ceiling(desiredItemWidth));
        if (pageWidth <= 0)
            return wanted;

        var maxAllowed = Math.Max(BaseSidePaneWidth, pageWidth * SidePaneMaxFraction);
        return Math.Min(wanted, maxAllowed);
    }

    public static int EvaluateChoiceColumns(double cardContentWidth, double maxOptionWidth, int optionCount, bool forceNarrow)
    {
        if (forceNarrow || cardContentWidth <= 0 || optionCount <= 1)
            return 1;

        const double radioChromeWidth = 36;
        const double minRadioWidth = 120;
        var cellWidth = Math.Max(minRadioWidth, Math.Ceiling(maxOptionWidth) + radioChromeWidth);
        for (var cols = Math.Min(optionCount, 3); cols >= 2; cols--)
        {
            if (cols * cellWidth + (cols - 1) * ColumnSpacing <= cardContentWidth + 0.5)
                return cols;
        }
        return 1;
    }

    public static bool ShouldStackWorkingHours(double cardContentWidth, double desiredPickerWidth, int textStep)
    {
        if (cardContentWidth <= 0)
            return true;

        var scaledMin = MinTimePickerWidth + 12 * Math.Max(0, textStep);
        var pickerWidth = Math.Max(scaledMin, Math.Ceiling(desiredPickerWidth));
        return cardContentWidth < 2 * pickerWidth + WorkingHoursSpacing - 0.5;
    }

    public static bool ShouldWrapDayChips(double pageWidth, double cardContentWidth, double maxChipWidth, int textStep)
    {
        if (pageWidth > 0 && pageWidth < 560)
            return true;
        if (cardContentWidth <= 0)
            return true;

        var scaledMin = MinDayChipWidth + 6 * Math.Max(0, textStep);
        var cellWidth = Math.Max(scaledMin, Math.Ceiling(maxChipWidth));
        return 7 * cellWidth + 6 * DayChipSpacing > cardContentWidth + 0.5;
    }
}
