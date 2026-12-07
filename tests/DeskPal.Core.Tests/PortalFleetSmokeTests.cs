using DeskPal.Services;
using Xunit;

namespace DeskPal.Core.Tests;

public class PortalFleetSmokeTests
{
    [Fact]
    public void SettingsDefaultsAreValid()
    {
        var s = new PortalAppSettings();
        Assert.Equal(25, s.BreakIntervalMin);
        Assert.Equal(25, s.FocusDurationMin);
        Assert.True(s.AlwaysOnTop);
    }

    [Fact]
    public void SettingsValuesAreClamped()
    {
        var s = new PortalAppSettings { BreakIntervalMin = 1, FocusDurationMin = 999 };
        Assert.Equal(5, s.BreakIntervalMin);
        Assert.Equal(120, s.FocusDurationMin);
    }
}
