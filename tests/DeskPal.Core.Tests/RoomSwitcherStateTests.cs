using System.Text.RegularExpressions;
using System.Xml.Linq;
using DeskPal.Core;

namespace DeskPal.Core.Tests;

// The shell's one state model: which room is selected, which rooms work, narrow or wide, which surface is open, and the
// one status line of each state (never the same text for two causes).
public sealed class RoomSwitcherStateTests
{
    private static RoomSwitcherState Eval(ShellRoom room = ShellRoom.Today, ShellSurface surface = ShellSurface.None, double width = 1280,
        IReadOnlyDictionary<ShellRoom, string>? locked = null, bool readOnly = false, ShellPanel panel = ShellPanel.None) =>
        RoomSwitcherState.Evaluate(new RoomSwitcherInput(room, surface, width, locked, readOnly, panel));

    [Theory]
    [InlineData(ShellRoom.Today)]
    [InlineData(ShellRoom.Bloop)]
    [InlineData(ShellRoom.Garden)]
    public void InARoom_ThatRoomAloneIsSelected_AndThereIsNoBack(ShellRoom room)
    {
        var s = Eval(room);
        Assert.Equal(ShellStateKind.Room, s.Kind);
        Assert.Equal(room, s.Selected);
        Assert.Single(s.Segments, g => g.Selected);
        Assert.True(s.Segments.Single(g => g.Selected).Room == room);
        Assert.All(s.Segments, g => Assert.True(g.Enabled));
        Assert.False(s.BackVisible);
        Assert.Equal("Shell_Status_Room", s.StatusKey);
    }

    [Theory]
    [InlineData(ShellSurface.Settings, false, ShellStateKind.Settings, "Shell_Status_Settings")]
    [InlineData(ShellSurface.Settings, true, ShellStateKind.SettingsReadOnly, "Shell_Status_SettingsReadOnly")]
    public void ASurface_HasBack_NoSelectedRoom_AndItsOwnStatus(ShellSurface surface, bool readOnly, ShellStateKind kind, string status)
    {
        var s = Eval(ShellRoom.Garden, surface, readOnly: readOnly);
        Assert.Equal(kind, s.Kind);
        Assert.Null(s.Selected);
        Assert.DoesNotContain(s.Segments, g => g.Selected);
        Assert.True(s.BackVisible);
        Assert.Equal(ShellRoom.Garden, s.Room);   // Back returns here
        Assert.Equal(status, s.StatusKey);
        // The rooms stay usable under a surface: a click on one closes the surface and opens the room.
        Assert.All(s.Segments, g => Assert.True(g.Enabled));
    }

    // Pro and About are right-side panels: the room stays on screen and selected, there is no Back bar (the panel closes itself).
    [Theory]
    [InlineData(ShellPanel.Pro, ShellStateKind.Pro, "Shell_Status_Pro")]
    [InlineData(ShellPanel.About, ShellStateKind.About, "Shell_Status_About")]
    public void APanel_LeavesTheRoomSelected_HasNoBack_AndItsOwnStatus(ShellPanel panel, ShellStateKind kind, string status)
    {
        var s = Eval(ShellRoom.Garden, panel: panel);
        Assert.Equal(kind, s.Kind);
        Assert.Equal(panel, s.Panel);
        Assert.Equal(ShellSurface.None, s.Surface);
        Assert.Equal(ShellRoom.Garden, s.Selected);
        Assert.Single(s.Segments, g => g.Selected);
        Assert.False(s.BackVisible);
        Assert.Equal(status, s.StatusKey);
        Assert.All(s.Segments, g => Assert.True(g.Enabled));
    }

    [Fact]
    public void SettingsCoversTheRoom_SoItWinsOverAPanel()
    {
        var s = Eval(surface: ShellSurface.Settings, panel: ShellPanel.Pro);
        Assert.Equal(ShellStateKind.Settings, s.Kind);
        Assert.Equal(ShellPanel.None, s.Panel);
        Assert.True(s.BackVisible);
    }

