namespace DeskPal.Core;

public enum CustomisePanelKind
{
    ProUnlocked,
    LockedPreviewingUnsaved,
    LockedSavedWaitingForPro,
    LockedDefault,
}

public enum CustomisePanelPrimaryAction
{
    None,
    KeepLook,
    SeePro,
}

public readonly record struct CustomisePanelControlState(
    bool Visible,
    bool Enabled,
    bool IsPrimary,
    string? DisabledReasonKey)
{
    public static readonly CustomisePanelControlState Hidden = new(false, false, false, null);

    public static CustomisePanelControlState Active(bool isPrimary = false) =>
        new(true, true, isPrimary, null);

    public static CustomisePanelControlState Disabled(string reasonKey, bool visible = true) =>
        new(visible, false, false, reasonKey);
}

public sealed record CustomisePanelInput(
    bool IsProUnlocked,
    CharacterLook SavedLook,
    CharacterLook PreviewLook);

public sealed record CustomisePanelState(
    CustomisePanelKind Kind,
    string StatusKey,
    bool ShowStatusLine,
    bool SavesImmediately,
    CustomisePanelPrimaryAction PrimaryAction,
    CustomisePanelControlState KeepButton,
    CustomisePanelControlState SeeProButton)
{
    public static CustomisePanelState Evaluate(CustomisePanelInput input)
    {
        if (input.IsProUnlocked)
        {
            return new CustomisePanelState(
                Kind: CustomisePanelKind.ProUnlocked,
                StatusKey: "Custom_Status_Unlocked",
                ShowStatusLine: true,
                SavesImmediately: true,
                PrimaryAction: CustomisePanelPrimaryAction.None,
                KeepButton: CustomisePanelControlState.Hidden,
                SeeProButton: CustomisePanelControlState.Hidden);
        }

        // Compare only the Pro-gated parts of the look (colour, hat, pot); Character is free.
        var previewMatchesSaved =
            input.PreviewLook.Colour == input.SavedLook.Colour &&
            input.PreviewLook.Hat == input.SavedLook.Hat &&
            input.PreviewLook.Pot == input.SavedLook.Pot;

        if (!previewMatchesSaved)
        {
            return new CustomisePanelState(
                Kind: CustomisePanelKind.LockedPreviewingUnsaved,
                StatusKey: "Custom_Status_PreviewUnsaved",
                ShowStatusLine: true,
                SavesImmediately: false,
                PrimaryAction: CustomisePanelPrimaryAction.KeepLook,
                KeepButton: CustomisePanelControlState.Active(isPrimary: true),
                SeeProButton: CustomisePanelControlState.Hidden);
        }

        if (!input.SavedLook.IsDefault)
        {
            return new CustomisePanelState(
                Kind: CustomisePanelKind.LockedSavedWaitingForPro,
                StatusKey: "Custom_SavedForPro",
                ShowStatusLine: true,
                SavesImmediately: false,
                PrimaryAction: CustomisePanelPrimaryAction.SeePro,
                KeepButton: CustomisePanelControlState.Hidden,
                SeeProButton: CustomisePanelControlState.Active(isPrimary: true));
        }

        return new CustomisePanelState(
            Kind: CustomisePanelKind.LockedDefault,
            StatusKey: "Custom_Locked",
            ShowStatusLine: true,
            SavesImmediately: false,
            PrimaryAction: CustomisePanelPrimaryAction.SeePro,
            KeepButton: CustomisePanelControlState.Hidden,
            SeeProButton: CustomisePanelControlState.Active(isPrimary: true));
    }
}
