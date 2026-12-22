using DeskPal.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Windows.System;

namespace DeskPal;

// The centred room switcher (Today, Bloop, Garden) that replaces the navigation pane. Each room is a RadioButton, so UI
// Automation sees a SelectionItem per room; the selected one sits on a card with a 3 px identity underline that glides
// along the settle curve (Motion). Left and Right move between rooms. RoomSwitcherState decides everything shown here.
internal sealed class RoomSwitcher : Grid
{
    private sealed record Segment(ShellRoom Room, Grid Host, RadioButton Button, FontIcon Icon, TextBlock Label);

    private readonly List<Segment> _segments = [];
    private readonly Border _indicator;
    private readonly TranslateTransform _slide = new();
    private readonly StackPanel _row;
    private RoomSwitcherState? _state;
    private Storyboard? _glide;

    public event Action<ShellRoom>? RoomInvoked;

    public RoomSwitcher()
    {
        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetAutomationId(this, ShellRoutes.SwitcherId);
        AutomationProperties.SetName(this, Loc.Get("Shell_Rooms_Name"));
        AutomationProperties.SetLandmarkType(this, AutomationLandmarkType.Navigation);

        var underline = new Border
        {
            Height = 3,
            CornerRadius = new CornerRadius(1.5),
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(10, 0, 10, 1),
            Style = Style("DpSwitcherUnderlineStyle"),
        };
        _indicator = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Stretch,
            CornerRadius = new CornerRadius(7),
            Style = Style("DpSwitcherIndicatorStyle"),
            BorderThickness = new Thickness(1),
            RenderTransform = _slide,
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed,
            Child = underline,
        };
        AutomationProperties.SetAccessibilityView(_indicator, AccessibilityView.Raw);

        _row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        foreach (var room in ShellRoutes.Rooms) _row.Children.Add(BuildSegment(room).Host);

        var inner = new Grid { Children = { _indicator, _row } };
        Children.Add(new Border
        {
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(3),
            BorderThickness = new Thickness(1),
            Style = Style("DpSwitcherTrackStyle"),
            Child = inner,
        });

