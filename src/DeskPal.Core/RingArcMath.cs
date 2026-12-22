namespace DeskPal.Core;

public readonly record struct RingArcGeometry(
    bool IsArcVisible,
    bool IsFullCircle,
    double Fraction,
    double CenterX,
    double CenterY,
    double Radius,
    double StrokeThickness,
    double StartX,
    double StartY,
    double EndX,
    double EndY,
    bool IsLargeArc);

// Computes the track stroke and clockwise progress arc for determinate progress rings (from 12 o'clock).
// At minimum (e.g. 0 of 15) IsArcVisible is false so an empty ring draws only its pale track.
public static class RingArcMath
{
    public static RingArcGeometry Compute(double width, double height, double minimum, double maximum, double value)
    {
        var size = Math.Min(width, height);
        if (double.IsNaN(size) || double.IsInfinity(size) || size <= 0)
            return new(false, false, 0, 0, 0, 0, 0, 0, 0, 0, 0, false);

        var stroke = Math.Clamp(Math.Round(size / 13.0, 1), 3.0, 6.0);
        var radius = Math.Max(1.0, (size - stroke) / 2.0);
        var cx = width / 2.0;
        var cy = height / 2.0;

        var span = maximum - minimum;
        var fraction = span > 0 ? Math.Clamp((value - minimum) / span, 0.0, 1.0) : 0.0;
        if (fraction <= 0.0001)
            return new(false, false, 0, cx, cy, radius, stroke, cx, cy - radius, cx, cy - radius, false);

        if (fraction >= 0.9999)
            return new(true, true, 1.0, cx, cy, radius, stroke, cx, cy - radius, cx, cy - radius, true);

        var angle = -Math.PI / 2.0 + fraction * 2.0 * Math.PI;
        var startX = cx;
        var startY = cy - radius;
        var endX = cx + radius * Math.Cos(angle);
        var endY = cy + radius * Math.Sin(angle);
        return new(true, false, fraction, cx, cy, radius, stroke, startX, startY, endX, endY, fraction > 0.5);
    }
}
