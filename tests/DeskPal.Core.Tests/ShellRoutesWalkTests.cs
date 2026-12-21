using System.Text.RegularExpressions;
using DeskPal.Core;

namespace DeskPal.Core.Tests;

// The walk in the new shell: every row of the route table lands somewhere the main window's shell can show (a room, a
// surface with Back, a side panel, a title-bar control, the palette pill, the shortcut sheet) or is someone else's job (a pop-up, a
// toast, an action, the system). Only the pane toggle is gone. The shell's source must declare every element the walk
// names, and must not contain a NavigationView: on the old shell (the pane) these tests fail.
public sealed class ShellRoutesWalkTests
{
    public static IEnumerable<object[]> Rows() => DeskPalRoutes.All.Select(r => new object[] { r.Id });

    private static string ShellSource()
    {
        var files = new[] { TestRepo.App("MainWindow.cs") }
            .Concat(Directory.EnumerateFiles(TestRepo.App("Shell"), "*.cs", SearchOption.TopDirectoryOnly));
        return string.Join("\n", files.Select(File.ReadAllText));
    }

    [Theory]
    [MemberData(nameof(Rows))]
    public void EveryRow_ResolvesInTheNewShell(string id)
    {
        var row = DeskPalRoutes.All.Single(r => r.Id == id);
        var target = ShellRoutes.ForDestination(row.Resolved);
        Assert.NotNull(target);
        if (id == "NavTarget:pane-toggle") { Assert.Equal(ShellPlace.Removed, target!.Place); return; }
        Assert.NotEqual(ShellPlace.Removed, target!.Place);
        if (target.Place is ShellPlace.Room or ShellPlace.Surface or ShellPlace.Panel)
        {
            Assert.False(string.IsNullOrEmpty(target.View), $"{id}: no view for {target}");
            // Home and the old Today page are one room now: there is no separate "home" view any more.
            Assert.Contains(target.View!, new[] { "today", "bloop", "garden", "settings", "pro", "about" });
        }
        if (target.Place != ShellPlace.Outside)
            Assert.True(ShellRoutes.ShellElementIds.Contains(target.AutomationId), $"{id}: {target.AutomationId} is not a shell element");
    }

