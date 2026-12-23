using System.Text.RegularExpressions;
using System.Xml.Linq;
using DeskPal.Core;

namespace DeskPal.Core.Tests;

// The tour follows the new shell, and batch 5's strings exist in all 20 locales.
public class Batch5TourAndStringsTests
{
    private static Dictionary<string, string> Strings(string locale) =>
        XDocument.Load(Path.Combine(TestRepo.App("Strings"), locale, "Resources.resw")).Root!.Elements("data")
            .ToDictionary(d => (string)d.Attribute("name")!, d => (string)d.Element("value")!, StringComparer.Ordinal);

    private static IEnumerable<string> Locales() =>
        Directory.EnumerateDirectories(TestRepo.App("Strings")).Select(Path.GetFileName).OfType<string>();

    [Fact]
    public void TheTour_HasTheNewShellsStops_InOrder_AndStaysWithinTheLimits()
    {
        var ids = TourSteps.Default.Select(s => s.Id).ToList();
        Assert.InRange(ids.Count, 10, 14);
        string[] shell = ["rooms", "ribbon", "palette", "bloop", "garden", "gear"];
        Assert.All(shell, id => Assert.Contains(id, ids));
        Assert.True(ids.IndexOf("rooms") < ids.IndexOf("ribbon") && ids.IndexOf("ribbon") < ids.IndexOf("palette") && ids.IndexOf("palette") < ids.IndexOf("gear"));
        // The old pane's stops are gone.
        Assert.DoesNotContain("home", ids);
        Assert.DoesNotContain("today", ids);
        Assert.DoesNotContain("reminders", ids);
    }

    [Fact]
    public void EveryStop_HasATitleAndABody_InEveryLocale_AndNoStringIsLeftOver()
    {
        var ids = TourSteps.Default.Where(s => !s.IsWelcome || s.Id == TourSteps.WelcomeId).Select(s => s.Id).Distinct().ToList();
        foreach (var locale in Locales())
        {
            var s = Strings(locale);
            foreach (var id in ids)
            {
                Assert.True(s.TryGetValue("Tour_" + id + "_Title", out var t) && t.Trim().Length > 0, $"{locale}: Tour_{id}_Title");
                Assert.True(s.TryGetValue("Tour_" + id + "_Body", out var b) && b.Trim().Length > 0, $"{locale}: Tour_{id}_Body");
            }
            foreach (var old in new[] { "Tour_home_Title", "Tour_home_Body", "Tour_today_Title", "Tour_today_Body", "Tour_reminders_Title", "Tour_reminders_Body" })
                Assert.False(s.ContainsKey(old), $"{locale}: {old} is no longer used");
        }
    }

    [Fact]
    public void EveryShowMeTarget_ResolvesInTheShell()
    {
        foreach (var step in TourSteps.Default.Where(s => s.Page is not null))
        {
            var tag = step.Page!;
            var target = ShellRoutes.ForNavTag(tag);
            Assert.True(target.Place is ShellPlace.Room or ShellPlace.Surface or ShellPlace.Panel, $"{step.Id}: {tag}");
            var withSection = ShellRoutes.ForNavTag(tag + "#x");
            Assert.Equal(target.View, withSection.View);
        }
        Assert.Equal("ribbon", TourSteps.Default.Single(s => s.Id == "ribbon").Section);
        Assert.Equal((ShellPlace.Surface, "settings"), (ShellRoutes.ForNavTag("settings").Place, ShellRoutes.ForNavTag("settings").View));
        Assert.Equal("settings", TourSteps.Default.Single(s => s.Id == "gear").Page);
    }

    [Fact]
    public void TheTour_NeverBlocks_ItCanBeSkippedFromEveryStop()
    {
        for (var i = 0; i < TourSteps.Default.Count; i++)
        {
            var flow = new TourFlow(start: i);
            flow.Skip();
            Assert.True(flow.Ended);
            Assert.True(flow.Skipped);
        }
        var src = TestRepo.ReadApp("TourWindow.cs");
        Assert.Contains("Tour_Skip", src, StringComparison.Ordinal);
        // It is a small window beside the app, not a modal over it.
        Assert.DoesNotContain("ContentDialog", src, StringComparison.Ordinal);
    }

