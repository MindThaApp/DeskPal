using DeskPal.Core;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.Graphics;

namespace DeskPal;

// "Explore Desk Pal": a small guide window that stays beside the main window and walks through the app one stop at
// a time. The stops come from TourSteps and the position from TourFlow; this class only draws them. "Show me" opens
// the real page in the main window, so the tour always shows the live UI. Skip and Esc end it at any stop.
internal sealed class TourWindow : Window
{
    private const double ContentWidth = 500;
    private const double Pad = 24;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    private static TourWindow? _open;
    private static Action<string>? _navigate;

    // Set once by the app: how a stop's "Show me" reaches the main window (a page tag, optionally "settings#<heading>").
    public static void Configure(Action<string> navigate) => _navigate = navigate;

    // One tour at a time: a second request brings the open one forward.
    public static void Open(int start = 0)
    {
        if (OffscreenGate.Blocked("tour")) return;
        if (_open is { } w) { w.Activate(); return; }
        _open = new TourWindow(new TourFlow(start: start));
        _open.Closed += (_, _) => _open = null;
        _open.Activate();
    }

    // The capture run's tour (--debug-scene=tour:<step> in an --offscreen run): the same window, parked far off every monitor and
    // shown without being activated, so it never takes focus. Every other off-screen run still blocks the tour.
    public static void OpenForCapture(int start)
    {
        if (!AppData.OffScreen || _open is not null) return;
        _open = new TourWindow(new TourFlow(start: start));
        _open.Closed += (_, _) => _open = null;
        _open.AppWindow.Show(false);
        // A locked screen composes nothing, so the capture run asks for the window's own render: tour.png in the snapshot folder.
        var dir = Environment.GetEnvironmentVariable("DESKPAL_QA_SNAPSHOT_DIR");
        if (!string.IsNullOrWhiteSpace(dir))
        {
            var window = _open;
            var timer = new Microsoft.UI.Xaml.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                _ = QaSnapshot.SaveAsync(window._root, Path.Combine(Path.GetFullPath(dir), "tour.png"));
            };
            timer.Start();
        }
    }

    public static void CloseOpen()
    {
        if (_open is not { } w) return;
        _open = null;
        w.Quit();
    }

    private readonly TourFlow _flow;
    private readonly Grid _root = new() { Padding = new Thickness(Pad), RowSpacing = 14 };
    private readonly FontIcon _glyph = new() { FontSize = 26 };
    private readonly TextBlock _step = new() { Style = DpStyles.Secondary, FontSize = 12 };
    private readonly TextBlock _title = new() { FontSize = 24, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _body = new() { TextWrapping = TextWrapping.Wrap };
    private readonly StackPanel _dots = new() { Orientation = Orientation.Horizontal, Spacing = 5, Margin = new Thickness(0, 6, 0, 0) };
    private readonly Button _back, _next, _show, _skip;
    private readonly TextBlock _nextLabel = new();
    private readonly FontIcon _nextIcon = new() { Glyph = "", FontSize = 14 };
    private readonly Microsoft.UI.Dispatching.DispatcherQueueTimer _fitTimer;
    private bool _first = true;

    public TourWindow(TourFlow flow)
    {
        _flow = flow;
        Title = Loc.Get("Tour_Title");
        SystemBackdrop = new MicaBackdrop();

        _back = IconButton("", Loc.Get("Tour_Back"), Loc.Get("Tour_Back_Tip"));
        _show = IconButton("", Loc.Get("Tour_ShowMe"), Loc.Get("Tour_ShowMe_Tip"));
        _skip = IconButton("", Loc.Get("Tour_Skip"), Loc.Get("Tour_Skip_Tip"));
        Keys.Annotate(_skip, Loc.Get("Tour_Skip_Tip"), "Esc");
        _nextIcon.Glyph = "";
        AutomationProperties.SetAccessibilityView(_nextIcon, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        _next = new Button
        {
            Style = DpStyles.Primary,
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _nextLabel, _nextIcon } },
        };
        _back.Click += (_, _) => TickGuard.Run("tour-back", () => { _flow.Back(); Render(); });
        _next.Click += (_, _) => TickGuard.Run("tour-next", Advance);
        _show.Click += (_, _) => TickGuard.Run("tour-show", ShowMe);
        _skip.Click += (_, _) => TickGuard.Run("tour-skip", Skip);

        _glyph.Style = (Style)Application.Current.Resources["DpTourBadgeIconStyle"];
        _glyph.HorizontalAlignment = HorizontalAlignment.Center;
        _glyph.VerticalAlignment = VerticalAlignment.Center;
        var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        head.Children.Add(new Border
        {
            Width = 48, Height = 48, CornerRadius = new CornerRadius(24),
            Style = (Style)Application.Current.Resources["DpTourBadgeStyle"],
            Child = _glyph,
        });
        head.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _step, _dots } });

        // Skip on the left; Back, Show me and Next (the accent button) on the right.
        var buttons = new Grid { ColumnSpacing = 8 };
        buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (var i = 0; i < 3; i++) buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Place(buttons, _skip, 0);
        Place(buttons, _back, 2);
        Place(buttons, _show, 3);
        Place(buttons, _next, 4);

        for (var i = 0; i < 4; i++) _root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _root.Children.Add(head);
        Grid.SetRow(_title, 1);
        Grid.SetRow(_body, 2);
        Grid.SetRow(buttons, 3);
        _root.Children.Add(_title);
        _root.Children.Add(_body);
        _root.Children.Add(buttons);
        Content = _root;

        Appearance.Register(this, _root, Appearance.Role.Chrome);
        // Esc skips from anywhere in the window; Enter goes on unless a button has focus and uses it itself.
        Keys.Wire(_root, Skip, () => Keys.Invoke(_next));
        if (AppWindow.Presenter is OverlappedPresenter p) { p.IsMaximizable = false; p.IsMinimizable = false; p.IsResizable = false; p.IsAlwaysOnTop = !AppData.OffScreen; }

        Render();
        var dq = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
        _fitTimer = dq.CreateTimer();
        _fitTimer.Interval = TimeSpan.FromMilliseconds(200);
        _fitTimer.IsRepeating = false;
        _fitTimer.Tick += (_, _) => TickGuard.Run("tour-fit", Fit);
        _root.Loaded += (_, _) => _fitTimer.Start();
        Appearance.Applied += Refit;
        Closed += (_, _) =>
        {
            _fitTimer.Stop();
            Appearance.Applied -= Refit;
        };
    }

    private void Quit()
    {
        _fitTimer.Stop();
        try { Close(); } catch { }
    }

    private static void Place(Grid grid, UIElement e, int col)
    {
        Grid.SetColumn((FrameworkElement)e, col);
        grid.Children.Add(e);
    }

    private static Button IconButton(string glyph, string label, string tip)
    {
        var icon = new FontIcon { Glyph = glyph, FontSize = 14 };
        AutomationProperties.SetAccessibilityView(icon, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        var b = new Button
        {
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                Children = { icon, new TextBlock { Text = label } },
            },
        };
        ToolTipService.SetToolTip(b, tip);
        AutomationProperties.SetName(b, label);
        AutomationProperties.SetHelpText(b, tip);
        return b;
    }

    private void Advance()
    {
        _flow.Next();
        if (_flow.Ended) Close();
        else Render();
    }

    private void Skip()
    {
        _flow.Skip();
        Close();
    }

    private void ShowMe()
    {
        var step = _flow.Current;
        if (step.Page is null) return;
        var tag = step.SectionKey is not null ? step.Page + "#" + Loc.Get(step.SectionKey) : step.Section is not null ? step.Page + "#" + step.Section : step.Page;
        _navigate?.Invoke(tag);
    }

    private void Render()
    {
        var step = _flow.Current;
        _glyph.Glyph = step.Glyph;
        _step.Text = Loc.Format("Tour_Step", _flow.Index + 1, _flow.Count);
        _title.Text = Loc.Get("Tour_" + step.Id + "_Title");
        _body.Text = Loc.Get("Tour_" + step.Id + "_Body");
        _back.Visibility = _flow.IsFirst ? Visibility.Collapsed : Visibility.Visible;
        _show.Visibility = step.Page is null ? Visibility.Collapsed : Visibility.Visible;
        _nextLabel.Text = Loc.Get(_flow.IsLast ? "Tour_Done" : "Tour_Next");
        _nextIcon.Glyph = _flow.IsLast ? "" : "";
        Keys.Annotate(_next, _nextLabel.Text, "Enter");
        AutomationProperties.SetName(_next, _nextLabel.Text);
        AutomationProperties.SetHelpText(_next, _nextLabel.Text);
        _dots.Children.Clear();
        for (var i = 0; i < _flow.Count; i++)
            _dots.Children.Add(new Border
            {
                Width = 7, Height = 7, CornerRadius = new CornerRadius(4),
                Style = (Style)Application.Current.Resources[i == _flow.Index ? "DpTourDotActiveStyle" : "DpTourDotInactiveStyle"],
            });
        DispatcherQueue.TryEnqueue(() => TickGuard.Run("tour-fit", Fit));
    }

    private void Refit() => DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => TickGuard.Run("tour-fit", Fit));

    // Sized to its content at the current scale and text size, parked in the bottom-right corner of the work area so
    // the main window stays visible to its left.
    private void Fit()
    {
        try
        {
            var hwnd = Win32Interop.GetWindowFromWindowId(AppWindow.Id);
            var scale = Math.Max(1, GetDpiForWindow(hwnd) / 96.0);
            _root.Measure(new Size(ContentWidth, double.PositiveInfinity));
            var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Nearest).WorkArea;
            if (AppData.IsDebugRun && Environment.GetEnvironmentVariable("DESKPAL_DEBUG_WINPOS")?.Split(',') is [var px, var py]
                && int.TryParse(px, out var dx) && int.TryParse(py, out var dy))
                area = DisplayArea.GetFromPoint(new PointInt32(dx, dy), DisplayAreaFallback.Nearest).WorkArea;
            var w = (int)Math.Min(Math.Ceiling(ContentWidth * scale) + 2, area.Width);
            var h = (int)Math.Min(Math.Ceiling((_root.DesiredSize.Height + 56) * scale), area.Height);
            var x = area.X + area.Width - w - (int)(16 * scale);
            var y = area.Y + area.Height - h - (int)(16 * scale);
            if (!_first && AppWindow.Size.Width == w && Math.Abs(AppWindow.Size.Height - h) < 2) return;
            _first = false;
            // Capture runs park it beside the parked main window, far off every monitor.
            if (AppData.OffScreen) { AppWindow.MoveAndResize(new RectInt32(OffscreenMode.ParkX, OffscreenMode.ParkY + 40, w, h)); return; }
            AppWindow.MoveAndResize(new RectInt32(Math.Max(area.X, x), Math.Max(area.Y, y), w, h));
        }
        catch (Exception ex) { Logger.Log("tour fit failed: " + ex.Message); }
    }
}
