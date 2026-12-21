using System.Reflection;
using System.Text.RegularExpressions;
using DeskPal.Core.Integration;

namespace DeskPal.Core.Tests;

// The walk test: every nav target, page element, Settings card, tray item, hotkey, palette command, deep link, toast
// and pop-up window resolves to a destination. Run it in every batch of the redesign: a target that loses its home
// fails here. The table is also checked against the product code, so a new target without a row fails too.
public class DeskPalRoutesWalkTests
{
    public static IEnumerable<object[]> Rows() => DeskPalRoutes.All.Select(r => new object[] { r.Id });

    [Fact]
    public void TheTable_IsSound() => Assert.Empty(DeskPalRoutes.Validate());

    [Theory]
    [MemberData(nameof(Rows))]
    public void EveryRow_ResolvesToADestination(string id)
    {
        var row = DeskPalRoutes.All.Single(r => r.Id == id);
        var resolved = DeskPalRoutes.Resolve(row.Kind, row.Key);
        Assert.NotNull(resolved);
        Assert.Equal(row.Resolved, resolved);
        Assert.True(DeskPalRoutes.Surfaces[resolved!.Surface].Contains(resolved.Name), $"{id} -> {resolved}");
    }

    [Fact]
    public void ResolveIsCaseInsensitive_AndUnknownKeysResolveToNull()
    {
        Assert.Equal(DeskPalRoutes.Resolve(DeskPalRouteKind.NavTarget, "home"), DeskPalRoutes.Resolve(DeskPalRouteKind.NavTarget, "HOME"));
        Assert.Null(DeskPalRoutes.Resolve(DeskPalRouteKind.NavTarget, "no-such-page"));
    }

    [Fact]
    public void EveryRowOfTheConceptTable_OwnsAtLeastOneRoute()
    {
        var covered = DeskPalRoutes.All.Select(r => r.ConceptRow).ToHashSet();
        for (var row = 1; row <= DeskPalRoutes.ConceptRowCount; row++)
            Assert.True(covered.Contains(row), $"Concept row {row} has no route.");
    }

    [Fact]
    public void OnlyThePaneToggle_IsRemoved()
    {
        var removed = DeskPalRoutes.All.Where(r => r.Resolved.Surface == "removed").Select(r => r.Id).ToList();
        Assert.Single(removed);
        Assert.Equal("NavTarget:pane-toggle", removed[0]);
    }

    // ---- links ----

    [Fact]
    public void EveryDeepLinkPage_Resolves_ThroughTheRealParser()
    {
        foreach (var page in DeskPalLink.Pages)
        {
            Assert.NotNull(DeskPalRoutes.Find(DeskPalRouteKind.DeepLink, page));
            Assert.NotNull(DeskPalRoutes.ResolveLink($"deskpal:open?page={page}"));
        }
        Assert.Equal("surface:settings#portal", DeskPalRoutes.ResolveLink("deskpal:open?page=settings&section=automation")?.ToString());
        Assert.Equal("room:today#stage", DeskPalRoutes.ResolveLink("deskpal:open")?.ToString());          // no page: Home
        Assert.Equal("room:today#stage", DeskPalRoutes.ResolveLink("deskpal:open?page=nonsense")?.ToString());
    }

    // ---- the table against the product code ----

    [Fact]
    public void EveryNavigationTag_InTheMainWindow_HasARoute()
    {
        var tags = Regex.Matches(TestRepo.ReadApp("MainWindow.cs"), "Tag = \"(\\w+)\"").Select(m => m.Groups[1].Value).Distinct().ToList();
        Assert.True(tags.Count >= 6, "Expected at least six navigation tags, found " + tags.Count);
        foreach (var tag in tags)
            Assert.True(DeskPalRoutes.Find(DeskPalRouteKind.NavTarget, tag) is not null, "No NavTarget route for tag " + tag);
        Assert.True(DeskPalRoutes.Find(DeskPalRouteKind.NavTarget, "settings") is not null);
        Assert.True(DeskPalRoutes.Find(DeskPalRouteKind.NavTarget, "search") is not null);
    }

    [Fact]
    public void EveryPaletteCommand_HasARoute()
    {
        var text = TestRepo.ReadApp("CommandPaletteFlyout.cs");
        var ids = new List<string>();
        ids.AddRange(Regex.Matches(text, "\\bGo\\(\"(\\w+)\"").Select(m => "go:" + m.Groups[1].Value));
        ids.AddRange(Regex.Matches(text, "\\bGoSection\\(\"(\\w+)\"").Select(m => "go:settings#" + m.Groups[1].Value));
        ids.AddRange(Regex.Matches(text, "\\bnew\\(\"(\\w+)\", Loc\\.").Select(m => m.Groups[1].Value));
        Assert.True(ids.Count >= 20, "Expected the palette commands, found " + ids.Count);
        foreach (var id in ids)
            Assert.True(DeskPalRoutes.Find(DeskPalRouteKind.PaletteCommand, id) is not null, "No PaletteCommand route for " + id);
    }

