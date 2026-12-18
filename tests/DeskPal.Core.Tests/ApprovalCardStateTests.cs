using DeskPal.Core;

namespace DeskPal.Core.Tests;

public sealed class ApprovalCardStateTests
{
    private static ApprovalCardInput MakeInput(
        bool hasRequest = true,
        bool isQuitting = false,
        bool isAnswered = false,
        bool? decision = null,
        bool systemInterrupted = false,
        string? appName = "Automation Portal",
        string? detail = "Change companion theme") =>
        new(
            HasRequest: hasRequest,
            IsQuitting: isQuitting,
            IsAnswered: isAnswered,
            Decision: decision,
            SystemInterrupted: systemInterrupted,
            AppName: appName,
            Detail: detail);

    [Fact]
    public void Evaluate_ThrowsOnNullInput()
    {
        Assert.Throws<ArgumentNullException>(() => ApprovalCardState.Evaluate(null!));
    }

    [Fact]
    public void Idle_HidesCardAndAllControls()
    {
        var state = ApprovalCardState.Evaluate(MakeInput(hasRequest: false));

        Assert.Equal(ApprovalCardStatusKind.Idle, state.Kind);
        Assert.Equal("ApprovalCard_Status_Idle", state.StatusKey);
        Assert.Equal(ApprovalCardPrimaryAction.None, state.PrimaryAction);
        Assert.False(state.IsVisible);
        Assert.Equal(string.Empty, state.CallerName);
        Assert.False(state.ShowDetail);
        Assert.Equal(string.Empty, state.DetailText);
        Assert.False(state.CanDismissAsDecline);
        Assert.False(state.EscapeDeclines);
        Assert.False(state.EnterActivatesAllow);
        Assert.Null(state.EffectiveDecision);
        Assert.Equal(ApprovalCardControlState.Hidden, state.AllowButton);
        Assert.Equal(ApprovalCardControlState.Hidden, state.NotNowButton);
    }

    [Fact]
    public void Quitting_OverridesActiveRequestAndHidesAllControls()
    {
        var state = ApprovalCardState.Evaluate(MakeInput(hasRequest: true, isQuitting: true));

        Assert.Equal(ApprovalCardStatusKind.Quitting, state.Kind);
        Assert.Equal("ApprovalCard_Status_Quitting", state.StatusKey);
        Assert.Equal(ApprovalCardPrimaryAction.None, state.PrimaryAction);
        Assert.False(state.IsVisible);
        Assert.False(state.ShowDetail);
        Assert.False(state.CanDismissAsDecline);
        Assert.False(state.EscapeDeclines);
        Assert.False(state.EnterActivatesAllow);
        Assert.Null(state.EffectiveDecision);
        Assert.Equal(ApprovalCardControlState.Hidden, state.AllowButton);
        Assert.Equal(ApprovalCardControlState.Hidden, state.NotNowButton);
    }