    [Fact]
    public void TheShell_DeclaresEveryElementTheWalkNames_AndHasNoNavigationPane()
    {
        var shell = ShellSource();
        Assert.DoesNotContain("NavigationView", shell, StringComparison.Ordinal);
        Assert.DoesNotContain("PaneDisplayMode", shell, StringComparison.Ordinal);
        // Element ids are built from ShellRoutes in the shell; each id builder or constant must be used there.
        Assert.Contains("ShellRoutes.RoomAutomationId(room)", shell, StringComparison.Ordinal);
        Assert.Contains("ShellRoutes.SurfaceAutomationId(_state.Surface)", shell, StringComparison.Ordinal);
        Assert.Contains("ShellRoutes.PanelAutomationId(", shell, StringComparison.Ordinal);
        foreach (var constant in new[] { "AppMenuId", "PaletteId", "ProChipId", "PauseId", "GearId", "SwitcherId", "BackId", "ShortcutSheetId", "ContentId", "PanelCloseId" })
            Assert.Contains("ShellRoutes." + constant, shell, StringComparison.Ordinal);
        // Navigation goes through the route table, not a local list of tags.
        Assert.Contains("ShellRoutes.ForNavTag(tag)", shell, StringComparison.Ordinal);
        Assert.Contains("ShellRoutes.NumberKeyTags", shell, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryNavTag_AndEveryOldNavTarget_LandsWhereTheTableSays()
    {
        foreach (var tag in ShellRoutes.NavTags)
        {
            var row = DeskPalRoutes.Find(DeskPalRouteKind.NavTarget, tag);
            Assert.NotNull(row);
            Assert.Equal(ShellRoutes.ForDestination(row!.Resolved), ShellRoutes.ForNavTag(tag));
        }
        // A section after # is kept for Settings (the heading to scroll to).
        var section = ShellRoutes.ForNavTag("settings#Working hours");
        Assert.Equal(ShellPlace.Surface, section.Place);
        Assert.Equal("Working hours", section.Section);
        // Unknown tags (and the palette-only search item) land on the Today room's stage, as Home did.
        foreach (var tag in new[] { "nonsense", "search", null })
        {
            var t = ShellRoutes.ForNavTag(tag);
            Assert.Equal(ShellPlace.Room, t.Place);
            Assert.Equal("today", t.View);
            Assert.Equal("stage", t.Section);
        }
        // Pro and About are panels over the room, with their own element ids.
        var pro = ShellRoutes.ForNavTag("pro");
        Assert.Equal(ShellPlace.Panel, pro.Place);
        Assert.Equal(ShellPanel.Pro, ShellRoutes.PanelOf(pro));
        Assert.Equal("ShellPanelPro", pro.AutomationId);
        Assert.Equal(ShellPanel.About, ShellRoutes.PanelOf(ShellRoutes.ForNavTag("about")));
        Assert.Equal(ShellSurface.None, ShellRoutes.SurfaceOf(pro));
    }

    [Fact]
    public void CtrlOneToSix_KeepTheirOldTargets()
    {
        Assert.Equal(6, ShellRoutes.NumberKeyTags.Count);
        for (var n = 1; n <= 6; n++)
        {
            var hotkey = DeskPalRoutes.Find(DeskPalRouteKind.Hotkey, "Ctrl+" + n)!;
            var viaKey = ShellRoutes.ForNavTag(ShellRoutes.NumberKeyTags[n - 1]);
            Assert.Equal(ShellRoutes.ForDestination(hotkey.Resolved), viaKey);
        }
        // Ctrl+5 and Ctrl+6 open the Pro and About panels beside the room.
        Assert.Equal(ShellPlace.Panel, ShellRoutes.ForNavTag(ShellRoutes.NumberKeyTags[4]).Place);
        Assert.Equal("pro", ShellRoutes.ForNavTag(ShellRoutes.NumberKeyTags[4]).View);
        Assert.Equal(ShellPlace.Panel, ShellRoutes.ForNavTag(ShellRoutes.NumberKeyTags[5]).Place);
        Assert.Equal("about", ShellRoutes.ForNavTag(ShellRoutes.NumberKeyTags[5]).View);
        // Ctrl+1 shows the Today room's stage (old Home), Ctrl+2 its day column (old Today page): one room, two sections.
        var stage = ShellRoutes.ForNavTag(ShellRoutes.NumberKeyTags[0]);
        var day = ShellRoutes.ForNavTag(ShellRoutes.NumberKeyTags[1]);
        Assert.Equal("today", stage.View);
        Assert.Equal("today", day.View);
        Assert.Equal("stage", stage.Section);
        Assert.Equal("day-column", day.Section);
    }

    [Fact]
    public void TheAppMenu_HasEveryConceptItem_AndEachOneWorks()
    {
        Assert.Equal(
            ["today", "bloop", "garden", "settings", "evolution", "shortcuts", "whatsNew", "tour", "feedback", "about", "hide", "exit"],
            ShellRoutes.AppMenu.Select(m => m.Id).ToList());
        var shell = ShellSource();
        foreach (var entry in ShellRoutes.AppMenu)
        {
            if (entry.Tag is { } tag) Assert.Contains(tag, ShellRoutes.NavTags);
            else Assert.Contains($"case \"{entry.Id}\":", shell, StringComparison.Ordinal);
            if (entry.Shortcut is { } keys) Assert.NotNull(DeskPalRoutes.Find(DeskPalRouteKind.Hotkey, keys));
        }
    }

    [Fact]
    public void TheShortcutSheet_ListsOnlyKeysTheTableKnows_AndTheShellBindsF1AndCtrlSlash()
    {
        foreach (var (keys, _) in ShellRoutes.Shortcuts)
            Assert.NotNull(DeskPalRoutes.Find(DeskPalRouteKind.Hotkey, keys));
        var shell = ShellSource();
        Assert.Contains("VirtualKey.F1", shell, StringComparison.Ordinal);
        Assert.Contains("0xBF", shell, StringComparison.Ordinal);
        Assert.Contains("VirtualKey.Escape", shell, StringComparison.Ordinal);
    }

    // Rooms and surfaces are built once and kept; a click on a room never builds its page again.
    [Fact]
    public void RoomsAreCached_AndSwitchingUsesTheSharedMotionTokens()
    {
        var main = TestRepo.ReadApp("MainWindow.cs");
        Assert.Contains("_bloopPage ??= new BloopPage(_ctx)", main, StringComparison.Ordinal);
        Assert.Contains("ReferenceEquals(_host.Children[0], page)", main, StringComparison.Ordinal);
        Assert.Contains("Motion.FadeAndSlide(_host", main, StringComparison.Ordinal);
        var switcher = TestRepo.ReadApp(Path.Combine("Shell", "RoomSwitcher.cs"));
        Assert.Contains("Motion.Settle(", switcher, StringComparison.Ordinal);
        Assert.Contains("Motion.Ms(", switcher, StringComparison.Ordinal);
        // No hand-rolled timings in the shell.
        Assert.DoesNotMatch(new Regex(@"TimeSpan\.FromMilliseconds\("), ShellSource());
    }

    [Fact]
    public void RoomSegments_AreSelectionItems_WithNamesTooltipsAndKeys()
    {
        var switcher = TestRepo.ReadApp(Path.Combine("Shell", "RoomSwitcher.cs"));
        // RadioButton: UI Automation exposes SelectionItem (IsSelected) for each room.
        Assert.Contains("new RadioButton", switcher, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetName(button", switcher, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetAcceleratorKey(button", switcher, StringComparison.Ordinal);
        Assert.Contains("ToolTipService.SetToolTip(s.Host", switcher, StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetHelpText(s.Button", switcher, StringComparison.Ordinal);
        Assert.Contains("VirtualKey.Left", switcher, StringComparison.Ordinal);
    }

    // The title bar: the caption region stops at the caption buttons and every control passes its clicks through.
    [Fact]
    public void TheTitleBar_Drags_ButKeepsItsControlsClickable()
    {
        var main = TestRepo.ReadApp("MainWindow.cs");
        Assert.Contains("ExtendsContentIntoTitleBar = true", main, StringComparison.Ordinal);
        Assert.DoesNotContain("SetTitleBar(", main, StringComparison.Ordinal);
        Assert.Contains("NonClientRegionKind.Caption", main, StringComparison.Ordinal);
        Assert.Contains("NonClientRegionKind.Passthrough", main, StringComparison.Ordinal);
        Assert.Contains("AppWindow.TitleBar.RightInset", main, StringComparison.Ordinal);
        Assert.Contains("_titleBar.InteractiveElements()", main, StringComparison.Ordinal);
        var bar = TestRepo.ReadApp(Path.Combine("Shell", "ShellTitleBar.cs"));
        foreach (var element in new[] { "_menuButton", "_palette", "_proChip", "_pause", "_gear" })
            Assert.Contains("yield return " + element, bar, StringComparison.Ordinal);
        Assert.Contains("public const double Height40 = 40", bar, StringComparison.Ordinal);
        // The palette pill reuses the existing light-dismiss palette flyout.
        Assert.Contains("CommandPaletteFlyout.Show(_root, _ctx, anchor)", main, StringComparison.Ordinal);
    }
}
