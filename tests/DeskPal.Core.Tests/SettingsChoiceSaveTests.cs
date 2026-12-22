using Xunit;

namespace DeskPal.Core.Tests;

// A visit to Settings must never save: a list reports its first selection late, after the load guard is lifted, and a
// choice that is turned off shows what actually happens rather than what is saved.
public sealed class SettingsChoiceSaveTests
{
    [Fact]
    public void LateFirstSelection_EqualToSaved_DoesNotSave() =>
        Assert.False(SettingsChoiceSave.ShouldSave(selectedIndex: 1, savedIndex: 1, choiceAvailable: true, loading: false));

    [Fact]
    public void UnavailableChoice_ShowingCardOverSavedNotification_DoesNotSave() =>
        Assert.False(SettingsChoiceSave.ShouldSave(selectedIndex: 0, savedIndex: 1, choiceAvailable: false, loading: false));

    [Fact]
    public void WhileLoading_DoesNotSave() =>
        Assert.False(SettingsChoiceSave.ShouldSave(selectedIndex: 0, savedIndex: 1, choiceAvailable: true, loading: true));

    [Fact]
    public void NoSelection_DoesNotSave() =>
        Assert.False(SettingsChoiceSave.ShouldSave(selectedIndex: -1, savedIndex: 1, choiceAvailable: true, loading: false));

    [Fact]
    public void UserPicksAnotherAvailableOption_Saves() =>
        Assert.True(SettingsChoiceSave.ShouldSave(selectedIndex: 0, savedIndex: 1, choiceAvailable: true, loading: false));
}
