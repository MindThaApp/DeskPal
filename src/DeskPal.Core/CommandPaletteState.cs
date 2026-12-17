namespace DeskPal.Core;

public enum CommandPaletteStatusKind
{
    Closed,
    CommandExecuting,
    NoCommands,
    NoMatches,
    BrowseAll,
    FilteredResults,
}

public enum CommandPalettePrimaryAction
{
    None,
    RunSelected,
    ClearSearch,
    Dismiss,
}

public readonly record struct CommandPaletteControlState(
    bool Visible,
    bool Enabled,
    bool IsPrimary,
    string? LabelKey,
    string? DisabledReasonKey)
{
    public static readonly CommandPaletteControlState Hidden = new(false, false, false, null, null);

    public static CommandPaletteControlState Active(string? labelKey = null, bool isPrimary = false) =>
        new(true, true, isPrimary, labelKey, null);

    public static CommandPaletteControlState Disabled(string reasonKey, string? labelKey = null, bool visible = true) =>
        new(visible, false, false, labelKey, reasonKey);
}

public sealed record CommandPaletteInput(
    bool IsOpen,
    bool IsExecuting,
    int TotalCommandCount,
    int MatchCount,
    string? Query,
    int SelectedIndex);

public sealed record CommandPaletteState(
    CommandPaletteStatusKind Kind,
    string StatusKey,
    CommandPalettePrimaryAction PrimaryAction,
    int VisibleMatchCount,
    int EffectiveSelectedIndex,
    bool ShowList,
    bool ShowEmptyState,
    CommandPaletteControlState SearchBox,
    CommandPaletteControlState CommandList,
    CommandPaletteControlState RunSelectedAction,
    CommandPaletteControlState ClearSearchButton,
    CommandPaletteControlState NavigateUpAction,
    CommandPaletteControlState NavigateDownAction,
    CommandPaletteControlState DismissAction)
{
    public static CommandPaletteState Evaluate(CommandPaletteInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        var total = Math.Max(0, input.TotalCommandCount);
        var matches = Math.Clamp(input.MatchCount, 0, total);
        var hasQuery = !string.IsNullOrWhiteSpace(input.Query);

        if (!input.IsOpen)
        {
            return new CommandPaletteState(
                Kind: CommandPaletteStatusKind.Closed,
                StatusKey: "CommandPalette_Status_Closed",
                PrimaryAction: CommandPalettePrimaryAction.None,
                VisibleMatchCount: 0,
                EffectiveSelectedIndex: -1,
                ShowList: false,
                ShowEmptyState: false,
                SearchBox: CommandPaletteControlState.Hidden,
                CommandList: CommandPaletteControlState.Hidden,
                RunSelectedAction: CommandPaletteControlState.Hidden,
                ClearSearchButton: CommandPaletteControlState.Hidden,
                NavigateUpAction: CommandPaletteControlState.Hidden,
                NavigateDownAction: CommandPaletteControlState.Hidden,
                DismissAction: CommandPaletteControlState.Hidden);
        }

        if (input.IsExecuting)
        {
            return new CommandPaletteState(
                Kind: CommandPaletteStatusKind.CommandExecuting,
                StatusKey: "CommandPalette_Status_Executing",
                PrimaryAction: CommandPalettePrimaryAction.None,
                VisibleMatchCount: 0,
                EffectiveSelectedIndex: -1,
                ShowList: false,
                ShowEmptyState: false,
                SearchBox: CommandPaletteControlState.Disabled("CommandPalette_Disabled_Executing", "Palette_Search"),
                CommandList: CommandPaletteControlState.Disabled("CommandPalette_Disabled_Executing", "Palette_ListName", visible: false),
                RunSelectedAction: CommandPaletteControlState.Disabled("CommandPalette_Disabled_Executing", "CommandPalette_Run", visible: false),
                ClearSearchButton: CommandPaletteControlState.Disabled("CommandPalette_Disabled_Executing", "Common_ClearSearch", visible: false),
                NavigateUpAction: CommandPaletteControlState.Disabled("CommandPalette_Disabled_Executing", visible: false),
                NavigateDownAction: CommandPaletteControlState.Disabled("CommandPalette_Disabled_Executing", visible: false),
                DismissAction: CommandPaletteControlState.Disabled("CommandPalette_Disabled_Executing", "Common_Close", visible: false));
        }

        if (total == 0)
        {
            return new CommandPaletteState(
                Kind: CommandPaletteStatusKind.NoCommands,
                StatusKey: "CommandPalette_Status_NoCommands",
                PrimaryAction: CommandPalettePrimaryAction.Dismiss,
                VisibleMatchCount: 0,
                EffectiveSelectedIndex: -1,
                ShowList: false,
                ShowEmptyState: true,
                SearchBox: CommandPaletteControlState.Disabled("CommandPalette_Disabled_NoCommands", "Palette_Search"),
                CommandList: CommandPaletteControlState.Hidden,
                RunSelectedAction: CommandPaletteControlState.Disabled("CommandPalette_Disabled_NoCommands", "CommandPalette_Run", visible: false),
                ClearSearchButton: CommandPaletteControlState.Hidden,
                NavigateUpAction: CommandPaletteControlState.Disabled("CommandPalette_Disabled_NoCommands", visible: false),
                NavigateDownAction: CommandPaletteControlState.Disabled("CommandPalette_Disabled_NoCommands", visible: false),
                DismissAction: CommandPaletteControlState.Active("Common_Close", isPrimary: true));
        }

        if (matches == 0)
        {
            return new CommandPaletteState(
                Kind: CommandPaletteStatusKind.NoMatches,
                StatusKey: "CommandPalette_Status_NoMatches",
                PrimaryAction: hasQuery ? CommandPalettePrimaryAction.ClearSearch : CommandPalettePrimaryAction.Dismiss,
                VisibleMatchCount: 0,
                EffectiveSelectedIndex: -1,
                ShowList: false,
                ShowEmptyState: true,
                SearchBox: CommandPaletteControlState.Active("Palette_Search"),
                CommandList: CommandPaletteControlState.Hidden,
                RunSelectedAction: CommandPaletteControlState.Disabled("CommandPalette_Disabled_NoMatches", "CommandPalette_Run", visible: false),
                ClearSearchButton: hasQuery
                    ? CommandPaletteControlState.Active("Common_ClearSearch", isPrimary: true)
                    : CommandPaletteControlState.Hidden,
                NavigateUpAction: CommandPaletteControlState.Disabled("CommandPalette_Disabled_NoMatches", visible: false),
                NavigateDownAction: CommandPaletteControlState.Disabled("CommandPalette_Disabled_NoMatches", visible: false),
                DismissAction: CommandPaletteControlState.Active("Common_Close", isPrimary: !hasQuery));
        }

        var selectedIndex = Math.Clamp(input.SelectedIndex, 0, matches - 1);
        var canMoveUp = selectedIndex > 0;
        var canMoveDown = selectedIndex < matches - 1;
        var kind = hasQuery ? CommandPaletteStatusKind.FilteredResults : CommandPaletteStatusKind.BrowseAll;
        var statusKey = hasQuery ? "CommandPalette_Status_FilteredResults" : "CommandPalette_Status_BrowseAll";

        return new CommandPaletteState(
            Kind: kind,
            StatusKey: statusKey,
            PrimaryAction: CommandPalettePrimaryAction.RunSelected,
            VisibleMatchCount: matches,
            EffectiveSelectedIndex: selectedIndex,
            ShowList: true,
            ShowEmptyState: false,
            SearchBox: CommandPaletteControlState.Active("Palette_Search"),
            CommandList: CommandPaletteControlState.Active("Palette_ListName"),
            RunSelectedAction: CommandPaletteControlState.Active("CommandPalette_Run", isPrimary: true),
            ClearSearchButton: hasQuery
                ? CommandPaletteControlState.Active("Common_ClearSearch")
                : CommandPaletteControlState.Hidden,
            NavigateUpAction: canMoveUp
                ? CommandPaletteControlState.Active()
                : CommandPaletteControlState.Disabled("CommandPalette_Disabled_AtFirstItem"),
            NavigateDownAction: canMoveDown
                ? CommandPaletteControlState.Active()
                : CommandPaletteControlState.Disabled("CommandPalette_Disabled_AtLastItem"),
            DismissAction: CommandPaletteControlState.Active("Common_Close"));
    }

    public static CommandPaletteState Evaluate(
        bool isOpen,
        bool isExecuting,
        IReadOnlyList<PaletteCommand> allCommands,
        string? query,
        int selectedIndex = 0)
    {
        ArgumentNullException.ThrowIfNull(allCommands);

        var filtered = CommandPalette.Filter(allCommands, query);
        return Evaluate(new CommandPaletteInput(
            IsOpen: isOpen,
            IsExecuting: isExecuting,
            TotalCommandCount: allCommands.Count,
            MatchCount: filtered.Count,
            Query: query,
            SelectedIndex: selectedIndex));
    }
}
