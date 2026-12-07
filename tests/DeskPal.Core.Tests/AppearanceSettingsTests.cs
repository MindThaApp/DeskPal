using DeskPal.Core;
using Xunit;

namespace DeskPal.Core.Tests;

public class AppearanceSettingsTests
{
    [Fact]
    public void FileWithoutAppearanceLoadsWithDefaultsAndKeepsEverythingElse()
    {
        var path = Path.Combine(Path.GetTempPath(), "deskpal-appearance-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllText(path, """
                { "SettingsVersion": 2, "StretchMinutes": 45, "EyesMinutes": 30, "Water": "Hourly",
                  "AvatarStyle": "3d", "Language": "de-DE", "AnimateTray": false, "HideNudgeSeconds": 60 }
                """);
            var s = JsonFileStore.Load<DeskPalSettings>(path, TimeProvider.System);
            s.Migrate();
            Assert.True(s.Appearance.IsDefault);
            Assert.Equal(ThemeChoice.System, s.Appearance.Theme);
            Assert.Equal(AccentChoice.Windows, s.Appearance.Accent);
            Assert.Equal(MaterialChoice.Mica, s.Appearance.Material);
            Assert.Equal(45, s.StretchMinutes);
            Assert.Equal(30, s.EyesMinutes);
            Assert.Equal(WaterMode.Hourly, s.Water);
            Assert.Equal("3d", s.AvatarStyle);
            Assert.Equal("de-DE", s.Language);
            Assert.False(s.AnimateTray);
            Assert.Equal(60, s.HideNudgeSeconds);
        }
        finally { try { File.Delete(path); } catch { } }
    }

    [Fact]
    public void ResetTouchesOnlyAppearance()
    {
        var s = new DeskPalSettings { StretchMinutes = 45, AvatarStyle = "3d" };
        s.Appearance.Theme = ThemeChoice.Dark;
        s.Appearance.TextStep = 2;
        s.Appearance.Reset();
        Assert.True(s.Appearance.IsDefault);
        Assert.Equal(45, s.StretchMinutes);
        Assert.Equal("3d", s.AvatarStyle);
    }

    [Fact]
    public void OutOfRangeValuesAreRepaired()
    {
        var a = new AppearanceSettings { TextStep = 99, Theme = (ThemeChoice)42 };
        Assert.True(a.Clamp());
        Assert.Equal(AppearanceSettings.TextStepMax, a.TextStep);
        Assert.Equal(ThemeChoice.System, a.Theme);
    }

    [Fact]
    public void DensityDefaultIsCompactAndSmallerThanLegacyDefaults()
    {
        var a = new AppearanceSettings();
        Assert.Equal(DensityChoice.Compact, a.Density);
        Assert.True(a.IsDefault);

        var compact = DensityTokens.For(DensityChoice.Compact);
        Assert.True(compact.ButtonMinHeight < DensityTokens.LegacyButtonMinHeight);
        Assert.True(compact.IconButtonSize < DensityTokens.LegacyIconButtonSize);
        Assert.True(compact.TileHeight < DensityTokens.LegacyTileHeight);
        Assert.True(compact.TileMinWidth < DensityTokens.LegacyTileMinWidth);
        Assert.True(compact.CardPaddingH < DensityTokens.LegacyCardPaddingH);
        Assert.True(compact.CardPaddingV < DensityTokens.LegacyCardPaddingV);
        Assert.True(compact.RowSpacing < DensityTokens.LegacyRowSpacing);
    }

    [Fact]
    public void DensityTokensIncreaseMonotonicallyAcrossFourLevels()
    {
        var d = DensityTokens.For(DensityChoice.Dense);
        var c = DensityTokens.For(DensityChoice.Compact);
        var m = DensityTokens.For(DensityChoice.Comfortable);
        var s = DensityTokens.For(DensityChoice.Spacious);

        static void AssertStrictlyIncreasing(double v1, double v2, double v3, double v4)
        {
            Assert.True(v1 < v2, $"Expected {v1} < {v2}");
            Assert.True(v2 < v3, $"Expected {v2} < {v3}");
            Assert.True(v3 < v4, $"Expected {v3} < {v4}");
        }

        AssertStrictlyIncreasing(d.ButtonMinHeight, c.ButtonMinHeight, m.ButtonMinHeight, s.ButtonMinHeight);
        AssertStrictlyIncreasing(d.ButtonPaddingH, c.ButtonPaddingH, m.ButtonPaddingH, s.ButtonPaddingH);
        AssertStrictlyIncreasing(d.ButtonPaddingV, c.ButtonPaddingV, m.ButtonPaddingV, s.ButtonPaddingV);
        AssertStrictlyIncreasing(d.ButtonFontSize, c.ButtonFontSize, m.ButtonFontSize, s.ButtonFontSize);
        AssertStrictlyIncreasing(d.ButtonIconSize, c.ButtonIconSize, m.ButtonIconSize, s.ButtonIconSize);
        AssertStrictlyIncreasing(d.ButtonContentSpacing, c.ButtonContentSpacing, m.ButtonContentSpacing, s.ButtonContentSpacing);
        AssertStrictlyIncreasing(d.IconButtonSize, c.IconButtonSize, m.IconButtonSize, s.IconButtonSize);
        AssertStrictlyIncreasing(d.TileHeight, c.TileHeight, m.TileHeight, s.TileHeight);
        AssertStrictlyIncreasing(d.TileMinWidth, c.TileMinWidth, m.TileMinWidth, s.TileMinWidth);
        AssertStrictlyIncreasing(d.TileGap, c.TileGap, m.TileGap, s.TileGap);
        AssertStrictlyIncreasing(d.TilePaddingH, c.TilePaddingH, m.TilePaddingH, s.TilePaddingH);
        AssertStrictlyIncreasing(d.TilePaddingV, c.TilePaddingV, m.TilePaddingV, s.TilePaddingV);
        AssertStrictlyIncreasing(d.TileIconSize, c.TileIconSize, m.TileIconSize, s.TileIconSize);
        AssertStrictlyIncreasing(d.TileLabelFontSize, c.TileLabelFontSize, m.TileLabelFontSize, s.TileLabelFontSize);
        AssertStrictlyIncreasing(d.TileContentSpacing, c.TileContentSpacing, m.TileContentSpacing, s.TileContentSpacing);
        AssertStrictlyIncreasing(d.TileCornerRadius, c.TileCornerRadius, m.TileCornerRadius, s.TileCornerRadius);
        AssertStrictlyIncreasing(d.CardPaddingH, c.CardPaddingH, m.CardPaddingH, s.CardPaddingH);
        AssertStrictlyIncreasing(d.CardPaddingV, c.CardPaddingV, m.CardPaddingV, s.CardPaddingV);
        AssertStrictlyIncreasing(d.RowSpacing, c.RowSpacing, m.RowSpacing, s.RowSpacing);
        AssertStrictlyIncreasing(d.ActionGap, c.ActionGap, m.ActionGap, s.ActionGap);
        AssertStrictlyIncreasing(d.PanelPadding, c.PanelPadding, m.PanelPadding, s.PanelPadding);
    }

    [Theory]
    [InlineData(DensityChoice.Dense)]
    [InlineData(DensityChoice.Compact)]
    [InlineData(DensityChoice.Comfortable)]
    [InlineData(DensityChoice.Spacious)]
    public void DensityRoundTripsThroughJsonFileStore(DensityChoice choice)
    {
        var path = Path.Combine(Path.GetTempPath(), "deskpal-density-rt-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var s = new DeskPalSettings { SettingsVersion = DeskPalSettings.CurrentVersion };
            s.Appearance.Density = choice;
            JsonFileStore.Save(path, s);
            var json = File.ReadAllText(path);
            Assert.Contains($"\"Density\": \"{choice}\"", json);
            var loaded = JsonFileStore.Load<DeskPalSettings>(path, TimeProvider.System);
            Assert.Equal(choice, loaded.Appearance.Density);
        }
        finally { try { File.Delete(path); } catch { } }
    }

    [Fact]
    public void LegacyStandardDensityMigratesToCompactWhileExplicitChoicesStay()
    {
        var p1 = Path.Combine(Path.GetTempPath(), "deskpal-density-std-" + Guid.NewGuid().ToString("N") + ".json");
        var p2 = Path.Combine(Path.GetTempPath(), "deskpal-density-comf-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllText(p1, """
                { "SettingsVersion": 3, "StretchMinutes": 45, "Appearance": { "Density": "Standard" } }
                """);
            var legacyDefault = JsonFileStore.Load<DeskPalSettings>(p1, TimeProvider.System);
            Assert.Equal(45, legacyDefault.StretchMinutes);
            Assert.True(legacyDefault.Migrate());
            Assert.Equal(DeskPalSettings.CurrentVersion, legacyDefault.SettingsVersion);
            Assert.Equal(DensityChoice.Compact, legacyDefault.Appearance.Density);

            File.WriteAllText(p2, """
                { "SettingsVersion": 3, "StretchMinutes": 50, "Appearance": { "Density": "Comfortable" } }
                """);
            var custom = JsonFileStore.Load<DeskPalSettings>(p2, TimeProvider.System);
            Assert.Equal(50, custom.StretchMinutes);
            Assert.True(custom.Migrate());
            Assert.Equal(DeskPalSettings.CurrentVersion, custom.SettingsVersion);
            Assert.Equal(DensityChoice.Comfortable, custom.Appearance.Density);
        }
        finally
        {
            try { File.Delete(p1); } catch { }
            try { File.Delete(p2); } catch { }
        }
    }

    [Fact]
    public void OutOfRangeDensityRepairsToCompactAndInvalidTransferRejected()
    {
        var a = new AppearanceSettings { Density = (DensityChoice)99 };
        Assert.True(a.Clamp());
        Assert.Equal(DensityChoice.Compact, a.Density);

        var live = new DeskPalSettings();
        var badNum = """{"Format":"deskpal-settings","Version":1,"Settings":{"Appearance":{"Density":2}}}""";
        var badStr = """{"Format":"deskpal-settings","Version":1,"Settings":{"Appearance":{"Density":"Jumbo"}}}""";
        var legacyStd = """{"Format":"deskpal-settings","Version":1,"Settings":{"Appearance":{"Density":"Standard"}}}""";
        Assert.False(SettingsTransfer.TryImport(badNum, live, out _));
        Assert.False(SettingsTransfer.TryImport(badStr, live, out _));
        Assert.True(SettingsTransfer.TryImport(legacyStd, live, out var imported));
        Assert.Equal(DensityChoice.Compact, imported.Appearance.Density);
    }
}
