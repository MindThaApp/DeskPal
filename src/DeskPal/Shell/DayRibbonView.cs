using DeskPal.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.System;

namespace DeskPal;

// The "Your day" ribbon of the Today room: a bead per break on today's working hours (filled = done, in the family colour;
// hollow = coming up; dashed = skipped), hatched spans for holds with their reason, and the Now marker in the identity
// colour. DayRibbonModel (Core) decides everything shown; this only draws it. Every bead is a button: Left and Right move
// between beads, Enter or a click opens a small flyout with when, what and the outcome. Tab visits the ribbon once.
internal sealed class DayRibbonView : Canvas
{
    public const double PadX = 28;
    public const double HeightPx = 104;
    private const double TrackY = 46;
    private const double Bead = 14;
    private const double HitSize = 28;

    private readonly List<Button> _items = [];
    private readonly TranslateTransform _nowSlide = new();
    private readonly List<TextBlock> _labels = [];
    private string _signature = "";
    private double _nowX;
    private int _lastDone = -1;
    private Border? _nowChip;
    private TextBlock? _nowText;

    // Where the Now marker is, for scrolling it into view.
    public double NowX => _nowX;

    public DayRibbonView()
    {
        Height = HeightPx;
        HorizontalAlignment = HorizontalAlignment.Left;
        AutomationProperties.SetName(this, Loc.Get("Ribbon_Name"));
        AutomationProperties.SetAutomationId(this, "TodayRibbon");
        TabFocusNavigation = KeyboardNavigationMode.Once;
        KeyDown += OnKeyDown;
    }

    // Draws the model across trackWidth pixels (the part between the two end labels). Nothing is rebuilt when nothing changed;
    // the Now marker only glides.
    public void Apply(DayRibbon model, double trackWidth, Func<NudgeKind, string> kindName)
    {
        var width = trackWidth + PadX * 2;
        Width = width;
        var signature = string.Join('|', model.Kind, model.LineKey, trackWidth.ToString("F0"), model.Beads.Count, model.Spans.Count,
            string.Join(',', model.Beads.Select(b => b.Id + b.State)), string.Join(',', model.Spans.Select(s => s.Reason + s.To.Ticks + s.Active)),
            Loc.IsRightToLeft);
        double X(double pos) => PadX + pos * trackWidth;
        _nowX = X(model.NowPosition);
        if (signature != _signature)
        {
            _signature = signature;
            Rebuild(model, trackWidth, X, kindName);
            if (_lastDone >= 0 && model.Done > _lastDone) Motion.Fade(this, 0.4, 1, 150);
            _lastDone = model.Done;
        }
        PlaceNow(model);
    }

    private void Rebuild(DayRibbon model, double trackWidth, Func<double, double> x, Func<NudgeKind, string> kindName)
    {
        // Keep keyboard focus on the same bead across a rebuild.
        var focusedId = _items.FirstOrDefault(b => b.FocusState != FocusState.Unfocused)?.Tag as string;
        Children.Clear();
        _items.Clear();
        _labels.Clear();
        _nowChip = null;
        _nowText = null;

        // The track.
        var line = new Rectangle { Height = 2, Width = trackWidth, Style = Res<Style>("DpRibbonTrackLineStyle"), RadiusX = 1, RadiusY = 1, IsHitTestVisible = false };
        AutomationProperties.SetAccessibilityView(line, AccessibilityView.Raw);
        SetLeft(line, x(0));
        SetTop(line, TrackY - 1);
        Children.Add(line);

        // Hold spans: hatched, with their reason under them when there is room.
        foreach (var span in model.Spans) AddSpan(span, x, trackWidth);

        // Hour labels and the end labels.
        AddHourLabels(model, x, trackWidth);

        // Beads, nudged apart when two fall on the same minute.
        var lastX = double.NegativeInfinity;
        foreach (var bead in model.Beads)
        {
            var bx = x(bead.Position);
            if (bx - lastX < Bead + 2) bx = lastX + Bead + 2;
            lastX = bx;
            AddBead(bead, bx, kindName);
        }

        // The Now marker: a line through the track and a chip above it; it glides, it is never rebuilt on its own.
        var marker = new Rectangle { Width = 2, Height = 44, Style = Res<Style>("DpRibbonNowStyle"), IsHitTestVisible = false };
        AutomationProperties.SetAccessibilityView(marker, AccessibilityView.Raw);
        _nowText = new TextBlock { FontSize = 12, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Style = Res<Style>("DpRibbonNowTextStyle"), TextWrapping = TextWrapping.NoWrap };
        _nowChip = new Border
        {
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(8, 1, 8, 2),
            Style = Res<Style>("DpRibbonNowChipStyle"),
            Child = _nowText,
            IsHitTestVisible = false,
        };
        AutomationProperties.SetAccessibilityView(_nowChip, AccessibilityView.Raw);
        var nowHost = new Canvas { Width = 0, Height = HeightPx, RenderTransform = _nowSlide, IsHitTestVisible = false, Tag = "now" };
        SetLeft(marker, -1);
        SetTop(marker, TrackY - 22);
        nowHost.Children.Add(marker);
        // The chip is centred on the marker once it is measured (its width depends on the text and the language).
        _nowChip.SizeChanged += (_, e) => SetLeft(_nowChip, -e.NewSize.Width / 2);
        SetTop(_nowChip, 4);
        nowHost.Children.Add(_nowChip);
        Children.Add(nowHost);

        if (focusedId is not null && _items.FirstOrDefault(b => (string?)b.Tag == focusedId) is { } again) again.Focus(FocusState.Keyboard);
    }

