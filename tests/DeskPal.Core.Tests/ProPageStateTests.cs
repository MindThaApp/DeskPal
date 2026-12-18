using DeskPal.Core;

namespace DeskPal.Core.Tests;

public class ProPageStateTests
{
    private static ProPageInput Input(
        bool hasLicence = true,
        ProState? licenceState = null,
        bool isPackaged = true,
        bool isWorking = false,
        bool summaryDue = false,
        bool summaryDismissed = false) =>
        new(hasLicence, licenceState ?? ProState.Free, isPackaged, isWorking, summaryDue, summaryDismissed);

    [Fact]
    public void LicenceUnavailable_HidesAllActionsAndExplainsCause()
    {
        var state = ProPageState.Evaluate(Input(hasLicence: false));

        Assert.Equal(ProPageKind.LicenceUnavailable, state.Kind);
        Assert.Equal("Pro_Status_Unavailable", state.StatusKey);
        Assert.True(state.ShowStatusLine);
        Assert.False(state.ShowSummary);
        Assert.False(state.ShowBusy);
        Assert.Equal(ProPagePrimaryAction.None, state.PrimaryAction);
        Assert.False(state.TryButton.Visible);
        Assert.False(state.BuyButton.Visible);
        Assert.False(state.RestoreButton.Visible);
        Assert.False(state.OpenStoreButton.Visible);
    }

    [Fact]
    public void Owned_HidesPurchaseAndTrialActions()
    {
        var state = ProPageState.Evaluate(Input(licenceState: new ProState(ProTier.Owned, 0, true)));

        Assert.Equal(ProPageKind.Owned, state.Kind);
        Assert.Equal("Pro_Status_Owned", state.StatusKey);
        Assert.Equal(ProPagePrimaryAction.None, state.PrimaryAction);
        Assert.False(state.TryButton.Visible);
        Assert.False(state.BuyButton.Visible);
        Assert.False(state.RestoreButton.Visible);
        Assert.False(state.OpenStoreButton.Visible);
    }

    [Fact]
    public void Working_Packaged_DisablesVisibleActionsWithReasonAndShowsBusy()
    {
        var state = ProPageState.Evaluate(Input(isWorking: true, isPackaged: true));

        Assert.Equal(ProPageKind.Working, state.Kind);
        Assert.Equal("Pro_Status_Working", state.StatusKey);
        Assert.True(state.ShowBusy);
        Assert.Equal(ProPagePrimaryAction.None, state.PrimaryAction);
        Assert.True(state.TryButton.Visible);
        Assert.False(state.TryButton.Enabled);
        Assert.Equal("Pro_Tip_Working", state.TryButton.DisabledReasonKey);
        Assert.True(state.BuyButton.Visible);
        Assert.False(state.BuyButton.Enabled);
        Assert.Equal("Pro_Tip_Working", state.BuyButton.DisabledReasonKey);
        Assert.True(state.RestoreButton.Visible);
        Assert.False(state.RestoreButton.Enabled);
        Assert.Equal("Pro_Tip_Working", state.RestoreButton.DisabledReasonKey);
        Assert.False(state.OpenStoreButton.Visible);
    }

    [Fact]
    public void Working_Unpackaged_DisablesOpenStoreWithReason()
    {
        var state = ProPageState.Evaluate(Input(isWorking: true, isPackaged: false, licenceState: new ProState(ProTier.Free, 0, true)));

        Assert.Equal(ProPageKind.Working, state.Kind);
        Assert.True(state.ShowBusy);
        Assert.False(state.TryButton.Visible);
        Assert.False(state.BuyButton.Visible);
        Assert.False(state.RestoreButton.Visible);
        Assert.True(state.OpenStoreButton.Visible);
        Assert.False(state.OpenStoreButton.Enabled);
        Assert.Equal("Pro_Tip_Working", state.OpenStoreButton.DisabledReasonKey);
    }

    [Fact]
    public void Unpackaged_FreeWithTrial_HidesInAppStoreActionsAndPromotesOpenStore()
    {
        var state = ProPageState.Evaluate(Input(isPackaged: false, licenceState: ProState.Free));

        Assert.Equal(ProPageKind.StoreRequired, state.Kind);
        Assert.Equal("Pro_Msg_NoStore", state.StatusKey);
        Assert.Equal(ProPagePrimaryAction.OpenStore, state.PrimaryAction);
        Assert.True(state.OpenStoreButton.Visible);
        Assert.True(state.OpenStoreButton.Enabled);
        Assert.True(state.OpenStoreButton.IsPrimary);
        Assert.True(state.TryButton.Visible);
        Assert.True(state.TryButton.Enabled);
        Assert.False(state.TryButton.IsPrimary);
        Assert.False(state.BuyButton.Visible);
        Assert.False(state.RestoreButton.Visible);
    }

