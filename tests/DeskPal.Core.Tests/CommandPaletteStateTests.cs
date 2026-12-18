using DeskPal.Core;

namespace DeskPal.Core.Tests;

public class CommandPaletteStateTests
{
    private static readonly PaletteCommand[] SampleCommands =
    [
        new("water", "Log water", "drink hydrate", "Ctrl+W"),
        new("stretch", "Start stretch", "break posture", "Ctrl+S"),
        new("settings", "Open settings", "preferences config", "Ctrl+,"),
    ];

    [Fact]
    public void Evaluate_NullInput_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => CommandPaletteState.Evaluate((CommandPaletteInput)null!));
    }

    [Fact]
    public void Evaluate_NullCommands_Throws()
    {
        Assert.Throws<ArgumentNullException>(() =>
            CommandPaletteState.Evaluate(isOpen: true, isExecuting: false, allCommands: null!, query: ""));
    }

    [Fact]
    public void Closed_HidesAllControlsAndHasNoPrimaryAction()
    {
        var state = CommandPaletteState.Evaluate(new CommandPaletteInput(
            IsOpen: false,
            IsExecuting: false,
            TotalCommandCount: 3,
            MatchCount: 3,
            Query: "water",
            SelectedIndex: 0));

        Assert.Equal(CommandPaletteStatusKind.Closed, state.Kind);
        Assert.Equal("CommandPalette_Status_Closed", state.StatusKey);
        Assert.Equal(CommandPalettePrimaryAction.None, state.PrimaryAction);
        Assert.Equal(0, state.VisibleMatchCount);
        Assert.Equal(-1, state.EffectiveSelectedIndex);
        Assert.False(state.ShowList);
        Assert.False(state.ShowEmptyState);
        Assert.False(state.SearchBox.Visible);
        Assert.False(state.CommandList.Visible);
        Assert.False(state.RunSelectedAction.Visible);
        Assert.False(state.ClearSearchButton.Visible);
        Assert.False(state.NavigateUpAction.Visible);
        Assert.False(state.NavigateDownAction.Visible);
        Assert.False(state.DismissAction.Visible);
    }

    [Fact]
    public void CommandExecuting_DisablesAllControlsWithExecutingReason()
    {
        var state = CommandPaletteState.Evaluate(new CommandPaletteInput(
            IsOpen: true,
            IsExecuting: true,
            TotalCommandCount: 3,
            MatchCount: 3,
            Query: "",
            SelectedIndex: 1));

        Assert.Equal(CommandPaletteStatusKind.CommandExecuting, state.Kind);
        Assert.Equal("CommandPalette_Status_Executing", state.StatusKey);
        Assert.Equal(CommandPalettePrimaryAction.None, state.PrimaryAction);
        Assert.Equal(0, state.VisibleMatchCount);
        Assert.Equal(-1, state.EffectiveSelectedIndex);
        Assert.False(state.ShowList);
        Assert.False(state.ShowEmptyState);
        Assert.True(state.SearchBox.Visible);
        Assert.False(state.SearchBox.Enabled);
        Assert.Equal("CommandPalette_Disabled_Executing", state.SearchBox.DisabledReasonKey);
        Assert.False(state.RunSelectedAction.Enabled);
        Assert.Equal("CommandPalette_Disabled_Executing", state.RunSelectedAction.DisabledReasonKey);
        Assert.False(state.DismissAction.Enabled);
        Assert.Equal("CommandPalette_Disabled_Executing", state.DismissAction.DisabledReasonKey);
    }

    [Fact]
    public void NoCommands_DisablesSearchAndMakesDismissPrimary()
    {
        var state = CommandPaletteState.Evaluate(new CommandPaletteInput(
            IsOpen: true,
            IsExecuting: false,
            TotalCommandCount: 0,
            MatchCount: 0,
            Query: "",
            SelectedIndex: 0));

        Assert.Equal(CommandPaletteStatusKind.NoCommands, state.Kind);
        Assert.Equal("CommandPalette_Status_NoCommands", state.StatusKey);
        Assert.Equal(CommandPalettePrimaryAction.Dismiss, state.PrimaryAction);
        Assert.False(state.ShowList);
        Assert.True(state.ShowEmptyState);
        Assert.True(state.SearchBox.Visible);
        Assert.False(state.SearchBox.Enabled);
        Assert.Equal("CommandPalette_Disabled_NoCommands", state.SearchBox.DisabledReasonKey);
        Assert.False(state.ClearSearchButton.Visible);
        Assert.True(state.DismissAction.Enabled);
        Assert.True(state.DismissAction.IsPrimary);
    }

    [Fact]
    public void NoMatches_WithQuery_MakesClearSearchPrimary()
    {
        var state = CommandPaletteState.Evaluate(new CommandPaletteInput(
            IsOpen: true,
            IsExecuting: false,
            TotalCommandCount: 3,
            MatchCount: 0,
            Query: "zzz",
            SelectedIndex: 0));

        Assert.Equal(CommandPaletteStatusKind.NoMatches, state.Kind);
        Assert.Equal("CommandPalette_Status_NoMatches", state.StatusKey);
        Assert.Equal(CommandPalettePrimaryAction.ClearSearch, state.PrimaryAction);
        Assert.Equal(0, state.VisibleMatchCount);
        Assert.Equal(-1, state.EffectiveSelectedIndex);
        Assert.False(state.ShowList);
        Assert.True(state.ShowEmptyState);
        Assert.True(state.SearchBox.Enabled);
        Assert.True(state.ClearSearchButton.Visible);
        Assert.True(state.ClearSearchButton.Enabled);
        Assert.True(state.ClearSearchButton.IsPrimary);
        Assert.False(state.RunSelectedAction.Enabled);
        Assert.Equal("CommandPalette_Disabled_NoMatches", state.RunSelectedAction.DisabledReasonKey);
        Assert.True(state.DismissAction.Enabled);
        Assert.False(state.DismissAction.IsPrimary);
    }

    [Fact]
    public void NoMatches_WithoutQuery_FallsBackToDismissPrimary()
    {
        var state = CommandPaletteState.Evaluate(new CommandPaletteInput(
            IsOpen: true,
            IsExecuting: false,
            TotalCommandCount: 3,
            MatchCount: 0,
            Query: "   ",
            SelectedIndex: 0));

        Assert.Equal(CommandPaletteStatusKind.NoMatches, state.Kind);
        Assert.Equal(CommandPalettePrimaryAction.Dismiss, state.PrimaryAction);
        Assert.False(state.ClearSearchButton.Visible);
        Assert.True(state.DismissAction.Enabled);
        Assert.True(state.DismissAction.IsPrimary);
    }

    [Fact]
    public void BrowseAll_ShowsListHidesClearSearchAndClampsNavigation()
    {
        var first = CommandPaletteState.Evaluate(new CommandPaletteInput(
            IsOpen: true,
            IsExecuting: false,
            TotalCommandCount: 3,
            MatchCount: 3,
            Query: "",
            SelectedIndex: 0));

        Assert.Equal(CommandPaletteStatusKind.BrowseAll, first.Kind);
        Assert.Equal("CommandPalette_Status_BrowseAll", first.StatusKey);
        Assert.Equal(CommandPalettePrimaryAction.RunSelected, first.PrimaryAction);
        Assert.Equal(3, first.VisibleMatchCount);
        Assert.Equal(0, first.EffectiveSelectedIndex);
        Assert.True(first.ShowList);
        Assert.False(first.ShowEmptyState);
        Assert.True(first.RunSelectedAction.Enabled);
        Assert.True(first.RunSelectedAction.IsPrimary);
        Assert.False(first.ClearSearchButton.Visible);
        Assert.False(first.NavigateUpAction.Enabled);
        Assert.Equal("CommandPalette_Disabled_AtFirstItem", first.NavigateUpAction.DisabledReasonKey);
        Assert.True(first.NavigateDownAction.Enabled);

        var middle = CommandPaletteState.Evaluate(new CommandPaletteInput(true, false, 3, 3, "", 1));
        Assert.True(middle.NavigateUpAction.Enabled);
        Assert.True(middle.NavigateDownAction.Enabled);

        var last = CommandPaletteState.Evaluate(new CommandPaletteInput(true, false, 3, 3, "", 2));
        Assert.True(last.NavigateUpAction.Enabled);
        Assert.False(last.NavigateDownAction.Enabled);
        Assert.Equal("CommandPalette_Disabled_AtLastItem", last.NavigateDownAction.DisabledReasonKey);
    }

    [Fact]
    public void FilteredResults_ShowsClearSearchAsSecondaryAndRunSelectedAsPrimary()
    {
        var state = CommandPaletteState.Evaluate(new CommandPaletteInput(
            IsOpen: true,
            IsExecuting: false,
            TotalCommandCount: 3,
            MatchCount: 1,
            Query: "water",
            SelectedIndex: 5));

        Assert.Equal(CommandPaletteStatusKind.FilteredResults, state.Kind);
        Assert.Equal("CommandPalette_Status_FilteredResults", state.StatusKey);
        Assert.Equal(CommandPalettePrimaryAction.RunSelected, state.PrimaryAction);
        Assert.Equal(1, state.VisibleMatchCount);
        Assert.Equal(0, state.EffectiveSelectedIndex);
        Assert.True(state.ShowList);
        Assert.False(state.ShowEmptyState);
        Assert.True(state.RunSelectedAction.Enabled);
        Assert.True(state.RunSelectedAction.IsPrimary);
        Assert.True(state.ClearSearchButton.Visible);
        Assert.True(state.ClearSearchButton.Enabled);
        Assert.False(state.ClearSearchButton.IsPrimary);
        Assert.False(state.NavigateUpAction.Enabled);
        Assert.False(state.NavigateDownAction.Enabled);
    }

    [Fact]
    public void Evaluate_ClampsNegativeAndOverflowCountsAndSelection()
    {
        var negativeTotal = CommandPaletteState.Evaluate(new CommandPaletteInput(true, false, -5, -2, "", -10));
        Assert.Equal(CommandPaletteStatusKind.NoCommands, negativeTotal.Kind);
        Assert.Equal(0, negativeTotal.VisibleMatchCount);
        Assert.Equal(-1, negativeTotal.EffectiveSelectedIndex);

        var overflowMatches = CommandPaletteState.Evaluate(new CommandPaletteInput(true, false, 2, 10, "", -3));
        Assert.Equal(CommandPaletteStatusKind.BrowseAll, overflowMatches.Kind);
        Assert.Equal(2, overflowMatches.VisibleMatchCount);
        Assert.Equal(0, overflowMatches.EffectiveSelectedIndex);
    }

    [Fact]
    public void EvaluateWithCommands_FiltersAndProducesExpectedStates()
    {
        var all = CommandPaletteState.Evaluate(true, false, SampleCommands, "");
        Assert.Equal(CommandPaletteStatusKind.BrowseAll, all.Kind);
        Assert.Equal(3, all.VisibleMatchCount);

        var filtered = CommandPaletteState.Evaluate(true, false, SampleCommands, "hydrate");
        Assert.Equal(CommandPaletteStatusKind.FilteredResults, filtered.Kind);
        Assert.Equal(1, filtered.VisibleMatchCount);

        var none = CommandPaletteState.Evaluate(true, false, SampleCommands, "nonexistent");
        Assert.Equal(CommandPaletteStatusKind.NoMatches, none.Kind);
        Assert.Equal(0, none.VisibleMatchCount);
    }

    [Fact]
    public void EveryStatusKindHasUniqueStatusKey()
    {
        var states = new[]
        {
            CommandPaletteState.Evaluate(new CommandPaletteInput(false, false, 3, 3, "", 0)),
            CommandPaletteState.Evaluate(new CommandPaletteInput(true, true, 3, 3, "", 0)),
            CommandPaletteState.Evaluate(new CommandPaletteInput(true, false, 0, 0, "", 0)),
            CommandPaletteState.Evaluate(new CommandPaletteInput(true, false, 3, 0, "x", 0)),
            CommandPaletteState.Evaluate(new CommandPaletteInput(true, false, 3, 3, "", 0)),
            CommandPaletteState.Evaluate(new CommandPaletteInput(true, false, 3, 1, "w", 0)),
        };

        var kinds = states.Select(s => s.Kind).ToHashSet();
        var keys = states.Select(s => s.StatusKey).ToHashSet();

        Assert.Equal(Enum.GetValues<CommandPaletteStatusKind>().Length, kinds.Count);
        Assert.Equal(kinds.Count, keys.Count);
        Assert.All(keys, k => Assert.False(string.IsNullOrWhiteSpace(k)));
    }
}