    private void PlaceNow(DayRibbon model)
    {
        if (_nowText is not null) _nowText.Text = Loc.Format("Ribbon_Now", RegionTime.Short(TimeProvider.System.GetLocalNow()));
        if (_nowChip is not null) _nowChip.Visibility = model.Kind is RibbonKind.AllOff or RibbonKind.RestDay ? Visibility.Collapsed : Visibility.Visible;
        var duration = Motion.Ms(250);
        if (Math.Abs(_nowSlide.X - _nowX) < 0.5) return;
        if (duration == TimeSpan.Zero || _nowSlide.X == 0)
        {
            _nowSlide.X = _nowX;
            return;
        }
        var glide = Motion.Settle(_nowSlide.X, _nowX, duration);
        Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTarget(glide, _nowSlide);
        Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTargetProperty(glide, "X");
        var sb = new Microsoft.UI.Xaml.Media.Animation.Storyboard { Children = { glide } };
        var to = _nowX;
        sb.Completed += (_, _) => _nowSlide.X = to;
        sb.Begin();
    }

    private void AddSpan(RibbonSpan span, Func<double, double> x, double trackWidth)
    {
        var left = x(span.Position);
        var width = Math.Max(6, x(span.EndPosition) - left);
        var hitWidth = Math.Max(24, width);
        const double h = 24;
        var hatch = new Canvas { Width = width, Height = h, Clip = new RectangleGeometry { Rect = new Windows.Foundation.Rect(0, 0, width, h) } };
        for (var hx = -h; hx < width; hx += 7)
            hatch.Children.Add(new Line { X1 = hx, Y1 = h, X2 = hx + h, Y2 = 0, Style = Res<Style>("DpRibbonHatchStyle") });
        var box = new Border { Width = width, Height = h, Style = Res<Style>("DpRibbonSpanStyle"), Child = hatch, HorizontalAlignment = HorizontalAlignment.Center };
        var button = new Button { Style = Res<Style>("DpBeadButtonStyle"), Width = hitWidth, Height = h, Content = box, Tag = "span-" + span.From.Ticks, CornerRadius = new CornerRadius(5) };
        var when = Loc.Format("Ribbon_Span_When", RegionTime.Short(span.From), RegionTime.Short(span.To));
        var name = Loc.Format("Ribbon_Span_Name", span.Reason, when);
        AutomationProperties.SetName(button, name);
        AutomationProperties.SetHelpText(button, name);
        ToolTipService.SetToolTip(button, name);
        button.Flyout = Details(span.Reason, when, Loc.Get(span.Active ? "Ribbon_Outcome_HoldRunning" : "Ribbon_Outcome_HoldDone"));
        SetLeft(button, left - (hitWidth - width) / 2);
        SetTop(button, TrackY - h / 2);
        Children.Add(button);
        _items.Add(button);
        if (width >= 96)
        {
            var label = new TextBlock
            {
                Text = span.Reason,
                FontSize = 12,
                Style = DpStyles.Secondary,
                MaxWidth = width,
                TextTrimming = TextTrimming.CharacterEllipsis,
                IsHitTestVisible = false,
            };
            AutomationProperties.SetAccessibilityView(label, AccessibilityView.Raw);
            SetLeft(label, left);
            SetTop(label, TrackY + 18);
            Children.Add(label);
        }
    }