    private static readonly string[] Batch5Keys =
    [
        "Bloop_Stage_Label", "Custom_Tile_PreviewOnly", "Pro_Chip_Plain", "Pro_Chip_Free_Tip", "Pro_Chip_Owned_Tip",
        "Language_Sheet_Blocked", "Language_Sheet_Choice", "Language_Sheet_Current", "Language_Sheet_Open", "Language_Sheet_Open_Tip", "Language_Sheet_Title",
        "Remove_Toast_Many", "Remove_Toast_NotSaved", "Remove_Toast_One", "Remove_Undo", "Remove_Undo_Tip",
        "Settings_Revert_Button", "Settings_Revert_Failed", "Settings_Revert_Line_Changed", "Settings_Revert_Line_Clean", "Settings_Revert_Line_Newer",
        "Settings_Revert_Line_Resumed", "Settings_Revert_Line_SaveBlocked", "Settings_Revert_Tip", "Settings_Revert_Tip_Blocked", "Settings_Revert_Tip_Clean",
        "Tour_rooms_Title", "Tour_rooms_Body", "Tour_ribbon_Title", "Tour_ribbon_Body", "Tour_palette_Title", "Tour_palette_Body", "Tour_gear_Title", "Tour_gear_Body",
    ];

    [Fact]
    public void Batch5Strings_ExistInAll20Locales_WithTheirPlaceholders()
    {
        Assert.Equal(34, Batch5Keys.Length);
        var en = Strings("en-US");
        var locales = Locales().ToList();
        Assert.Equal(20, locales.Count);
        foreach (var locale in locales)
        {
            var s = Strings(locale);
            foreach (var key in Batch5Keys)
            {
                Assert.True(s.TryGetValue(key, out var value) && value.Trim().Length > 0, $"{locale}: {key}");
                Assert.Equal(Regex.Matches(en[key], @"\{\d\}").Select(m => m.Value).OrderBy(x => x), Regex.Matches(value!, @"\{\d\}").Select(m => m.Value).OrderBy(x => x));
            }
        }
    }

    [Fact]
    public void EveryKeyTheCodeAsksFor_Exists()
    {
        // Keys the batch 5 code names directly (state models return them; pages read them through Loc).
        var en = Strings("en-US");
        var fromModels = new[]
        {
            "Settings_Revert_Line_Newer", "Settings_Revert_Line_SaveBlocked", "Settings_Revert_Line_Clean", "Settings_Revert_Line_Resumed", "Settings_Revert_Line_Changed",
            "Settings_Revert_Tip", "Settings_Revert_Tip_Clean", "Settings_Revert_Tip_Blocked", SettingsRevertState.ButtonKey,
            "Settings_Revert_OnlyCrashOff", "Settings_Revert_ExceptCrashOff",
            "Language_Sheet_Current", "Language_Sheet_Choice", "Language_Sheet_Blocked", "Remove_Toast_One", "Remove_Toast_Many",
        };
        Assert.All(fromModels, k => Assert.True(en.ContainsKey(k), k));
    }

    [Fact]
    public void SelectableText_AndTooltips_OnTheNewSurfaces()
    {
        var xaml = TestRepo.ReadApp("SettingsPage.xaml");
        var toast = xaml[xaml.IndexOf("UndoToastText", StringComparison.Ordinal)..][..400];
        Assert.Contains("IsTextSelectionEnabled=\"True\"", toast, StringComparison.Ordinal);
        var code = TestRepo.ReadApp("SettingsPage.xaml.cs");
        Assert.Contains("ToolTipService.SetToolTip(UndoToastButton", code, StringComparison.Ordinal);
        var pages = TestRepo.ReadApp("MainPages.cs");
        Assert.Contains("IsTextSelectionEnabled = true", pages, StringComparison.Ordinal);
    }
}
