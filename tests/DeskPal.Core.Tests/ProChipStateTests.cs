using DeskPal.Core;

namespace DeskPal.Core.Tests;

// The Pro chip in the title bar: one state model for every tier. Batch 4's Free-tier capture showed no chip because the old rule
// (Pro.ChipText) returned nothing for Free and Owned; the chip is now in the bar in every Pro state while the window is wide.
public class ProChipStateTests
{
    private static ProState Pro(ProTier tier, int days = 0) => new(tier, days, tier != ProTier.Free);

    [Fact]
    public void Free_ShowsThePlainChip_WhenWide()
    {
        var s = ProChipState.Evaluate(new(Pro(ProTier.Free), false, false));
        Assert.Equal(ProChipKind.Free, s.Kind);
        Assert.True(s.InTitleBar);
        Assert.Equal("Pro_Chip_Plain", s.TextKey);
        Assert.Equal("Pro_Chip_Free_Tip", s.TipKey);
        Assert.Null(s.TextArg);
    }

    [Fact]
    public void Owned_ShowsThePlainChip_WhenWide()
    {
        var s = ProChipState.Evaluate(new(Pro(ProTier.Owned), false, false));
        Assert.Equal(ProChipKind.Owned, s.Kind);
        Assert.True(s.InTitleBar);
        Assert.Equal("Pro_Chip_Owned_Tip", s.TipKey);
    }

    [Theory]
    [InlineData(10, ProChipKind.Trial, "Pro_Chip_Trial")]
    [InlineData(2, ProChipKind.Trial, "Pro_Chip_Trial")]
    [InlineData(1, ProChipKind.TrialLastDay, "Pro_Chip_TrialLastDay")]
    [InlineData(0, ProChipKind.TrialLastDay, "Pro_Chip_TrialLastDay")]
    public void Trial_CountsItsDays(int days, ProChipKind kind, string key)
    {
        var s = ProChipState.Evaluate(new(Pro(ProTier.Trial, days), false, false));
        Assert.Equal(kind, s.Kind);
        Assert.Equal(key, s.TextKey);
        Assert.Equal(kind == ProChipKind.Trial ? days : null, s.TextArg);
        Assert.True(s.InTitleBar);
    }

    [Fact]
    public void AnEndedTrial_SaysSoUntilItsSummaryIsRead()
    {
        var due = ProChipState.Evaluate(new(Pro(ProTier.Free), true, false));
        Assert.Equal(ProChipKind.Ended, due.Kind);
        Assert.Equal("Pro_Chip_Ended", due.TextKey);
        var read = ProChipState.Evaluate(new(Pro(ProTier.Free), false, false));
        Assert.Equal(ProChipKind.Free, read.Kind);
    }

    [Theory]
    [InlineData(ProTier.Free)]
    [InlineData(ProTier.Trial)]
    [InlineData(ProTier.Owned)]
    public void Narrow_MovesTheChipToTheAppMenu_InEveryTier(ProTier tier)
    {
        Assert.False(ProChipState.Evaluate(new(Pro(tier, 5), false, true)).InTitleBar);
        Assert.True(ProChipState.Evaluate(new(Pro(tier, 5), false, false)).InTitleBar);
    }

    [Fact]
    public void ShellRulesAgree_TheChipIsInTheBarExactlyWhenTheSwitcherSaysSo()
    {
        foreach (var width in new[] { 600.0, 899.0, 900.0, 1280.0 })
        {
            var shell = RoomSwitcherState.Evaluate(new RoomSwitcherInput(ShellRoom.Today, ShellSurface.None, width));
            Assert.Equal(shell.ProChipInTitleBar, ProChipState.Evaluate(new(Pro(ProTier.Free), false, !shell.ProChipInTitleBar)).InTitleBar);
            Assert.Equal(width >= RoomSwitcherState.NarrowBelow, shell.ProChipInTitleBar);
        }
    }

    // Fails on the batch 4 tree: the title bar asked Pro.ChipText(), which has no answer for Free and Owned.
    [Fact]
    public void TheTitleBar_UsesTheStateModel_NotTheOldTrialOnlyText()
    {
        var bar = TestRepo.ReadApp(Path.Combine("Shell", "ShellTitleBar.cs"));
        Assert.Contains("ProChipState.Evaluate", bar, StringComparison.Ordinal);
        Assert.DoesNotContain("Pro.ChipText", bar, StringComparison.Ordinal);
        Assert.DoesNotContain("ChipText()", TestRepo.ReadApp("Pro.cs"), StringComparison.Ordinal);
    }

    // Fails on the batch 4 tree: the day column's scroll bar was "Auto" (hidden until hovered), so the Streaks card at the bottom
    // of the Dark-today capture looked cut off instead of scrollable.
    [Fact]
    public void TheDayColumn_Scrolls_WithABarThatIsAlwaysShown()
    {
        var xaml = TestRepo.ReadApp("HomePage.xaml");
        var at = xaml.IndexOf("x:Name=\"DayScroller\"", StringComparison.Ordinal);
        var tag = xaml[at..xaml.IndexOf('>', at)];
        Assert.Contains("VerticalScrollBarVisibility=\"Visible\"", tag, StringComparison.Ordinal);
        var code = TestRepo.ReadApp("HomePage.xaml.cs");
        Assert.Contains("DayScroller.VerticalScrollBarVisibility = ScrollBarVisibility.Visible;", code, StringComparison.Ordinal);
        Assert.Contains("DayScroller.VerticalScrollMode = ScrollMode.Auto;", code, StringComparison.Ordinal);
        Assert.Contains("ChangeView(null, target.ScrollableHeight", code, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryChipKey_ExistsInEveryLocale()
    {
        var keys = new[] { "Pro_Chip_Plain", "Pro_Chip_Free_Tip", "Pro_Chip_Owned_Tip", "Pro_Chip_Trial", "Pro_Chip_TrialLastDay", "Pro_Chip_Ended", "Pro_Chip_Tip" };
        foreach (var dir in Directory.EnumerateDirectories(TestRepo.App("Strings")))
        {
            var text = File.ReadAllText(Path.Combine(dir, "Resources.resw"));
            foreach (var key in keys) Assert.Contains($"<data name=\"{key}\"", text, StringComparison.Ordinal);
        }
    }
}