    private void AddHourLabels(DayRibbon model, Func<double, double> x, double trackWidth)
    {
        var total = (model.DayEnd - model.DayStart).TotalHours;
        if (total <= 0) return;
        var hourWidth = trackWidth / total;
        var step = hourWidth >= 56 ? 1 : 2;
        void Label(DateTimeOffset at, double pos, bool edge)
        {
            var t = new TextBlock { Text = RegionTime.Short(at), FontSize = 12, Style = DpStyles.Secondary, IsHitTestVisible = false, TextWrapping = TextWrapping.NoWrap };
            Typography.SetNumeralAlignment(t, FontNumeralAlignment.Tabular);
            AutomationProperties.SetAccessibilityView(t, AccessibilityView.Raw);
            t.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
            var w = t.DesiredSize.Width;
            var cx = x(pos);
            // The end labels hang inside the padding; the others centre on their hour.
            SetLeft(t, edge ? (pos == 0 ? cx - w / 2 : cx - w / 2) : cx - w / 2);
            SetTop(t, TrackY + 36);
            Children.Add(t);
            _labels.Add(t);
        }
        Label(model.DayStart, 0, true);
        Label(model.DayEnd, 1, true);
        var firstHour = model.DayStart.Minute == 0 && model.DayStart.Second == 0 ? model.DayStart.AddHours(step) : new DateTimeOffset(model.DayStart.Year, model.DayStart.Month, model.DayStart.Day, model.DayStart.Hour, 0, 0, model.DayStart.Offset).AddHours(1);
        for (var at = firstHour; at < model.DayEnd; at = at.AddHours(step))
        {
            var pos = (at - model.DayStart).TotalHours / total;
            // Keep clear of the two end labels (about 40 px each side).
            if (pos * trackWidth < 44 || (1 - pos) * trackWidth < 44) continue;
            Label(at, pos, false);
        }
    }

    // A skipped break is a dashed ring (the dash pattern cannot be set from a style).
    private static DoubleCollection Dashes() => [2, 2];

    private void AddBead(RibbonBead bead, double cx, Func<NudgeKind, string> kindName)
    {
        var style = bead.State switch
        {
            BeadState.Done => "DpBead" + bead.Family + "Style",
            BeadState.Upcoming => "DpBead" + bead.Family + "HollowStyle",
            _ => "DpBeadSkippedStyle",
        };
        var dot = new Ellipse { Width = Bead, Height = Bead, Style = Res<Style>(style) };
        if (bead.State == BeadState.Skipped) dot.StrokeDashArray = Dashes();
        var button = new Button
        {
            Style = Res<Style>("DpBeadButtonStyle"),
            Width = HitSize,
            Height = HitSize,
            Content = dot,
            Tag = bead.Id,
            CornerRadius = new CornerRadius(HitSize / 2),
        };
        var family = Loc.Get(bead.Family switch { RibbonFamily.Eyes => "Ribbon_Family_Eyes", RibbonFamily.Water => "Ribbon_Family_Water", _ => "Ribbon_Family_Move" });
        var when = RegionTime.Short(bead.At);
        var outcome = Loc.Get(bead.State switch { BeadState.Done => "Ribbon_Outcome_Done", BeadState.Skipped => "Ribbon_Outcome_Skipped", _ => "Ribbon_Outcome_Upcoming" });
        var name = Loc.Format("Ribbon_Bead_Name", family, when, outcome);
        AutomationProperties.SetName(button, name);
        AutomationProperties.SetHelpText(button, name);
        AutomationProperties.SetItemStatus(button, outcome);
        ToolTipService.SetToolTip(button, name);
        button.Flyout = Details(family + " · " + kindName(bead.Kind), Loc.Format("Ribbon_Flyout_When", when), Loc.Format("Ribbon_Flyout_Outcome", outcome));
        SetLeft(button, cx - HitSize / 2);
        SetTop(button, TrackY - HitSize / 2);
        Children.Add(button);
        _items.Add(button);
    }

