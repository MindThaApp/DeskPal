using DeskPal.Core;

namespace DeskPal.Core.Tests;

public class SettingsTransferTests
{
    [Fact]
    public void RoundTrip_CarriesPortableValues()
    {
        var a = new DeskPalSettings { StretchMinutes = 45, EyesMinutes = 30, Water = WaterMode.Hourly, UseNudgeCard = false, AvatarStyle = "3d" };
        var json = SettingsTransfer.Export(a);
        var live = new DeskPalSettings();
        Assert.True(SettingsTransfer.TryImport(json, live, out var cand));
        Assert.Equal(45, cand.StretchMinutes);
        Assert.Equal(30, cand.EyesMinutes);
        Assert.Equal(WaterMode.Hourly, cand.Water);
        Assert.False(cand.UseNudgeCard);
        Assert.Equal("3d", cand.AvatarStyle);
    }

    [Fact]
    public void Import_KeepsMachineLocalFields()
    {
        var live = new DeskPalSettings { Language = "de-DE", AllowExternalControl = true, ApprovedControlApps = ["pkg:x"] };
        var json = SettingsTransfer.Export(new DeskPalSettings { StretchMinutes = 60 });
        Assert.True(SettingsTransfer.TryImport(json, live, out var cand));
        SettingsTransfer.CopyPortable(cand, live);
        cand = live;
        Assert.Equal("de-DE", cand.Language);
        Assert.True(cand.AllowExternalControl);
        Assert.Equal(["pkg:x"], cand.ApprovedControlApps);
        Assert.Equal(60, cand.StretchMinutes);
    }

    [Fact]
    public void Export_OmitsMachineLocalFields()
    {
        var json = SettingsTransfer.Export(new DeskPalSettings { Language = "de-DE", AllowExternalControl = true });
        Assert.DoesNotContain("de-DE", json);
        Assert.DoesNotContain("AllowExternalControl", json);
        Assert.DoesNotContain("\"Pro\"", json);
    }

    [Fact]
    public void OutOfRangeValues_AreRepaired()
    {
        var json = SettingsTransfer.Export(new DeskPalSettings()).Replace("\"StretchMinutes\": 30", "\"StretchMinutes\": 9999");
        Assert.True(SettingsTransfer.TryImport(json, new DeskPalSettings(), out var cand));
        Assert.Equal(DeskPalSettings.MovementMax, cand.StretchMinutes);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("[1,2]")]
    [InlineData("{\"Format\":\"other\",\"Version\":1,\"Settings\":{}}")]
    [InlineData("{\"Format\":\"deskpal-settings\",\"Version\":99,\"Settings\":{}}")]
    [InlineData("{\"Format\":\"deskpal-settings\",\"Version\":1,\"Settings\":{\"Water\":\"Bogus\"}}")]
    [InlineData("{\"Format\":\"deskpal-settings\",\"Version\":1,\"Settings\":{\"StretchMinutes\":\"abc\"}}")]
    public void BadFiles_AreRejected_AndLiveUntouched(string json)
    {
        var live = new DeskPalSettings { StretchMinutes = 45 };
        Assert.False(SettingsTransfer.TryImport(json, live, out _));
        Assert.Equal(45, live.StretchMinutes);
    }

    [Fact]
    public void OversizedFile_IsRejected() =>
        Assert.False(SettingsTransfer.TryImport(new string(' ', SettingsTransfer.MaxFileBytes + 1), new DeskPalSettings(), out _));
}
