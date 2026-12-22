using DeskPal.Core;

namespace DeskPal.Core.Tests;

public class RingArcMathTests
{
    [Theory]
    [InlineData(0, 15)]
    [InlineData(0, 12)]
    [InlineData(0, 2000)]
    [InlineData(-2, 15)]
    public void EmptyRing_HasNoVisibleArc(double value, double maximum)
    {
        var g = RingArcMath.Compute(60, 60, 0, maximum, value);
        Assert.False(g.IsArcVisible);
        Assert.False(g.IsFullCircle);
        Assert.Equal(0, g.Fraction, 5);
        Assert.True(g.StrokeThickness >= 3.0);
        Assert.True(g.Radius > 20);
    }

    [Fact]
    public void PartialRing_StartsAtTwelveOClock_AndSweepsClockwise()
    {
        var quarter = RingArcMath.Compute(60, 60, 0, 12, 3);
        Assert.True(quarter.IsArcVisible);
        Assert.False(quarter.IsFullCircle);
        Assert.False(quarter.IsLargeArc);
        Assert.Equal(0.25, quarter.Fraction, 5);
        // 12 o'clock start: x = center, y = center - radius
        Assert.Equal(quarter.CenterX, quarter.StartX, 3);
        Assert.Equal(quarter.CenterY - quarter.Radius, quarter.StartY, 3);
        // 3 o'clock end: x = center + radius, y = center
        Assert.Equal(quarter.CenterX + quarter.Radius, quarter.EndX, 3);
        Assert.Equal(quarter.CenterY, quarter.EndY, 3);

        var threeQuarters = RingArcMath.Compute(60, 60, 0, 12, 9);
        Assert.True(threeQuarters.IsArcVisible);
        Assert.False(threeQuarters.IsFullCircle);
        Assert.True(threeQuarters.IsLargeArc);
        // 9 o'clock end: x = center - radius, y = center
        Assert.Equal(threeQuarters.CenterX - threeQuarters.Radius, threeQuarters.EndX, 3);
        Assert.Equal(threeQuarters.CenterY, threeQuarters.EndY, 3);
    }

    [Theory]
    [InlineData(15, 15)]
    [InlineData(20, 15)]
    [InlineData(2000, 2000)]
    public void FullOrExceededRing_DrawsFullCircle(double value, double maximum)
    {
        var g = RingArcMath.Compute(60, 60, 0, maximum, value);
        Assert.True(g.IsArcVisible);
        Assert.True(g.IsFullCircle);
        Assert.Equal(1.0, g.Fraction, 5);
    }

    [Theory]
    [InlineData(0, 60, 0, 15, 0)]
    [InlineData(60, 0, 0, 15, 0)]
    [InlineData(60, 60, 10, 10, 10)]
    public void DegenerateSizeOrRange_DrawsNoArc(double w, double h, double min, double max, double val)
    {
        var g = RingArcMath.Compute(w, h, min, max, val);
        Assert.False(g.IsArcVisible);
    }

    [Fact]
    public void QuickPanelSize46_ComputesProportionalStroke()
    {
        var g = RingArcMath.Compute(46, 46, 0, 10, 5);
        Assert.True(g.IsArcVisible);
        Assert.InRange(g.StrokeThickness, 3.0, 4.5);
        Assert.Equal(23, g.CenterX, 3);
        Assert.Equal(23, g.CenterY, 3);
    }
}
