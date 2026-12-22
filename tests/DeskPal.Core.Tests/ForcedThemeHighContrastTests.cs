using DeskPal.Core;

namespace DeskPal.Core.Tests;

public class ForcedThemeHighContrastTests
{
    [Theory]
    [InlineData(ThemeChoice.Light, RequestedThemeKind.Light)]
    [InlineData(ThemeChoice.Dark, RequestedThemeKind.Dark)]
    [InlineData(ThemeChoice.System, RequestedThemeKind.Default)]
    public void Without_high_contrast_the_chosen_theme_is_requested(ThemeChoice choice, RequestedThemeKind expected) =>
        Assert.Equal(expected, DpPalette.RequestedTheme(choice, highContrast: false));

    [Theory]
    [InlineData(ThemeChoice.Light)]
    [InlineData(ThemeChoice.Dark)]
    [InlineData(ThemeChoice.System)]
    public void High_contrast_always_uses_the_system_colours(ThemeChoice choice) =>
        Assert.Equal(RequestedThemeKind.Default, DpPalette.RequestedTheme(choice, highContrast: true));

    [Fact]
    public void Switching_high_contrast_on_and_off_changes_the_request_and_returns_to_the_forced_theme()
    {
        var off = DpPalette.RequestedTheme(ThemeChoice.Dark, false);
        var on = DpPalette.RequestedTheme(ThemeChoice.Dark, true);
        Assert.NotEqual(off, on);
        Assert.Equal(off, DpPalette.RequestedTheme(ThemeChoice.Dark, false));
    }
}
