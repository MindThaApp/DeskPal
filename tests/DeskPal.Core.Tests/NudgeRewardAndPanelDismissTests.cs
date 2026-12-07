using DeskPal.Core;
using Xunit;

namespace DeskPal.Core.Tests;

public sealed class NudgeRewardAndPanelDismissTests
{
    // --- NudgeReward.Points ---

    [Fact]
    public void Points_UntimedNotSnoozed_ReturnsBasePoints()
    {
        Assert.Equal(NudgeReward.BasePoints, NudgeReward.Points(0.0, timed: false, snoozed: false));
    }

    [Fact]
    public void Points_UntimedIgnoresCompletionValue()
    {
        Assert.Equal(NudgeReward.BasePoints, NudgeReward.Points(0.25, timed: false, snoozed: false));
        Assert.Equal(NudgeReward.BasePoints, NudgeReward.Points(1.0, timed: false, snoozed: false));
    }

    [Fact]
    public void Points_UntimedSnoozed_HalvesBasePoints()
    {
        Assert.Equal(5, NudgeReward.Points(1.0, timed: false, snoozed: true));
    }

    [Fact]
    public void Points_TimedFullCompletionNotSnoozed_ReturnsBasePlusBonus()
    {
        Assert.Equal(NudgeReward.BasePoints + NudgeReward.FullBonusPoints, NudgeReward.Points(1.0, timed: true, snoozed: false));
    }

    [Fact]
    public void Points_TimedFullCompletionSnoozed_RoundsAwayFromZero()
    {
        // (10 + 5) * 0.5 = 7.5 -> 8
        Assert.Equal(8, NudgeReward.Points(1.0, timed: true, snoozed: true));
    }

    [Fact]
    public void Points_TimedHalfCompletionNotSnoozed_ReturnsHalfBase()
    {
        Assert.Equal(5, NudgeReward.Points(0.5, timed: true, snoozed: false));
    }

    [Fact]
    public void Points_TimedHalfCompletionSnoozed_RoundsAwayFromZero()
    {
        // 10 * 0.5 * 0.5 = 2.5 -> 3
        Assert.Equal(3, NudgeReward.Points(0.5, timed: true, snoozed: true));
    }

    [Fact]
    public void Points_TimedZeroCompletion_ReturnsZero()
    {
        Assert.Equal(0, NudgeReward.Points(0.0, timed: true, snoozed: false));
        Assert.Equal(0, NudgeReward.Points(0.0, timed: true, snoozed: true));
    }

    [Fact]
    public void Points_TimedNaNCompletion_TreatedAsZero()
    {
        Assert.Equal(0, NudgeReward.Points(double.NaN, timed: true, snoozed: false));
    }

    [Fact]
    public void Points_TimedNegativeCompletion_ClampedToZero()
    {
        Assert.Equal(0, NudgeReward.Points(-0.5, timed: true, snoozed: false));
    }

    [Fact]
    public void Points_TimedOverOneCompletion_ClampedToOneWithBonus()
    {
        Assert.Equal(15, NudgeReward.Points(2.5, timed: true, snoozed: false));
    }

    [Fact]
    public void Points_TimedJustUnderOne_NoFullBonus()
    {
        // 0.99 * 10 = 9.9 -> 10 (no +5 bonus)
        Assert.Equal(10, NudgeReward.Points(0.99, timed: true, snoozed: false));
    }

    // --- PanelDismissRule.ShouldDismiss ---

    private static readonly IntPtr Card = new(100);
    private static readonly IntPtr Bloop = new(200);
    private static readonly IntPtr Other = new(300);

    [Fact]
    public void ShouldDismiss_WhenCardIsForeground_ReturnsFalse()
    {
        Assert.False(PanelDismissRule.ShouldDismiss(Card, Card, Bloop, bloopInteracting: false, msSinceBloopRelease: 1000));
    }

    [Fact]
    public void ShouldDismiss_WhenBloopIsForeground_ReturnsFalse()
    {
        Assert.False(PanelDismissRule.ShouldDismiss(Bloop, Card, Bloop, bloopInteracting: false, msSinceBloopRelease: 1000));
    }

    [Fact]
    public void ShouldDismiss_WhenBloopIsZeroAndForegroundIsZero_ReturnsTrueAfterSettle()
    {
        Assert.True(PanelDismissRule.ShouldDismiss(IntPtr.Zero, Card, IntPtr.Zero, bloopInteracting: false, msSinceBloopRelease: 500));
    }

    [Fact]
    public void ShouldDismiss_WhenBloopInteracting_ReturnsFalse()
    {
        Assert.False(PanelDismissRule.ShouldDismiss(Other, Card, Bloop, bloopInteracting: true, msSinceBloopRelease: 1000));
    }

    [Fact]
    public void ShouldDismiss_WithinSettleWindow_ReturnsFalse()
    {
        Assert.False(PanelDismissRule.ShouldDismiss(Other, Card, Bloop, bloopInteracting: false, msSinceBloopRelease: PanelDismissRule.SettleMs - 1));
    }

    [Fact]
    public void ShouldDismiss_AtOrPastSettleWindowWithOtherForeground_ReturnsTrue()
    {
        Assert.True(PanelDismissRule.ShouldDismiss(Other, Card, Bloop, bloopInteracting: false, msSinceBloopRelease: PanelDismissRule.SettleMs));
    }

    // --- PanelDismissRule.ShouldReclaimFocus ---

    [Fact]
    public void ShouldReclaimFocus_WhenBloopForegroundAndSettled_ReturnsTrue()
    {
        Assert.True(PanelDismissRule.ShouldReclaimFocus(Bloop, Bloop, bloopInteracting: false, msSinceBloopRelease: PanelDismissRule.SettleMs));
    }

    [Fact]
    public void ShouldReclaimFocus_WhenBloopInteracting_ReturnsFalse()
    {
        Assert.False(PanelDismissRule.ShouldReclaimFocus(Bloop, Bloop, bloopInteracting: true, msSinceBloopRelease: 1000));
    }

    [Fact]
    public void ShouldReclaimFocus_WhenNotSettledYet_ReturnsFalse()
    {
        Assert.False(PanelDismissRule.ShouldReclaimFocus(Bloop, Bloop, bloopInteracting: false, msSinceBloopRelease: PanelDismissRule.SettleMs - 1));
    }

    [Fact]
    public void ShouldReclaimFocus_WhenBloopZeroOrOtherForeground_ReturnsFalse()
    {
        Assert.False(PanelDismissRule.ShouldReclaimFocus(IntPtr.Zero, IntPtr.Zero, bloopInteracting: false, msSinceBloopRelease: 1000));
        Assert.False(PanelDismissRule.ShouldReclaimFocus(Other, Bloop, bloopInteracting: false, msSinceBloopRelease: 1000));
    }
}
