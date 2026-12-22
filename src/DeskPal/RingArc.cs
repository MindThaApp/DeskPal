using DeskPal.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace DeskPal;

// Drives the vector track and progress arc inside ProgressRingTrackStyle's ControlTemplate so empty rings (0 of N)
// draw only the pale track in Light, Dark, High Contrast, and software-rendered snapshots.
public static class RingArc
{
    public static readonly DependencyProperty AttachProperty = DependencyProperty.RegisterAttached(
        "Attach", typeof(bool), typeof(RingArc), new PropertyMetadata(false, OnAttachChanged));

    public static bool GetAttach(DependencyObject obj) => (bool)obj.GetValue(AttachProperty);
    public static void SetAttach(DependencyObject obj, bool value) => obj.SetValue(AttachProperty, value);

    private static void OnAttachChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ProgressRing ring || e.NewValue is not true) return;

        long vToken = 0, minToken = 0, maxToken = 0;
        var wired = false;

        void Wire()
        {
            if (wired) return;
            wired = true;
            vToken = ring.RegisterPropertyChangedCallback(RangeBase.ValueProperty, (_, _) => Update(ring));
            minToken = ring.RegisterPropertyChangedCallback(RangeBase.MinimumProperty, (_, _) => Update(ring));
            maxToken = ring.RegisterPropertyChangedCallback(RangeBase.MaximumProperty, (_, _) => Update(ring));
        }

        void Unwire()
        {
            if (!wired) return;
            wired = false;
            ring.UnregisterPropertyChangedCallback(RangeBase.ValueProperty, vToken);
            ring.UnregisterPropertyChangedCallback(RangeBase.MinimumProperty, minToken);
            ring.UnregisterPropertyChangedCallback(RangeBase.MaximumProperty, maxToken);
        }

        ring.Loaded += (_, _) => { Wire(); Update(ring); };
        ring.Unloaded += (_, _) => Unwire();
        ring.SizeChanged += (_, _) => Update(ring);
        Wire();
        Update(ring);
    }

    private static void Update(ProgressRing ring)
    {
        if (VisualTreeHelper.GetChildrenCount(ring) == 0) return;
        if (VisualTreeHelper.GetChild(ring, 0) is not Grid grid) return;

        Microsoft.UI.Xaml.Shapes.Ellipse? track = null;
        Microsoft.UI.Xaml.Shapes.Path? arc = null;
        foreach (var child in grid.Children)
        {
            if (child is Microsoft.UI.Xaml.Shapes.Ellipse el) track = el;
            else if (child is Microsoft.UI.Xaml.Shapes.Path p) arc = p;
        }
        if (track is null || arc is null) return;

        var w = grid.ActualWidth > 0 ? grid.ActualWidth : ring.Width;
        var h = grid.ActualHeight > 0 ? grid.ActualHeight : ring.Height;
        var g = RingArcMath.Compute(w, h, ring.Minimum, ring.Maximum, ring.Value);
        if (g.StrokeThickness <= 0) return;

        track.StrokeThickness = g.StrokeThickness;
        arc.StrokeThickness = g.StrokeThickness;

        if (!g.IsArcVisible)
        {
            arc.Visibility = Visibility.Collapsed;
            arc.Data = null;
            return;
        }

        arc.Visibility = Visibility.Visible;
        if (g.IsFullCircle)
        {
            arc.Data = new EllipseGeometry
            {
                Center = new Point(g.CenterX, g.CenterY),
                RadiusX = g.Radius,
                RadiusY = g.Radius,
            };
            return;
        }

        var figure = new PathFigure { StartPoint = new Point(g.StartX, g.StartY), IsClosed = false, IsFilled = false };
        figure.Segments.Add(new ArcSegment
        {
            Point = new Point(g.EndX, g.EndY),
            Size = new Size(g.Radius, g.Radius),
            SweepDirection = SweepDirection.Clockwise,
            IsLargeArc = g.IsLargeArc,
        });
        var geometry = new PathGeometry();
        geometry.Figures.Add(figure);
        arc.Data = geometry;
    }
}
