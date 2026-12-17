using DeskPal.Core;

namespace DeskPal.Core.Tests;

public sealed class EyeCuePillStateTests
{
    private static EyeCuePillInput MakeInput(
        bool isActive = true,
        bool isFading = false,
        bool isFinished = false,
        bool? dismissedByUser = null,
        TimeSpan? remaining = null,
        TimeSpan? totalDuration = null,
        bool reducedMotion = false) =>
        new(
            IsActive: isActive,
            IsFading: isFading,
            IsFinished: isFinished,
            DismissedByUser: dismissedByUser,
            Remaining: remaining ?? TimeSpan.FromSeconds(20),
            TotalDuration: totalDuration ?? TimeSpan.FromSeconds(EyeCuePillState.DefaultDurationSeconds),
            ReducedMotion: reducedMotion);

    [Fact]
    public void Evaluate_ThrowsOnNullInput()
    {
        Assert.Throws<ArgumentNullException>(() => EyeCuePillState.Evaluate(null!));
    }

    [Fact]
    public void Idle_HidesWindowAndAllControls()
    {
        var state = EyeCuePillState.Evaluate(MakeInput(isActive: false));

        Assert.Equal(EyeCuePillStatusKind.Idle, state.Kind);
        Assert.Equal("EyeCuePill_Status_Idle", state.StatusKey);
        Assert.Equal(EyeCuePillPrimaryAction.None, state.PrimaryAction);
        Assert.False(state.IsVisible);
        Assert.False(state.IsTimerRunning);
        Assert.False(state.IsFadingOut);
        Assert.False(state.ShouldAnimateFade);
        Assert.Equal(0, state.RemainingSeconds);
        Assert.Equal(0.0, state.ProgressPercent);
        Assert.False(state.PointerDismissEnabled);
        Assert.Null(state.EffectiveDismissedByUser);
        Assert.Equal(EyeCuePillControlState.Hidden, state.PillButton);
    }

    [Fact]
    public void CountingDown_ShowsPillRunsTimerAndComputesProgress()
    {
        var state = EyeCuePillState.Evaluate(MakeInput(
            remaining: TimeSpan.FromSeconds(10),
            totalDuration: TimeSpan.FromSeconds(20)));

        Assert.Equal(EyeCuePillStatusKind.CountingDown, state.Kind);
        Assert.Equal("EyeCuePill_Status_CountingDown", state.StatusKey);
        Assert.Equal(EyeCuePillPrimaryAction.Dismiss, state.PrimaryAction);
        Assert.True(state.IsVisible);
        Assert.True(state.IsTimerRunning);
        Assert.False(state.IsFadingOut);
        Assert.False(state.ShouldAnimateFade);
        Assert.Equal(10, state.RemainingSeconds);
        Assert.Equal(50.0, state.ProgressPercent, precision: 6);
        Assert.True(state.PointerDismissEnabled);
        Assert.Null(state.EffectiveDismissedByUser);
        Assert.Equal(EyeCuePillControlState.Active(EyeCuePillState.PillLabelKey, isPrimary: true), state.PillButton);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(250, 1)]
    [InlineData(1000, 1)]
    [InlineData(1001, 2)]
    [InlineData(19500, 20)]
    public void CountingDown_RoundsRemainingSecondsUp(int remainingMs, int expectedSeconds)
    {
        var state = EyeCuePillState.Evaluate(MakeInput(remaining: TimeSpan.FromMilliseconds(remainingMs)));

        Assert.Equal(EyeCuePillStatusKind.CountingDown, state.Kind);
        Assert.Equal(expectedSeconds, state.RemainingSeconds);
    }

    [Fact]
    public void CountingDown_ClampsRemainingAboveTotalDuration()
    {
        var state = EyeCuePillState.Evaluate(MakeInput(
            remaining: TimeSpan.FromSeconds(30),
            totalDuration: TimeSpan.FromSeconds(20)));

        Assert.Equal(EyeCuePillStatusKind.CountingDown, state.Kind);
        Assert.Equal(20, state.RemainingSeconds);
        Assert.Equal(100.0, state.ProgressPercent, precision: 6);
    }

    [Fact]
    public void CountingDown_FallsBackToDefaultDurationWhenNonPositive()
    {
        var state = EyeCuePillState.Evaluate(MakeInput(
            remaining: TimeSpan.FromSeconds(5),
            totalDuration: TimeSpan.Zero));

        Assert.Equal(EyeCuePillStatusKind.CountingDown, state.Kind);
        Assert.Equal(5, state.RemainingSeconds);
        Assert.Equal(25.0, state.ProgressPercent, precision: 6);
    }

