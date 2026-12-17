namespace DeskPal.Core;

public enum TourWindowStatusKind
{
    Closed,
    Quitting,
    NoSteps,
    FirstStep,
    MiddleStep,
    FinalStep,
    Completed,
    Skipped,
}

public enum TourWindowPrimaryAction
{
    None,
    Next,
    Finish,
}

public readonly record struct TourWindowControlState(
    bool Visible,
    bool Enabled,
    bool IsPrimary,
    string? LabelKey,
    string? DisabledReasonKey)
{
    public static readonly TourWindowControlState Hidden = new(false, false, false, null, null);

    public static TourWindowControlState Active(string labelKey, bool isPrimary = false) =>
        new(true, true, isPrimary, labelKey, null);

    public static TourWindowControlState Disabled(string reasonKey, string labelKey, bool visible = true) =>
        new(visible, false, false, labelKey, reasonKey);
}

public sealed record TourWindowInput(
    bool IsOpen,
    bool IsQuitting,
    bool HasEnded,
    bool WasSkipped,
    int StepCount,
    int StepIndex,
    TourStep? CurrentStep,
    bool HasNavigator = true)
{
    public static TourWindowInput FromFlow(
        TourFlow flow,
        bool isOpen = true,
        bool isQuitting = false,
        bool hasNavigator = true)
    {
        ArgumentNullException.ThrowIfNull(flow);

        return new TourWindowInput(
            IsOpen: isOpen,
            IsQuitting: isQuitting,
            HasEnded: flow.Ended,
            WasSkipped: flow.Skipped,
            StepCount: flow.Count,
            StepIndex: flow.Index,
            CurrentStep: flow.Current,
            HasNavigator: hasNavigator);
    }
}

