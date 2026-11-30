using DeskPal.Core;
using Xunit;

namespace DeskPal.Core.Tests;

public class TrayTileSettingsTests
{
    [Fact]
    public void DefaultsShowEveryTileInOrder()
    {
        var t = new TrayTileSettings();
        Assert.True(t.IsDefault);
        Assert.Equal(TrayTileSettings.All, t.Visible());
    }

    [Fact]
    public void ClampDropsUnknownAndRepeatedAndAppendsMissing()
    {
        var t = new TrayTileSettings { Order = ["pause", "bogus", "pause", "eye"], Hidden = ["nope", "eye", "eye"], Columns = 9, Rows = 0 };
        Assert.True(t.Clamp());
        Assert.Equal(["pause", "eye", "stretch", "water"], t.Order);
        Assert.Equal(["eye"], t.Hidden);
        Assert.Equal(TrayTileSettings.ColumnsMax, t.Columns);
        Assert.Equal(TrayTileSettings.RowsMin, t.Rows);
        Assert.False(t.Clamp());
    }

    [Fact]
    public void ClampNeverLeavesEverythingHidden()
    {
        var t = new TrayTileSettings { Hidden = [.. TrayTileSettings.All] };
        t.Clamp();
        Assert.Single(t.Visible());
    }

    [Fact]
    public void LastVisibleTileCannotBeHidden()
    {
        var t = new TrayTileSettings();
        Assert.True(t.SetHidden("eye", true));
        Assert.True(t.SetHidden("pause", true));
        Assert.True(t.SetHidden("water", true));
        Assert.False(t.SetHidden("stretch", true));
        Assert.Equal(["stretch"], t.Visible());
        Assert.True(t.SetHidden("eye", false));
        Assert.Equal(["stretch", "eye"], t.Visible());
    }

    [Fact]
    public void MoveSwapsWithTheNextVisibleTileAndKeepsHiddenOnesPlaced()
    {
        var t = new TrayTileSettings();
        t.SetHidden("eye", true);
        var among = t.Visible();
        Assert.Equal(["stretch", "pause", "water"], among);
        Assert.True(t.Move("stretch", 1, among));
        Assert.Equal(["pause", "stretch", "water"], t.Visible());
        Assert.Equal(TrayTileSettings.All.Length, t.Order.Count);
        Assert.False(t.Move("pause", -1, t.Visible()));
        Assert.False(t.Move("water", 1, t.Visible()));
    }

    [Fact]
    public void UnavailableTilesAreSkippedButKeepTheirPlace()
    {
        var t = new TrayTileSettings();
        Assert.Equal(["stretch", "eye", "pause"], t.Visible(id => id != "water"));
        Assert.Contains("water", t.Order);
    }

    [Fact]
    public void ResizeClampsAndReportsChange()
    {
        var t = new TrayTileSettings();
        Assert.True(t.Resize(4, 3));
        Assert.False(t.Resize(4, 3));
        Assert.True(t.Resize(1, 99));
        Assert.Equal((2, 4), (t.Columns, t.Rows));
    }

    [Theory]
    [InlineData(0, 3, 0)]
    [InlineData(1, 3, 1)]
    [InlineData(4, 3, 2)]
    [InlineData(4, 2, 2)]
    [InlineData(5, 2, 3)]
    public void RowsForCountsWholeRows(int tiles, int cols, int rows) => Assert.Equal(rows, TrayTileSettings.RowsFor(tiles, cols));

    [Fact]
    public void VisibleRowsIsCappedByStoredRowsAndByNeed()
    {
        var t = new TrayTileSettings { Columns = 2, Rows = 1 };
        Assert.Equal(1, t.VisibleRows(4));
        t.Rows = 4;
        Assert.Equal(2, t.VisibleRows(4));
    }

    [Fact]
    public void LayoutSurvivesSaveAndLoadAndOldFilesGetDefaults()
    {
        var path = Path.Combine(Path.GetTempPath(), "deskpal-tiles-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var s = new DeskPalSettings();
            s.TrayTiles.SetHidden("water", true);
            s.TrayTiles.Move("stretch", 1, s.TrayTiles.Visible());
            s.TrayTiles.Resize(4, 1);
            File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(s));
            var back = JsonFileStore.Load<DeskPalSettings>(path, TimeProvider.System);
            back.Migrate();
            Assert.Equal(s.TrayTiles.Order, back.TrayTiles.Order);
            Assert.Equal(["water"], back.TrayTiles.Hidden);
            Assert.Equal((4, 1), (back.TrayTiles.Columns, back.TrayTiles.Rows));

            File.WriteAllText(path, """{ "SettingsVersion": 3, "StretchMinutes": 45 }""");
            var old = JsonFileStore.Load<DeskPalSettings>(path, TimeProvider.System);
            old.Migrate();
            Assert.True(old.TrayTiles.IsDefault);
        }
        finally { File.Delete(path); }
    }
}