    [Fact]
    public void FadingOut_WhenTimerReachesZero_StopsTimerAndAnimatesFade()
    {
        var state = EyeCuePillState.Evaluate(MakeInput(remaining: TimeSpan.Zero));

        Assert.Equal(EyeCuePillStatusKind.FadingOut, state.Kind);
        Assert.Equal("EyeCuePill_Status_FadingOut", state.StatusKey);
        Assert.Equal(EyeCuePillPrimaryAction.Dismiss, state.PrimaryAction);
        Assert.True(state.IsVisible);
        Assert.False(state.IsTimerRunning);
        Assert.True(state.IsFadingOut);
        Assert.True(state.ShouldAnimateFade);
        Assert.Equal(0, state.RemainingSeconds);
        Assert.Equal(0.0, state.ProgressPercent);
        Assert.True(state.PointerDismissEnabled);
        Assert.Null(state.EffectiveDismissedByUser);
        Assert.Equal(EyeCuePillControlState.Active(EyeCuePillState.PillLabelKey, isPrimary: true), state.PillButton);
    }

    [Fact]
    public void FadingOut_WhenExplicitlyFading_StopsTimerEvenIfRemainingPositive()
    {
        var state = EyeCuePillState.Evaluate(MakeInput(
            isFading: true,
            remaining: TimeSpan.FromSeconds(3)));

        Assert.Equal(EyeCuePillStatusKind.FadingOut, state.Kind);
        Assert.False(state.IsTimerRunning);
        Assert.True(state.IsFadingOut);
        Assert.Equal(0, state.RemainingSeconds);
        Assert.Equal(0.0, state.ProgressPercent);
    }

    [Fact]
    public void FadingOut_RespectsReducedMotion()
    {
        var state = EyeCuePillState.Evaluate(MakeInput(
            isFading: true,
            reducedMotion: true));

        Assert.Equal(EyeCuePillStatusKind.FadingOut, state.Kind);
        Assert.True(state.IsFadingOut);
        Assert.False(state.ShouldAnimateFade);
    }

    [Fact]
    public void CompletedByUser_HidesWindowAndRecordsUserDismissal()
    {
        var state = EyeCuePillState.Evaluate(MakeInput(
            isActive: false,
            isFinished: true,
            dismissedByUser: true));

        Assert.Equal(EyeCuePillStatusKind.CompletedByUser, state.Kind);
        Assert.Equal("EyeCuePill_Status_CompletedByUser", state.StatusKey);
        Assert.Equal(EyeCuePillPrimaryAction.None, state.PrimaryAction);
        Assert.False(state.IsVisible);
        Assert.False(state.IsTimerRunning);
        Assert.False(state.IsFadingOut);
        Assert.False(state.PointerDismissEnabled);
        Assert.True(state.EffectiveDismissedByUser);
        Assert.Equal(EyeCuePillControlState.Hidden, state.PillButton);
    }

    [Fact]
    public void FadedOut_HidesWindowAndRecordsNaturalCompletion()
    {
        var state = EyeCuePillState.Evaluate(MakeInput(
            isActive: false,
            isFinished: true,
            dismissedByUser: false));

        Assert.Equal(EyeCuePillStatusKind.FadedOut, state.Kind);
        Assert.Equal("EyeCuePill_Status_FadedOut", state.StatusKey);
        Assert.Equal(EyeCuePillPrimaryAction.None, state.PrimaryAction);
        Assert.False(state.IsVisible);
        Assert.False(state.IsTimerRunning);
        Assert.False(state.IsFadingOut);
        Assert.False(state.PointerDismissEnabled);
        Assert.False(state.EffectiveDismissedByUser);
        Assert.Equal(EyeCuePillControlState.Hidden, state.PillButton);
    }

    [Fact]
    public void Finished_TakesPrecedenceOverActiveAndFading()
    {
        var state = EyeCuePillState.Evaluate(MakeInput(
            isActive: true,
            isFading: true,
            isFinished: true,
            dismissedByUser: true,
            remaining: TimeSpan.FromSeconds(12)));

        Assert.Equal(EyeCuePillStatusKind.CompletedByUser, state.Kind);
        Assert.False(state.IsVisible);
        Assert.True(state.EffectiveDismissedByUser);
    }

    [Fact]
    public void EveryStatusKind_HasUniqueHonestStatusKey()
    {
        var samples = new[]
        {
            EyeCuePillState.Evaluate(MakeInput(isActive: false)),
            EyeCuePillState.Evaluate(MakeInput(remaining: TimeSpan.FromSeconds(10))),
            EyeCuePillState.Evaluate(MakeInput(remaining: TimeSpan.Zero)),
            EyeCuePillState.Evaluate(MakeInput(isFinished: true, dismissedByUser: true)),
            EyeCuePillState.Evaluate(MakeInput(isFinished: true, dismissedByUser: false)),
        };

        var kinds = samples.Select(s => s.Kind).ToHashSet();
        var keys = samples.Select(s => s.StatusKey).ToHashSet();

        Assert.Equal(Enum.GetValues<EyeCuePillStatusKind>().Length, kinds.Count);
        Assert.Equal(kinds.Count, keys.Count);
        Assert.All(keys, k => Assert.False(string.IsNullOrWhiteSpace(k)));
    }
}
