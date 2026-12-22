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
}