    [Fact]
    public void EveryKeyboardShortcut_NamedInTheCode_HasARoute()
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in TestRepo.AppSourceFiles())
            foreach (Match m in Regex.Matches(File.ReadAllText(file), "\"(Ctrl\\+[^\"{}]+)\""))
                keys.Add(m.Groups[1].Value);
        Assert.True(keys.Count >= 8, "Expected the shortcuts named in the code, found " + keys.Count);
        foreach (var key in keys)
            Assert.True(DeskPalRoutes.Find(DeskPalRouteKind.Hotkey, key) is not null, "No Hotkey route for " + key);
        for (var n = 1; n <= 6; n++) Assert.NotNull(DeskPalRoutes.Find(DeskPalRouteKind.Hotkey, "Ctrl+" + n));
    }

    [Fact]
    public void EveryToastAction_HasARoute()
    {
        var app = TestRepo.ReadApp("App.xaml.cs");
        var start = app.IndexOf("private void OnNotificationInvoked", StringComparison.Ordinal);
        var handler = app[start..app.IndexOf("private void ShowEyeCue", start, StringComparison.Ordinal)];
        var actions = Regex.Matches(handler, "case \"([\\w-]+)\":").Select(m => m.Groups[1].Value)
            .Concat(Regex.Matches(app, "AddArgument\\(\"action\", \"([\\w-]+)\"\\)").Select(m => m.Groups[1].Value))
            .Distinct().ToList();
        Assert.True(actions.Count >= 9, "Expected the toast actions, found " + actions.Count);
        foreach (var action in actions)
            Assert.True(DeskPalRoutes.Find(DeskPalRouteKind.Toast, action) is not null, "No Toast route for action " + action);
    }

    [Fact]
    public void EveryWindowClass_HasARoute()
    {
        var names = new List<string>();
        foreach (var file in Directory.EnumerateFiles(TestRepo.App(), "*.cs", SearchOption.TopDirectoryOnly))
            names.AddRange(Regex.Matches(File.ReadAllText(file), "class (\\w+Window)\\s*:\\s*\\w*Window\\b").Select(m => m.Groups[1].Value));
        Assert.True(names.Count >= 10, "Expected the window classes, found " + names.Count);
        foreach (var name in names.Distinct())
            Assert.True(DeskPalRoutes.Find(DeskPalRouteKind.PopupWindow, name) is not null, "No PopupWindow route for " + name);
    }

    [Fact]
    public void EverySettingsSectionHeader_HasARoute()
    {
        var keys = Regex.Matches(TestRepo.ReadApp("SettingsPage.xaml.cs"), "Header\\(Loc\\.Get\\(\"(\\w+)\"\\)\\)").Select(m => m.Groups[1].Value).Distinct().ToList();
        Assert.True(keys.Count >= 8, "Expected the settings headers, found " + keys.Count);
        foreach (var key in keys)
            Assert.True(DeskPalRoutes.Find(DeskPalRouteKind.SettingsCard, key) is not null, "No SettingsCard route for " + key);
    }

    [Fact]
    public void EveryTrayMenuControl_AndQuickTile_HasARoute()
    {
        var controls = typeof(TrayMenuState).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.PropertyType == typeof(TrayMenuControlState)).Select(p => p.Name).ToList();
        Assert.True(controls.Count >= 9);
        foreach (var name in controls)
            Assert.True(DeskPalRoutes.Find(DeskPalRouteKind.TrayItem, "menu." + name) is not null, "No TrayItem route for menu " + name);
        foreach (var tile in TrayTileSettings.All)
            Assert.True(DeskPalRoutes.Find(DeskPalRouteKind.TrayItem, "quick.tile-" + tile) is not null, "No TrayItem route for tile " + tile);
    }

    [Fact]
    public void EveryTourStop_ReachesAPage_AndASettingsSection()
    {
        foreach (var step in TourSteps.Default)
        {
            if (step.Page is not null)
                Assert.True(DeskPalRoutes.Resolve(DeskPalRouteKind.NavTarget, step.Page) is not null, $"Tour stop {step.Id}: no route for page {step.Page}");
            if (step.SectionKey is not null)
                Assert.True(DeskPalRoutes.Resolve(DeskPalRouteKind.SettingsCard, step.SectionKey) is not null, $"Tour stop {step.Id}: no route for section {step.SectionKey}");
        }
    }

    [Fact]
    public void EveryControlCommand_HasARoute_WithNoScreen()
    {
        foreach (var cmd in ControlCommands.All)
            Assert.Equal("none:control-pipe", DeskPalRoutes.Resolve(DeskPalRouteKind.ControlCommand, cmd)?.ToString());
    }
}