public sealed record TourWindowState(
    TourWindowStatusKind Kind,
    string StatusKey,
    TourWindowPrimaryAction PrimaryAction,
    bool IsVisible,
    int StepNumber,
    int StepCount,
    string? StepId,
    string? TitleKey,
    string? BodyKey,
    string? Glyph,
    string? NextIconGlyph,
    bool ShowProgressDots,
    bool EnterActivatesPrimary,
    bool EscapeSkips,
    string? NavigationPage,
    string? NavigationSectionKey,
    TourWindowControlState BackButton,
    TourWindowControlState ShowMeButton,
    TourWindowControlState PrimaryButton,
    TourWindowControlState SkipButton)
{
    public const string BackLabelKey = "Tour_Back";
    public const string ShowMeLabelKey = "Tour_ShowMe";
    public const string SkipLabelKey = "Tour_Skip";
    public const string NextLabelKey = "Tour_Next";
    public const string DoneLabelKey = "Tour_Done";
    public const string ShowMeNoNavigatorReasonKey = "TourWindow_ShowMe_NoNavigator";

    public const string NextGlyph = "\uE72A";
    public const string DoneGlyph = "\uE73E";

    public static TourWindowState Evaluate(TourWindowInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        if (input.IsQuitting)
        {
            return Inactive(TourWindowStatusKind.Quitting, "TourWindow_Status_Quitting");
        }

        if (!input.IsOpen)
        {
            return Inactive(TourWindowStatusKind.Closed, "TourWindow_Status_Closed");
        }

        if (input.HasEnded)
        {
            return input.WasSkipped
                ? Inactive(TourWindowStatusKind.Skipped, "TourWindow_Status_Skipped")
                : Inactive(TourWindowStatusKind.Completed, "TourWindow_Status_Completed");
        }

        if (input.StepCount <= 0 || input.CurrentStep is null)
        {
            return new TourWindowState(
                Kind: TourWindowStatusKind.NoSteps,
                StatusKey: "TourWindow_Status_NoSteps",
                PrimaryAction: TourWindowPrimaryAction.None,
                IsVisible: true,
                StepNumber: 0,
                StepCount: 0,
                StepId: null,
                TitleKey: null,
                BodyKey: null,
                Glyph: null,
                NextIconGlyph: null,
                ShowProgressDots: false,
                EnterActivatesPrimary: false,
                EscapeSkips: true,
                NavigationPage: null,
                NavigationSectionKey: null,
                BackButton: TourWindowControlState.Hidden,
                ShowMeButton: TourWindowControlState.Hidden,
                PrimaryButton: TourWindowControlState.Hidden,
                SkipButton: TourWindowControlState.Active(SkipLabelKey));
        }

        var step = input.CurrentStep;
        var index = Math.Clamp(input.StepIndex, 0, input.StepCount - 1);
        var isFirst = index == 0;
        var isLast = index == input.StepCount - 1;

        var kind = isLast
            ? TourWindowStatusKind.FinalStep
            : isFirst
                ? TourWindowStatusKind.FirstStep
                : TourWindowStatusKind.MiddleStep;

        var statusKey = kind switch
        {
            TourWindowStatusKind.FirstStep => "TourWindow_Status_FirstStep",
            TourWindowStatusKind.MiddleStep => "TourWindow_Status_MiddleStep",
            TourWindowStatusKind.FinalStep => "TourWindow_Status_FinalStep",
            _ => "TourWindow_Status_MiddleStep",
        };

        var primaryAction = isLast
            ? TourWindowPrimaryAction.Finish
            : TourWindowPrimaryAction.Next;

        var primaryLabelKey = isLast ? DoneLabelKey : NextLabelKey;
        var nextIconGlyph = isLast ? DoneGlyph : NextGlyph;

        var backButton = isFirst
            ? TourWindowControlState.Hidden
            : TourWindowControlState.Active(BackLabelKey);

        var hasPage = !string.IsNullOrWhiteSpace(step.Page);
        var showMeButton = !hasPage
            ? TourWindowControlState.Hidden
            : input.HasNavigator
                ? TourWindowControlState.Active(ShowMeLabelKey)
                : TourWindowControlState.Disabled(ShowMeNoNavigatorReasonKey, ShowMeLabelKey);

        var navigationPage = hasPage && input.HasNavigator ? step.Page!.Trim() : null;
        var navigationSectionKey = hasPage && input.HasNavigator && !string.IsNullOrWhiteSpace(step.SectionKey)
            ? step.SectionKey.Trim()
            : null;

        return new TourWindowState(
            Kind: kind,
            StatusKey: statusKey,
            PrimaryAction: primaryAction,
            IsVisible: true,
            StepNumber: index + 1,
            StepCount: input.StepCount,
            StepId: step.Id,
            TitleKey: "Tour_" + step.Id + "_Title",
            BodyKey: "Tour_" + step.Id + "_Body",
            Glyph: step.Glyph,
            NextIconGlyph: nextIconGlyph,
            ShowProgressDots: input.StepCount > 1,
            EnterActivatesPrimary: true,
            EscapeSkips: true,
            NavigationPage: navigationPage,
            NavigationSectionKey: navigationSectionKey,
            BackButton: backButton,
            ShowMeButton: showMeButton,
            PrimaryButton: TourWindowControlState.Active(primaryLabelKey, isPrimary: true),
            SkipButton: TourWindowControlState.Active(SkipLabelKey));
    }

    private static TourWindowState Inactive(TourWindowStatusKind kind, string statusKey) =>
        new(
            Kind: kind,
            StatusKey: statusKey,
            PrimaryAction: TourWindowPrimaryAction.None,
            IsVisible: false,
            StepNumber: 0,
            StepCount: 0,
            StepId: null,
            TitleKey: null,
            BodyKey: null,
            Glyph: null,
            NextIconGlyph: null,
            ShowProgressDots: false,
            EnterActivatesPrimary: false,
            EscapeSkips: false,
            NavigationPage: null,
            NavigationSectionKey: null,
            BackButton: TourWindowControlState.Hidden,
            ShowMeButton: TourWindowControlState.Hidden,
            PrimaryButton: TourWindowControlState.Hidden,
            SkipButton: TourWindowControlState.Hidden);
}
