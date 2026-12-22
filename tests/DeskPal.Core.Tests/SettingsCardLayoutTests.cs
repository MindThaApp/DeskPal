using DeskPal.Core;

namespace DeskPal.Core.Tests;

public class SettingsCardLayoutTests
{
    [Fact]
    public void EnglishShortOptions_KeepBase340SideBySideColumn()
    {
        var r = SettingsCardLayout.Evaluate(cardContentWidth: 632, desiredControlWidth: 310, textStep: 0, forceNarrow: false);
        Assert.False(r.Stack);
        Assert.Equal(340, r.ControlColumnWidth);
    }

    [Fact]
    public void GermanOrRussianLongOptions_GrowSideBySideColumnWhenLabelRoomRemains()
    {
        var de = SettingsCardLayout.Evaluate(cardContentWidth: 632, desiredControlWidth: 356, textStep: 0, forceNarrow: false);
        Assert.False(de.Stack);
        Assert.Equal(356, de.ControlColumnWidth);

        var ru = SettingsCardLayout.Evaluate(cardContentWidth: 632, desiredControlWidth: 410, textStep: 0, forceNarrow: false);
        Assert.False(ru.Stack);
        Assert.Equal(410, ru.ControlColumnWidth);
    }

    [Fact]
    public void FinnishLengthOptionsOrLargeTextStep_StackFullWidthInsteadOfClipping()
    {
        var fi = SettingsCardLayout.Evaluate(cardContentWidth: 632, desiredControlWidth: 520, textStep: 0, forceNarrow: false);
        Assert.True(fi.Stack);

        var largeText = SettingsCardLayout.Evaluate(cardContentWidth: 632, desiredControlWidth: 440, textStep: 2, forceNarrow: false);
        Assert.True(largeText.Stack);
    }

    [Fact]
    public void NarrowViewport_AlwaysStacks()
    {
        var r = SettingsCardLayout.Evaluate(cardContentWidth: 500, desiredControlWidth: 300, textStep: 0, forceNarrow: true);
        Assert.True(r.Stack);
    }

    [Fact]
    public void SidePane_GrowsWithTextStepAndLongLocaleItems_UpToCap()
    {
        Assert.Equal(210, SettingsCardLayout.EvaluateSidePaneWidth(pageWidth: 1280, desiredItemWidth: 160, textStep: 0));
        // Russian "Конфиденциальность" at largest text size needs ~228 px; at 680 px it stays under 38% (258.4 px) and fits cleanly.
        var at680 = SettingsCardLayout.EvaluateSidePaneWidth(pageWidth: 680, desiredItemWidth: 228, textStep: 3);
        Assert.InRange(at680, 228, 259);
        var at1280 = SettingsCardLayout.EvaluateSidePaneWidth(pageWidth: 1280, desiredItemWidth: 280, textStep: 3);
        Assert.Equal(280, at1280);
    }

    [Fact]
    public void ChoiceColumns_DropBeforeOptionsClipOrWrapTightly()
    {
        Assert.Equal(3, SettingsCardLayout.EvaluateChoiceColumns(cardContentWidth: 632, maxOptionWidth: 80, optionCount: 5, forceNarrow: false));
        Assert.Equal(2, SettingsCardLayout.EvaluateChoiceColumns(cardContentWidth: 632, maxOptionWidth: 190, optionCount: 5, forceNarrow: false));
        Assert.Equal(1, SettingsCardLayout.EvaluateChoiceColumns(cardContentWidth: 340, maxOptionWidth: 190, optionCount: 5, forceNarrow: false));
        Assert.Equal(1, SettingsCardLayout.EvaluateChoiceColumns(cardContentWidth: 632, maxOptionWidth: 80, optionCount: 5, forceNarrow: true));
    }

    [Fact]
    public void WorkingHours_StackWhenTwoPickersDoNotFitAtTextStep()
    {
        Assert.False(SettingsCardLayout.ShouldStackWorkingHours(cardContentWidth: 632, desiredPickerWidth: 242, textStep: 0));
        Assert.True(SettingsCardLayout.ShouldStackWorkingHours(cardContentWidth: 500, desiredPickerWidth: 278, textStep: 3));
        Assert.True(SettingsCardLayout.ShouldStackWorkingHours(cardContentWidth: 340, desiredPickerWidth: 242, textStep: 0));
    }

    [Fact]
    public void DayChips_WrapToTwoRowsWhenCrampedOrScaled()
    {
        Assert.False(SettingsCardLayout.ShouldWrapDayChips(pageWidth: 1280, cardContentWidth: 632, maxChipWidth: 44, textStep: 0));
        Assert.True(SettingsCardLayout.ShouldWrapDayChips(pageWidth: 520, cardContentWidth: 450, maxChipWidth: 44, textStep: 0));
        // Just above the side-pane breakpoint (680 px) with largest text, 7 chips in 340 px must wrap to 2 rows.
        Assert.True(SettingsCardLayout.ShouldWrapDayChips(pageWidth: 680, cardContentWidth: 340, maxChipWidth: 62, textStep: 3));
    }
}
