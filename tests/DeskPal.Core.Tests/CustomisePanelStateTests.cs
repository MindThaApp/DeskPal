using System.Xml.Linq;
using DeskPal.Core;

namespace DeskPal.Core.Tests;

public class CustomisePanelStateTests
{
    private static readonly CharacterLook MintBeanie = new(BloopColour.Mint, BloopHat.Beanie, PotStyle.SkyGlaze);
    private static readonly CharacterLook PeachParty = new(BloopColour.Peach, BloopHat.PartyHat, PotStyle.Cream);

    [Fact]
    public void ProUnlocked_SavesImmediately_AndHidesUpgradeButtons()
    {
        var state = CustomisePanelState.Evaluate(new CustomisePanelInput(
            IsProUnlocked: true,
            SavedLook: CharacterLook.Default,
            PreviewLook: MintBeanie));

        Assert.Equal(CustomisePanelKind.ProUnlocked, state.Kind);
        Assert.Equal("Custom_Status_Unlocked", state.StatusKey);
        Assert.True(state.ShowStatusLine);
        Assert.True(state.SavesImmediately);
        Assert.Equal(CustomisePanelPrimaryAction.None, state.PrimaryAction);
        Assert.False(state.KeepButton.Visible);
        Assert.False(state.SeeProButton.Visible);
    }

    [Fact]
    public void LockedDefault_ShowsSeeProAsPrimaryAction()
    {
        var state = CustomisePanelState.Evaluate(new CustomisePanelInput(
            IsProUnlocked: false,
            SavedLook: CharacterLook.Default,
            PreviewLook: CharacterLook.Default));

        Assert.Equal(CustomisePanelKind.LockedDefault, state.Kind);
        Assert.Equal("Custom_Locked", state.StatusKey);
        Assert.True(state.ShowStatusLine);
        Assert.False(state.SavesImmediately);
        Assert.Equal(CustomisePanelPrimaryAction.SeePro, state.PrimaryAction);
        Assert.False(state.KeepButton.Visible);
        Assert.True(state.SeeProButton.Visible);
        Assert.True(state.SeeProButton.Enabled);
        Assert.True(state.SeeProButton.IsPrimary);
    }

    [Fact]
    public void LockedSavedWaitingForPro_ShowsSavedStatusAndSeeProPrimary()
    {
        var state = CustomisePanelState.Evaluate(new CustomisePanelInput(
            IsProUnlocked: false,
            SavedLook: MintBeanie,
            PreviewLook: MintBeanie));

        Assert.Equal(CustomisePanelKind.LockedSavedWaitingForPro, state.Kind);
        Assert.Equal("Custom_SavedForPro", state.StatusKey);
        Assert.True(state.ShowStatusLine);
        Assert.False(state.SavesImmediately);
        Assert.Equal(CustomisePanelPrimaryAction.SeePro, state.PrimaryAction);
        Assert.False(state.KeepButton.Visible);
        Assert.True(state.SeeProButton.Visible);
        Assert.True(state.SeeProButton.Enabled);
        Assert.True(state.SeeProButton.IsPrimary);
    }

    [Fact]
    public void LockedPreviewingUnsaved_ShowsKeepLookAsPrimaryAction()
    {
        var state = CustomisePanelState.Evaluate(new CustomisePanelInput(
            IsProUnlocked: false,
            SavedLook: MintBeanie,
            PreviewLook: PeachParty));

        Assert.Equal(CustomisePanelKind.LockedPreviewingUnsaved, state.Kind);
        Assert.Equal("Custom_Status_PreviewUnsaved", state.StatusKey);
        Assert.True(state.ShowStatusLine);
        Assert.False(state.SavesImmediately);
        Assert.Equal(CustomisePanelPrimaryAction.KeepLook, state.PrimaryAction);
        Assert.True(state.KeepButton.Visible);
        Assert.True(state.KeepButton.Enabled);
        Assert.True(state.KeepButton.IsPrimary);
        Assert.False(state.SeeProButton.Visible);
    }

    [Fact]
    public void Locked_CharacterDifferenceAlone_DoesNotTriggerUnsavedPreview()
    {
        var saved = CharacterLook.Default with { Character = PalCharacter.Bloop };
        var preview = CharacterLook.Default with { Character = PalCharacter.Pip };

        var state = CustomisePanelState.Evaluate(new CustomisePanelInput(
            IsProUnlocked: false,
            SavedLook: saved,
            PreviewLook: preview));

        Assert.Equal(CustomisePanelKind.LockedDefault, state.Kind);
        Assert.False(state.KeepButton.Visible);
        Assert.True(state.SeeProButton.Visible);
    }

    [Fact]
    public void EveryState_HasDistinctStatusKey_AndAtMostOnePrimaryControl()
    {
        var states = new[]
        {
            CustomisePanelState.Evaluate(new CustomisePanelInput(true, CharacterLook.Default, CharacterLook.Default)),
            CustomisePanelState.Evaluate(new CustomisePanelInput(false, CharacterLook.Default, MintBeanie)),
            CustomisePanelState.Evaluate(new CustomisePanelInput(false, MintBeanie, MintBeanie)),
            CustomisePanelState.Evaluate(new CustomisePanelInput(false, CharacterLook.Default, CharacterLook.Default)),
        };

        Assert.Equal(Enum.GetValues<CustomisePanelKind>().Length, states.Select(s => s.Kind).Distinct().Count());
        Assert.Equal(states.Length, states.Select(s => s.StatusKey).Distinct(StringComparer.Ordinal).Count());

        foreach (var state in states)
        {
            Assert.False(string.IsNullOrWhiteSpace(state.StatusKey));
            var controls = new[] { state.KeepButton, state.SeeProButton };
            Assert.True(controls.Count(c => c.Visible && c.IsPrimary) <= 1, $"{state.Kind} has multiple primary controls");
            foreach (var c in controls)
            {
                if (c.Visible && !c.Enabled)
                    Assert.False(string.IsNullOrWhiteSpace(c.DisabledReasonKey));
            }
        }
    }

    [Fact]
    public void AllStatusKeys_ExistInEnglishResources()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "DeskPal.sln"))) dir = dir.Parent;
        Assert.NotNull(dir);

        var reswPath = Path.Combine(dir!.FullName, "src", "DeskPal", "Strings", "en-US", "Resources.resw");
        var keys = XDocument.Load(reswPath).Root!.Elements("data")
            .ToDictionary(d => (string)d.Attribute("name")!, d => (string?)d.Element("value") ?? "");

        var expected = new[]
        {
            "Custom_Status_Unlocked",
            "Custom_Status_PreviewUnsaved",
            "Custom_SavedForPro",
            "Custom_Locked",
        };

        foreach (var key in expected)
        {
            Assert.True(keys.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value), $"Missing key {key}");
        }
    }
}