    [Fact]
    public void AwaitingDecision_ShowsCardWithAllowPrimaryAndNotNowActive()
    {
        var state = ApprovalCardState.Evaluate(MakeInput(appName: "  Automation Portal  ", detail: "  Pause nudges  "));

        Assert.Equal(ApprovalCardStatusKind.AwaitingDecision, state.Kind);
        Assert.Equal("ApprovalCard_Status_AwaitingDecision", state.StatusKey);
        Assert.Equal(ApprovalCardPrimaryAction.Allow, state.PrimaryAction);
        Assert.True(state.IsVisible);
        Assert.Equal("Automation Portal", state.CallerName);
        Assert.True(state.ShowDetail);
        Assert.Equal("Pause nudges", state.DetailText);
        Assert.True(state.CanDismissAsDecline);
        Assert.True(state.EscapeDeclines);
        Assert.False(state.EnterActivatesAllow);
        Assert.Null(state.EffectiveDecision);

        Assert.True(state.AllowButton.Visible);
        Assert.True(state.AllowButton.Enabled);
        Assert.True(state.AllowButton.IsPrimary);
        Assert.Equal(ApprovalCardState.AllowLabelKey, state.AllowButton.LabelKey);
        Assert.Null(state.AllowButton.DisabledReasonKey);

        Assert.True(state.NotNowButton.Visible);
        Assert.True(state.NotNowButton.Enabled);
        Assert.False(state.NotNowButton.IsPrimary);
        Assert.Equal(ApprovalCardState.NotNowLabelKey, state.NotNowButton.LabelKey);
        Assert.Null(state.NotNowButton.DisabledReasonKey);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void AwaitingDecision_HidesDetailWhenBlank(string? detail)
    {
        var state = ApprovalCardState.Evaluate(MakeInput(detail: detail));

        Assert.Equal(ApprovalCardStatusKind.AwaitingDecision, state.Kind);
        Assert.False(state.ShowDetail);
        Assert.Equal(string.Empty, state.DetailText);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void InvalidRequest_DisablesAllowWithReasonAndMakesNotNowPrimary(string? appName)
    {
        var state = ApprovalCardState.Evaluate(MakeInput(appName: appName));

        Assert.Equal(ApprovalCardStatusKind.InvalidRequest, state.Kind);
        Assert.Equal("ApprovalCard_Status_InvalidRequest", state.StatusKey);
        Assert.Equal(ApprovalCardPrimaryAction.Decline, state.PrimaryAction);
        Assert.True(state.IsVisible);
        Assert.Equal(string.Empty, state.CallerName);
        Assert.True(state.CanDismissAsDecline);
        Assert.True(state.EscapeDeclines);
        Assert.False(state.EnterActivatesAllow);
        Assert.Null(state.EffectiveDecision);

        Assert.True(state.AllowButton.Visible);
        Assert.False(state.AllowButton.Enabled);
        Assert.False(state.AllowButton.IsPrimary);
        Assert.Equal(ApprovalCardState.AllowLabelKey, state.AllowButton.LabelKey);
        Assert.Equal("ApprovalCard_Reason_MissingCallerName", state.AllowButton.DisabledReasonKey);

        Assert.True(state.NotNowButton.Visible);
        Assert.True(state.NotNowButton.Enabled);
        Assert.True(state.NotNowButton.IsPrimary);
        Assert.Equal(ApprovalCardState.NotNowLabelKey, state.NotNowButton.LabelKey);
        Assert.Null(state.NotNowButton.DisabledReasonKey);
    }

    [Fact]
    public void SystemInterrupted_AutoDeclinesAndHidesCard()
    {
        var state = ApprovalCardState.Evaluate(MakeInput(systemInterrupted: true));

        Assert.Equal(ApprovalCardStatusKind.SystemInterrupted, state.Kind);
        Assert.Equal("ApprovalCard_Status_SystemInterrupted", state.StatusKey);
        Assert.Equal(ApprovalCardPrimaryAction.None, state.PrimaryAction);
        Assert.False(state.IsVisible);
        Assert.False(state.CanDismissAsDecline);
        Assert.False(state.EscapeDeclines);
        Assert.False(state.EnterActivatesAllow);
        Assert.Equal(false, state.EffectiveDecision);
        Assert.Equal(ApprovalCardControlState.Hidden, state.AllowButton);
        Assert.Equal(ApprovalCardControlState.Hidden, state.NotNowButton);
    }

    [Fact]
    public void Allowed_RecordsTrueDecisionAndHidesCard()
    {
        var state = ApprovalCardState.Evaluate(MakeInput(isAnswered: true, decision: true));

        Assert.Equal(ApprovalCardStatusKind.Allowed, state.Kind);
        Assert.Equal("ApprovalCard_Status_Allowed", state.StatusKey);
        Assert.Equal(ApprovalCardPrimaryAction.None, state.PrimaryAction);
        Assert.False(state.IsVisible);
        Assert.Equal(true, state.EffectiveDecision);
        Assert.Equal(ApprovalCardControlState.Hidden, state.AllowButton);
        Assert.Equal(ApprovalCardControlState.Hidden, state.NotNowButton);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(null)]
    public void Declined_FailsClosedWhenDecisionIsFalseOrNull(bool? decision)
    {
        var state = ApprovalCardState.Evaluate(MakeInput(isAnswered: true, decision: decision));

        Assert.Equal(ApprovalCardStatusKind.Declined, state.Kind);
        Assert.Equal("ApprovalCard_Status_Declined", state.StatusKey);
        Assert.Equal(ApprovalCardPrimaryAction.None, state.PrimaryAction);
        Assert.False(state.IsVisible);
        Assert.Equal(false, state.EffectiveDecision);
        Assert.Equal(ApprovalCardControlState.Hidden, state.AllowButton);
        Assert.Equal(ApprovalCardControlState.Hidden, state.NotNowButton);
    }

    [Fact]
    public void Answered_TakesPrecedenceOverSystemInterrupted()
    {
        var state = ApprovalCardState.Evaluate(MakeInput(isAnswered: true, decision: true, systemInterrupted: true));

        Assert.Equal(ApprovalCardStatusKind.Allowed, state.Kind);
        Assert.Equal(true, state.EffectiveDecision);
    }

    [Fact]
    public void EveryStatusKindHasAUniqueStatusKeyAndNeverEnablesEnterForAllow()
    {
        var states = new[]
        {
            ApprovalCardState.Evaluate(MakeInput(hasRequest: false)),
            ApprovalCardState.Evaluate(MakeInput(isQuitting: true)),
            ApprovalCardState.Evaluate(MakeInput(appName: "")),
            ApprovalCardState.Evaluate(MakeInput()),
            ApprovalCardState.Evaluate(MakeInput(systemInterrupted: true)),
            ApprovalCardState.Evaluate(MakeInput(isAnswered: true, decision: true)),
            ApprovalCardState.Evaluate(MakeInput(isAnswered: true, decision: false)),
        };

        var distinctKinds = states.Select(s => s.Kind).Distinct().ToList();
        var distinctKeys = states.Select(s => s.StatusKey).Distinct(StringComparer.Ordinal).ToList();

        Assert.Equal(Enum.GetValues<ApprovalCardStatusKind>().Length, distinctKinds.Count);
        Assert.Equal(states.Length, distinctKeys.Count);
        Assert.All(states, s => Assert.False(s.EnterActivatesAllow));
    }
}