    [Fact]
    public void EveryState_HasItsOwnStatusLine()
    {
        var keys = new[]
        {
            Eval().StatusKey,
            Eval(surface: ShellSurface.Settings).StatusKey,
            Eval(surface: ShellSurface.Settings, readOnly: true).StatusKey,
            Eval(panel: ShellPanel.Pro).StatusKey,
            Eval(panel: ShellPanel.About).StatusKey,
        };
        Assert.Equal(keys.Length, keys.Distinct().Count());
        Assert.Equal(Enum.GetValues<ShellStateKind>().Length, keys.Length);
        // Read-only only matters while Settings is open.
        Assert.Equal("Shell_Status_Room", Eval(readOnly: true).StatusKey);
    }

    [Theory]
    [InlineData(860, true)]
    [InlineData(899, true)]
    [InlineData(900, false)]
    [InlineData(1280, false)]
    public void BelowNineHundred_TheShellIsNarrow(double width, bool narrow)
    {
        var s = Eval(width: width);
        Assert.Equal(narrow, s.Narrow);
        Assert.Equal(!narrow, s.ProChipInTitleBar);
        Assert.True(narrow ? s.PalettePillWidth < 300 : s.PalettePillWidth >= 400);
        Assert.True(narrow ? s.SegmentMinWidth == 0 : s.SegmentMinWidth > 0);
        // Narrow keeps icon and label on every segment (no icon-only rooms).
        Assert.All(s.Segments, g => { Assert.False(string.IsNullOrEmpty(g.Glyph)); Assert.False(string.IsNullOrEmpty(g.LabelKey)); });
    }

    [Fact]
    public void ALockedRoom_IsDisabled_WithItsReason_AndAskingForItShowsToday()
    {
        var locked = new Dictionary<ShellRoom, string> { [ShellRoom.Garden] = "Some_Reason_Key" };
        var s = Eval(ShellRoom.Garden, locked: locked);
        Assert.Equal(ShellRoom.Today, s.Selected);
        var garden = s.Segments.Single(g => g.Room == ShellRoom.Garden);
        Assert.False(garden.Enabled);
        Assert.Equal("Some_Reason_Key", garden.TooltipKey);
        Assert.True(s.Segments.Single(g => g.Room == ShellRoom.Bloop).Enabled);
    }

    [Fact]
    public void Today_CanNeverBeLocked()
    {
        var s = Eval(locked: new Dictionary<ShellRoom, string> { [ShellRoom.Today] = "Some_Reason_Key" });
        Assert.True(s.Segments.Single(g => g.Room == ShellRoom.Today).Enabled);
        Assert.Equal(ShellRoom.Today, s.Selected);
    }

    [Fact]
    public void Segments_ComeInConceptOrder_WithTheirOldShortcuts()
    {
        var s = Eval();
        Assert.Equal([ShellRoom.Today, ShellRoom.Bloop, ShellRoom.Garden], s.Segments.Select(g => g.Room).ToList());
        Assert.Equal(["Ctrl+1", "Ctrl+3", "Ctrl+4"], s.Segments.Select(g => g.Shortcut).ToList());
        foreach (var g in s.Segments)
            Assert.Equal(ShellRoutes.ForDestination(DeskPalRoutes.Find(DeskPalRouteKind.Hotkey, g.Shortcut)!.Resolved)!.Name, g.Room.ToString().ToLowerInvariant());
    }