    [Fact]
    public void Packaged_FreeTrialAvailable_TryIsPrimaryAndStoreActionsEnabled()
    {
        var state = ProPageState.Evaluate(Input(isPackaged: true, licenceState: ProState.Free));

        Assert.Equal(ProPageKind.FreeTrialAvailable, state.Kind);
        Assert.Equal("Pro_Status_Free", state.StatusKey);
        Assert.Equal(ProPagePrimaryAction.StartTrial, state.PrimaryAction);
        Assert.True(state.TryButton.Visible);
        Assert.True(state.TryButton.Enabled);
        Assert.True(state.TryButton.IsPrimary);
        Assert.True(state.BuyButton.Visible);
        Assert.True(state.BuyButton.Enabled);
        Assert.False(state.BuyButton.IsPrimary);
        Assert.True(state.RestoreButton.Visible);
        Assert.True(state.RestoreButton.Enabled);
        Assert.False(state.OpenStoreButton.Visible);
    }

    [Fact]
    public void Packaged_TrialActive_BuyIsPrimaryAndFormatArgSet()
    {
        var state = ProPageState.Evaluate(Input(isPackaged: true, licenceState: new ProState(ProTier.Trial, 5, true)));

        Assert.Equal(ProPageKind.TrialActive, state.Kind);
        Assert.Equal("Pro_Status_Trial", state.StatusKey);
        Assert.Equal(5, state.StatusFormatArg);
        Assert.Equal(ProPagePrimaryAction.Buy, state.PrimaryAction);
        Assert.False(state.TryButton.Visible);
        Assert.True(state.BuyButton.Visible);
        Assert.True(state.BuyButton.Enabled);
        Assert.True(state.BuyButton.IsPrimary);
        Assert.True(state.RestoreButton.Visible);
        Assert.True(state.RestoreButton.Enabled);
        Assert.False(state.OpenStoreButton.Visible);
    }

    [Fact]
    public void Packaged_TrialLastDay_UsesDedicatedStatusKey()
    {
        var state = ProPageState.Evaluate(Input(isPackaged: true, licenceState: new ProState(ProTier.Trial, 1, true)));

        Assert.Equal(ProPageKind.TrialLastDay, state.Kind);
        Assert.Equal("Pro_Status_TrialLastDay", state.StatusKey);
        Assert.Null(state.StatusFormatArg);
        Assert.Equal(ProPagePrimaryAction.Buy, state.PrimaryAction);
        Assert.True(state.BuyButton.IsPrimary);
    }

    [Fact]
    public void Packaged_TrialEnded_ShowsSummaryUntilDismissed()
    {
        var due = ProPageState.Evaluate(Input(isPackaged: true, licenceState: new ProState(ProTier.Free, 0, true), summaryDue: true, summaryDismissed: false));
        var dismissed = ProPageState.Evaluate(Input(isPackaged: true, licenceState: new ProState(ProTier.Free, 0, true), summaryDue: true, summaryDismissed: true));

        Assert.Equal(ProPageKind.TrialEnded, due.Kind);
        Assert.Equal("Pro_Status_TrialEnded", due.StatusKey);
        Assert.True(due.ShowSummary);
        Assert.False(due.ShowStatusLine);
        Assert.True(due.BuyButton.IsPrimary);

        Assert.Equal(ProPageKind.TrialEnded, dismissed.Kind);
        Assert.False(dismissed.ShowSummary);
        Assert.True(dismissed.ShowStatusLine);
    }

    [Fact]
    public void EveryState_HasDistinctStatusKey_AtMostOnePrimary_AndValidControls()
    {
        var cases = new[]
        {
            Input(hasLicence: false),
            Input(licenceState: new ProState(ProTier.Owned, 0, true)),
            Input(isWorking: true, isPackaged: true),
            Input(isPackaged: false, licenceState: ProState.Free),
            Input(isPackaged: true, licenceState: ProState.Free),
            Input(isPackaged: true, licenceState: new ProState(ProTier.Trial, 4, true)),
            Input(isPackaged: true, licenceState: new ProState(ProTier.Trial, 1, true)),
            Input(isPackaged: true, licenceState: new ProState(ProTier.Free, 0, true)),
        };

        var seenKinds = new HashSet<ProPageKind>();
        var seenStatusKeys = new HashSet<string>();

        foreach (var input in cases)
        {
            var state = ProPageState.Evaluate(input);
            Assert.True(seenKinds.Add(state.Kind), $"Duplicate kind {state.Kind}");
            Assert.True(seenStatusKeys.Add(state.StatusKey), $"Status key {state.StatusKey} reused across states");

            var controls = new[] { state.TryButton, state.BuyButton, state.RestoreButton, state.OpenStoreButton };
            Assert.True(controls.Count(c => c.IsPrimary) <= 1, $"More than one primary button in {state.Kind}");

            foreach (var c in controls)
            {
                if (!c.Visible)
                {
                    Assert.False(c.Enabled);
                    Assert.False(c.IsPrimary);
                }
                else if (!c.Enabled)
                {
                    Assert.False(string.IsNullOrWhiteSpace(c.DisabledReasonKey));
                }
            }
        }
    }
}
