using DeskPal.Core;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.Graphics;

namespace DeskPal;

// The highlights of this release: a few cards, each with a link to its page. Opens once after an update and from About.
// The window is sized to its content (clamped to the work area), so every card and the button show without scrolling;
// the scroll viewer is only the fallback on small screens.
internal sealed class WhatsNewWindow : Window
{
    private const double ContentWidth = 560;
    private const double Pad = 28;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    private static WhatsNewWindow? _open;

    // One window at a time: a second request brings the open one forward.
    public static void Open(Action<string> navigate)
    {
        if (OffscreenGate.Blocked("what's new")) return;
        if (_open is { } w) { w.Activate(); return; }
        _open = new WhatsNewWindow(navigate);
        _open.Closed += (_, _) => _open = null;
        _open.Activate();
    }

    public static void CloseOpen()
    {
        if (_open is not { } w) return;
        _open = null;
        w.Quit();
    }

    private readonly StackPanel _cards = new() { Spacing = 10 };
    private readonly Grid _root = new() { Padding = new Thickness(Pad, 20, Pad, 20), RowSpacing = 16 };
    private readonly Button _done;
    private readonly Button _tour;
    private readonly TextBlock _title;
    private readonly Action<string> _navigate;
    private readonly Microsoft.UI.Dispatching.DispatcherQueueTimer _fitTimer;