        _row.SizeChanged += (_, _) => PlaceIndicator(animate: false);
        void OnAppearance() => TickGuard.Run("switcher-appearance", ApplyTextScale);
        Loaded += (_, _) => { Appearance.Applied -= OnAppearance; Appearance.Applied += OnAppearance; ApplyTextScale(); };
        Unloaded += (_, _) => Appearance.Applied -= OnAppearance;
        KeyDown += OnKeyDown;
    }

    private void ApplyTextScale()
    {
        var step = Appearance.TextStep;
        var size = Math.Max(8, 14 + step);
        var minHeight = 32 + 2 * Math.Max(0, step);
        foreach (var s in _segments)
        {
            s.Label.FontSize = size;
            s.Icon.FontSize = size;
            s.Button.MinHeight = minHeight;
        }
    }

    // Styles, not brushes: a style's ThemeResource resolves against the element's own theme (the window may differ from the app).
    private static Style Style(string key) => (Style)Application.Current.Resources[key];

    private Segment BuildSegment(ShellRoom room)
    {
        var info = RoomSwitcherState.RoomInfo[room];
        var icon = new FontIcon { Glyph = info.Glyph, FontSize = 14 };
        AutomationProperties.SetAccessibilityView(icon, AccessibilityView.Raw);
        var label = new TextBlock { Text = Loc.Get(info.LabelKey), FontSize = 14, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.NoWrap };
        var button = new RadioButton
        {
            GroupName = "DeskPalRooms",
            Style = (Style)Application.Current.Resources["DpRoomSegmentStyle"],
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { icon, label } },
        };
        AutomationProperties.SetAutomationId(button, ShellRoutes.RoomAutomationId(room));
        AutomationProperties.SetName(button, label.Text);
        AutomationProperties.SetAcceleratorKey(button, info.Shortcut);
        button.Click += (_, _) => TickGuard.Run("room-switch", () => RoomInvoked?.Invoke(room));
        // The tooltip sits on a host around the button: a disabled control shows no tooltip, and a locked room must say why.
        var host = new Grid { Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent), Children = { button } };
        var segment = new Segment(room, host, button, icon, label);
        _segments.Add(segment);
        return segment;
    }

    public void Apply(RoomSwitcherState state, bool animate)
    {
        _state = state;
        ApplyTextScale();
        foreach (var s in _segments)
        {
            var model = state.Segments.Single(m => m.Room == s.Room);
            s.Button.IsChecked = model.Selected;
            s.Button.IsEnabled = model.Enabled;
            s.Button.MinWidth = state.SegmentMinWidth;
            s.Button.Padding = new Thickness(state.SegmentPadding, 5, state.SegmentPadding, 6);
            s.Label.FontWeight = model.Selected ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal;
            s.Label.Style = Style(model.Selected ? "DpSwitcherSelectedTextStyle" : "DpSwitcherTextStyle");
            s.Icon.Style = Style(model.Selected ? "DpSwitcherSelectedIconStyle" : "DpSwitcherIconStyle");
            var tip = Loc.Get(model.TooltipKey);
            ToolTipService.SetToolTip(s.Host, $"{tip} ({model.Shortcut})");
            AutomationProperties.SetHelpText(s.Button, tip);
            AutomationProperties.SetItemStatus(s.Button, model.Enabled ? "" : tip);
        }
        var status = Loc.Format(state.StatusKey, Loc.Get(RoomSwitcherState.RoomInfo[state.Room].LabelKey));
        AutomationProperties.SetItemStatus(this, status);
        PlaceIndicator(animate);
    }

    // The selected room's card glides to its segment along the settle curve; with no room on screen (a surface is open)
    // it hides. Width and height snap, only the position moves (a compositor-friendly translate).
    private void PlaceIndicator(bool animate)
    {
        var selected = _state?.Selected is { } room ? _segments.FirstOrDefault(s => s.Room == room) : null;
        if (selected is null || selected.Host.ActualWidth <= 0)
        {
            _indicator.Visibility = selected is null ? Visibility.Collapsed : _indicator.Visibility;
            return;
        }
        var x = selected.Host.TransformToVisual(_row).TransformPoint(new Windows.Foundation.Point(0, 0)).X;
        _indicator.Width = selected.Host.ActualWidth;
        var wasShown = _indicator.Visibility == Visibility.Visible;
        _indicator.Visibility = Visibility.Visible;
        _glide?.Stop();
        _glide = null;
        var duration = Motion.Ms(250);
        if (!animate || !wasShown || duration == TimeSpan.Zero || Math.Abs(_slide.X - x) < 0.5)
        {
            _slide.X = x;
            return;
        }
        var glide = Motion.Settle(_slide.X, x, duration);
        Storyboard.SetTarget(glide, _slide);
        Storyboard.SetTargetProperty(glide, "X");
        _glide = new Storyboard { Children = { glide } };
        _glide.Completed += (_, _) => _slide.X = x;
        _glide.Begin();
    }

    // Left and Right move to the next room that can be opened (mirrored in right-to-left), like a tab strip.
    private void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key is not (VirtualKey.Left or VirtualKey.Right) || _state is null) return;
        var focused = _segments.FindIndex(s => s.Button.FocusState != FocusState.Unfocused);
        if (focused < 0) return;
        var step = (e.Key == VirtualKey.Right) ^ (FlowDirection == FlowDirection.RightToLeft) ? 1 : -1;
        for (var i = focused + step; i >= 0 && i < _segments.Count; i += step)
        {
            if (!_segments[i].Button.IsEnabled) continue;
            e.Handled = true;
            _segments[i].Button.Focus(FocusState.Keyboard);
            var room = _segments[i].Room;
            TickGuard.Run("room-switch-key", () => RoomInvoked?.Invoke(room));
            return;
        }
    }

    // For the rendered-fit check: every label fits its segment (no clipped text) at the current text size.
    public IEnumerable<(string Room, double Needed, double Given)> Fit()
    {
        foreach (var s in _segments)
        {
            s.Label.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
            yield return (s.Room.ToString(), s.Label.DesiredSize.Width, s.Label.ActualWidth);
        }
    }
}