    // Every resource key the Core shell models hand to the app exists in every locale (a raw key would show otherwise).
    [Fact]
    public void EveryKeyTheShellModelsUse_ExistsInAllLocales()
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var info in RoomSwitcherState.RoomInfo.Values) { keys.Add(info.LabelKey); keys.Add(info.TipKey); }
        foreach (var kind in Enum.GetValues<ShellSurface>())
            keys.Add(Eval(surface: kind, readOnly: false).StatusKey);
        foreach (var panel in Enum.GetValues<ShellPanel>())
            keys.Add(Eval(panel: panel).StatusKey);
        keys.Add(Eval(surface: ShellSurface.Settings, readOnly: true).StatusKey);
        foreach (var m in ShellRoutes.AppMenu) keys.Add(m.LabelKey);
        foreach (var (_, label) in ShellRoutes.Shortcuts) keys.Add(label);
        foreach (var k in new[] { "Settings_Newer_Status", "Settings_Newer_StatusNoCopy", "Settings_Newer_Details", "State_Newer_Status", "State_Unreadable_Status", "State_Unreadable_Details", "State_File_Details", "State_Damaged_Status_Backup", "State_Damaged_Status_Fresh", "State_Damaged_Details", "Common_CopyDetails", "Common_CopyDetails_Tip" })
            keys.Add(k);
        // Keys the shell asks for by literal in its own files.
        var shell = string.Join("\n", new[] { TestRepo.App("MainWindow.cs") }
            .Concat(Directory.EnumerateFiles(TestRepo.App("Shell"), "*.cs")).Select(File.ReadAllText));
        foreach (Match m in Regex.Matches(shell, "Loc\\.(?:Get|Format)\\(\"([^\"]+)\"")) keys.Add(m.Groups[1].Value);
        Assert.True(keys.Count >= 30, "expected the shell's keys, found " + keys.Count);

        foreach (var dir in Directory.EnumerateDirectories(TestRepo.App("Strings")))
        {
            var names = XDocument.Load(Path.Combine(dir, "Resources.resw")).Root!.Elements("data")
                .Select(d => ResourceKeys.ToPriName((string)d.Attribute("name")!)).ToHashSet(StringComparer.Ordinal);
            foreach (var key in keys)
                Assert.True(names.Contains(ResourceKeys.ToPriName(key)),
                    $"{Path.GetFileName(dir)}: no string for {key}");
        }
    }

    [Fact]
    public void PalettePill_HidesBadgeFirst_ThenShortensPlaceholder()
    {
        var full = RoomSwitcherState.EvaluatePalettePill(availableWidth: 420, fullTextWidth: 180, badgeWidth: 52, chromeWidth: 41);
        Assert.True(full.ShowBadge);
        Assert.False(full.UseShortText);

        // Badge would overflow (41 + 180 + 8 + 52 = 281 > 240), but full placeholder alone fits (41 + 180 = 221 <= 240).
        var noBadge = RoomSwitcherState.EvaluatePalettePill(availableWidth: 240, fullTextWidth: 180, badgeWidth: 52, chromeWidth: 41);
        Assert.False(noBadge.ShowBadge);
        Assert.False(noBadge.UseShortText);

        // Even the full placeholder alone overflows in a 624 px narrow window -> shorten to "Search".
        var shortened = RoomSwitcherState.EvaluatePalettePill(availableWidth: 110, fullTextWidth: 180, badgeWidth: 52, chromeWidth: 41);
        Assert.False(shortened.ShowBadge);
        Assert.True(shortened.UseShortText);
    }

    [Fact]
    public void SurfaceBar_StacksOntoFullWidthRow_WhenLeftThirdWouldTrimTitle()
    {
        // Wide window (1280): left third is (1280 - 300) / 2 = 490 px -> Back + Settings fits beside switcher.
        Assert.False(RoomSwitcherState.ShouldStackSurfaceBar(rowWidth: 1280, switcherWidth: 300, surfaceBarWidth: 240));

        // Narrow window (624): left third is (624 - 280) / 2 = 172 px -> stacks so "Einstellungen" is never trimmed.
        Assert.True(RoomSwitcherState.ShouldStackSurfaceBar(rowWidth: 624, switcherWidth: 280, surfaceBarWidth: 240));

        // Medium window (860) with large German text: left third is (860 - 340) / 2 = 260 px < 290 px -> stacks.
        Assert.True(RoomSwitcherState.ShouldStackSurfaceBar(rowWidth: 860, switcherWidth: 340, surfaceBarWidth: 290));
    }
}