    // The small flyout of a bead or a hold: what, when, outcome. Every line can be selected and copied.
    private static Flyout Details(string what, string when, string outcome)
    {
        var panel = new StackPanel
        {
            Spacing = 4,
            MinWidth = 160,
            FlowDirection = Loc.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
            Children =
            {
                new TextBlock { Text = what, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, IsTextSelectionEnabled = true, TextWrapping = TextWrapping.Wrap },
                new TextBlock { Text = when, IsTextSelectionEnabled = true, TextWrapping = TextWrapping.Wrap },
                new TextBlock { Text = outcome, IsTextSelectionEnabled = true, TextWrapping = TextWrapping.Wrap },
            },
        };
        var flyout = new Flyout { Content = panel, ShouldConstrainToRootBounds = true };
        flyout.Opened += (_, _) => Motion.Fade(panel, 0, 1, 150, isOpen: true);
        return flyout;
    }

    // Left and Right move between beads in time order (mirrored in right to left), Home and End jump to the ends.
    private void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key is not (VirtualKey.Left or VirtualKey.Right or VirtualKey.Home or VirtualKey.End) || _items.Count == 0) return;
        var ordered = _items.OrderBy(b => GetLeft(b)).ToList();
        var at = ordered.FindIndex(b => b.FocusState != FocusState.Unfocused);
        if (at < 0) return;
        var rtl = FlowDirection == FlowDirection.RightToLeft;
        var next = e.Key switch
        {
            VirtualKey.Home => 0,
            VirtualKey.End => ordered.Count - 1,
            VirtualKey.Right => at + (rtl ? -1 : 1),
            _ => at + (rtl ? 1 : -1),
        };
        next = Math.Clamp(next, 0, ordered.Count - 1);
        e.Handled = true;
        ordered[next].Focus(FocusState.Keyboard);
    }

    public int ItemCount => _items.Count;

    // For the rendered-fit check: every label has the room it asked for.
    public IEnumerable<(string Name, double Needed, double Given)> Fit()
    {
        if (_nowText is not null)
        {
            _nowText.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
            yield return ("now chip", _nowText.DesiredSize.Width, _nowText.ActualWidth);
        }
        foreach (var l in _labels)
        {
            l.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
            yield return ("hour " + l.Text, l.DesiredSize.Width, l.ActualWidth);
        }
    }

    // The legend above the ribbon: glyph-only family colours with the family word, then skipped and on hold.
    public static StackPanel BuildLegend()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14, VerticalAlignment = VerticalAlignment.Center };
        void Item(UIElement shape, string text)
        {
            var label = new TextBlock { Text = text, FontSize = 12, Style = DpStyles.Secondary, VerticalAlignment = VerticalAlignment.Center, IsTextSelectionEnabled = true, TextWrapping = TextWrapping.NoWrap };
            row.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, Children = { shape, label } });
        }
        Ellipse Dot(string style)
        {
            var e = new Ellipse { Width = 10, Height = 10, Style = Res<Style>(style), VerticalAlignment = VerticalAlignment.Center };
            if (style == "DpBeadSkippedStyle") e.StrokeDashArray = Dashes();
            return e;
        }
        Item(Dot("DpBeadMoveStyle"), Loc.Get("Ribbon_Family_Move"));
        Item(Dot("DpBeadEyesStyle"), Loc.Get("Ribbon_Family_Eyes"));
        Item(Dot("DpBeadWaterStyle"), Loc.Get("Ribbon_Family_Water"));
        Item(Dot("DpBeadSkippedStyle"), Loc.Get("Ribbon_Legend_Skipped"));
        Item(new Border { Width = 16, Height = 10, Style = Res<Style>("DpRibbonSpanStyle"), VerticalAlignment = VerticalAlignment.Center }, Loc.Get("Ribbon_Legend_Hold"));
        return row;
    }

    private static T Res<T>(string key) => (T)Application.Current.Resources[key];
}