    public WhatsNewWindow(Action<string> navigate)
    {
        _navigate = navigate;
        Title = Loc.Get("WhatsNew_Title");
        SystemBackdrop = new MicaBackdrop();

        _title = new TextBlock { Text = Loc.Get("WhatsNew_Title"), FontSize = 28, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
        WhatsNewGroup? group = null;
        foreach (var card in WhatsNewPlan.Cards)
        {
            if (group != card.Group)
            {
                group = card.Group;
                _cards.Children.Add(new TextBlock
                {
                    Text = Loc.Get(card.Group == WhatsNewGroup.Fixed ? "WhatsNew_Group_Fixed" : "WhatsNew_Group_New"),
                    FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                    FontSize = 16,
                    Margin = new Thickness(0, _cards.Children.Count == 0 ? 0 : 6, 0, 0),
                });
            }
            _cards.Children.Add(BuildCard(card.Key, card.Page));
        }
        _cards.Children.Add(new TextBlock { Text = Loc.Get("WhatsNew_Thanks"), TextWrapping = TextWrapping.Wrap, Style = DpStyles.Secondary, Margin = new Thickness(0, 4, 0, 0) });

        _done = new Button { Content = Loc.Get("WhatsNew_Done"), Style = DpStyles.Primary, HorizontalAlignment = HorizontalAlignment.Right };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(_done, Loc.Get("WhatsNew_Done"));
        _done.Click += (_, _) => Close();
        var tourIcon = new FontIcon { Glyph = "\uE82F", FontSize = 14 };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(tourIcon, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        var tour = new Button
        {
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                Children = { tourIcon, new TextBlock { Text = Loc.Get("Tour_Open") } },
            },
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        ToolTipService.SetToolTip(tour, Loc.Get("Tour_Open_Tip"));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(tour, Loc.Get("Tour_Open"));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(tour, Loc.Get("Tour_Open_Tip"));
        tour.Click += (_, _) => TickGuard.Run("whatsnew-tour", () => { TourWindow.Open(); Close(); });
        Grid.SetRow(tour, 2);
        _tour = tour;

        _root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        _root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var scroll = new ScrollViewer { Content = _cards, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Grid.SetRow(scroll, 1);
        Grid.SetRow(_done, 2);
        _root.Children.Add(_title);
        _root.Children.Add(scroll);
        _root.Children.Add(_done);
        _root.Children.Add(_tour);
        Content = _root;

        Appearance.Register(this, _root, Appearance.Role.Chrome);
        Keys.Wire(_root, Close, () => Keys.Invoke(_done));
        Keys.Annotate(_done, Loc.Get("WhatsNew_Done"), "Esc");
        if (AppWindow.Presenter is OverlappedPresenter p) { p.IsMaximizable = false; p.IsMinimizable = false; }

        Fit();
        // Text scaling and font loading settle after the first layout, so fit again once it has.
        var dq = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
        _fitTimer = dq.CreateTimer();
        _fitTimer.Interval = TimeSpan.FromMilliseconds(200);
        _fitTimer.IsRepeating = false;
        _fitTimer.Tick += (_, _) => TickGuard.Run("whatsnew-fit", Fit);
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

    private void Refit() => DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => TickGuard.Run("whatsnew-fit", Fit));

    private UIElement BuildCard(string key, string? page)
    {
        var stack = new StackPanel { Spacing = 4 };
        var title = Loc.Get(key + "_Title");
        stack.Children.Add(new TextBlock { Text = title, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        stack.Children.Add(new TextBlock { Text = Loc.Get(key + "_Body"), TextWrapping = TextWrapping.Wrap, Style = DpStyles.Secondary });
        if (page is not null)
        {
            var show = new HyperlinkButton { Style = DpStyles.Link, Content = Loc.Get("WhatsNew_ShowMe"), Padding = new Thickness(0), Margin = new Thickness(0, 4, 0, 0) };
            var showName = $"{Loc.Get("WhatsNew_ShowMe")}: {title}";
            var showTip = Loc.Format("WhatsNew_ShowMe_Tip", title);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(show, showName);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(show, showTip);
            ToolTipService.SetToolTip(show, showTip);
            show.Click += (_, _) => TickGuard.Run("whatsnew-show", () => { _navigate(page); Close(); });
            stack.Children.Add(show);
        }
        return new Border
        {
            Child = stack,
            Padding = new Thickness(16, 12, 16, 12),
            CornerRadius = Appearance.CardRadius,
            BorderThickness = new Thickness(1),
            Style = (Style)Application.Current.Resources["CardSurfaceStyle"],
        };
    }

    // Opens big enough for every card and the button at the current scale and text size, never past the work area.
    private void Fit()
    {
        try
        {
            var hwnd = Win32Interop.GetWindowFromWindowId(AppWindow.Id);
            var scale = Math.Max(1, GetDpiForWindow(hwnd) / 96.0);
            _root.Measure(new Size(ContentWidth + Pad * 2, double.PositiveInfinity));
            // The scroll viewer reports a small desired height, so add the cards' own height to the fixed rows.
            _cards.Measure(new Size(ContentWidth, double.PositiveInfinity));
            _title.Measure(new Size(ContentWidth, double.PositiveInfinity));
            _done.Measure(new Size(ContentWidth, double.PositiveInfinity));
            _tour.Measure(new Size(ContentWidth, double.PositiveInfinity));
            var dipH = 20 + _title.DesiredSize.Height + 16 + _cards.DesiredSize.Height + 16 + _done.DesiredSize.Height + 20 + 40;
            var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Nearest).WorkArea;
            // UI checks only: DESKPAL_DEBUG_WINPOS=x,y puts the window on the screen holding that point, off the owner's.
            if (AppData.IsDebugRun && Environment.GetEnvironmentVariable("DESKPAL_DEBUG_WINPOS")?.Split(',') is [var px, var py]
                && int.TryParse(px, out var dx) && int.TryParse(py, out var dy))
                area = DisplayArea.GetFromPoint(new PointInt32(dx, dy), DisplayAreaFallback.Nearest).WorkArea;
            var w = (int)Math.Min(Math.Ceiling((ContentWidth + Pad * 2) * scale), area.Width);
            var h = (int)Math.Min(Math.Ceiling(dipH * scale), area.Height);
            var current = AppWindow.Size;
            if (Math.Abs(current.Width - w) < 2 && Math.Abs(current.Height - h) < 2) return;
            var pos = AppWindow.Position;
            AppWindow.Resize(new SizeInt32(w, h));
            // Centre on first fit only (position still default), else keep the top-left and stay inside the work area.
            var x = Math.Clamp(first ? area.X + (area.Width - w) / 2 : pos.X, area.X, area.X + Math.Max(0, area.Width - w));
            var y = Math.Clamp(first ? area.Y + (area.Height - h) / 2 : pos.Y, area.Y, area.Y + Math.Max(0, area.Height - h));
            first = false;
            AppWindow.Move(new PointInt32(x, y));
        }
        catch (Exception ex) { Logger.Log("whats new fit failed: " + ex.Message); }
    }

    private bool first = true;
}
