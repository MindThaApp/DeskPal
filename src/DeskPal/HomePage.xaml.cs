using System.Numerics;
using DeskPal.Core;
using DeskPal.Render;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace DeskPal;

// Everything the main window's pages need from the app.
public sealed record MainContext(
    NudgeScheduler Scheduler,
    SettingsHub Hub,
    Action<string> Navigate,
    Action ShowEyeCue,
    Action SaveState,
    MainWindowUi Ui);

public sealed partial class HomePage : Page, IDisposable
{
    private readonly MainContext _ctx;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(5) };
    private LiveViewport? _viewport;
    private bool _active;
    private bool _live;
    private string _style = "";
    private string _lookKey = "";
    private long _loadVersion;
    private int _debugPokes;
    private readonly Bloop2D _flat;
    private readonly BloopTouch _touch;
    private bool _debugGesturesStarted;
    private readonly DayRibbonView _ribbon = new();
    private readonly WeeklyTrendsView _trends;
    private readonly RotateTransform _hourHand = new() { CenterX = 46, CenterY = 46 };
    private readonly RotateTransform _minuteHand = new() { CenterX = 46, CenterY = 46 };
    private bool _narrow;
    private int _dockColumns;
    private (NudgeKind Kind, DateTimeOffset At)? _startNow;
    private double _lastRibbonWidth;

    public HomePage(MainContext ctx)
    {
        _ctx = ctx;
        InitializeComponent();
        _flat = new Bloop2D(Avatar, Stage, () => _style, 640);
        _touch = new BloopTouch(Stage, CurrentReactor);
        _trends = new WeeklyTrendsView(ctx, accentCta: false);
        TrendsHost.Content = _trends;
        HourHand.RenderTransform = _hourHand;
        MinuteHand.RenderTransform = _minuteHand;
        RibbonHost.Content = _ribbon;
        LegendHost.Content = DayRibbonView.BuildLegend();
        RibbonTitle.Text = Loc.Get("Ribbon_Title");
        DeskLabel.Text = Loc.Get("Today_DeskLabel");
        MoveWord.Text = Loc.Get("Ribbon_Family_Move");
        EyesWord.Text = Loc.Get("Ribbon_Family_Eyes");
        WaterWord.Text = Loc.Get("Ribbon_Family_Water");
        AutomationProperties.SetName(Dock, Loc.Get("Today_Dock_Name"));
        AutomationProperties.SetName(RingsGrid, Loc.Get("Home_TodayHeader.Text"));

        SetDock(StretchButton, "\uE945", Loc.Get("Home_StretchNow.Content"));
        SetDock(EyeButton, "\uE7B3", Loc.Get("Home_EyeNow.Content"));
        SetDock(GlassButton, "\uE710", Loc.Format("Today_DockGlass", WaterTracking.GlassMl));
        UpdateSoundButton();
        ToolTipService.SetToolTip(StretchButton, Loc.Get("Quick_Tile_Stretch_Tip"));
        AutomationProperties.SetName(StretchButton, Loc.Get("Home_StretchNow.Content"));
        AutomationProperties.SetHelpText(StretchButton, Loc.Get("Quick_Tile_Stretch_Tip"));
        ToolTipService.SetToolTip(EyeButton, Loc.Get("Quick_Tile_Eye_Tip"));
        AutomationProperties.SetName(EyeButton, Loc.Get("Home_EyeNow.Content"));
        AutomationProperties.SetHelpText(EyeButton, Loc.Get("Quick_Tile_Eye_Tip"));
        var glassTip = Loc.Format("Quick_WaterAdd_Tip", WaterTracking.GlassMl);
        ToolTipService.SetToolTip(GlassButton, glassTip);
        AutomationProperties.SetName(GlassButton, Loc.Format("Today_DockGlass", WaterTracking.GlassMl));
        AutomationProperties.SetHelpText(GlassButton, glassTip);
        ToolTipService.SetToolTip(WaterAdd, glassTip);
        AutomationProperties.SetName(WaterAdd, glassTip);
        AutomationProperties.SetHelpText(WaterAdd, glassTip);
        ToolTipService.SetToolTip(LastWeekLink, Loc.Get("Home_LastWeekLink_Tip"));
        AutomationProperties.SetName(LastWeekLink, Loc.Get("Home_LastWeekLink.Content"));
        AutomationProperties.SetHelpText(LastWeekLink, Loc.Get("Home_LastWeekLink_Tip"));
        ToolTipService.SetToolTip(RecapDismiss, Loc.Get("Home_RecapDismiss_Tip"));
        AutomationProperties.SetName(RecapDismiss, Loc.Get("Home_RecapDismiss.Content"));
        AutomationProperties.SetHelpText(RecapDismiss, Loc.Get("Home_RecapDismiss_Tip"));
        WaterUndo.Content = Loc.Get("Today_WaterUndo");
        ToolTipService.SetToolTip(WaterUndo, Loc.Get("Quick_WaterUndo_Tip"));
        AutomationProperties.SetName(WaterUndo, Loc.Get("Today_WaterUndo"));
        AutomationProperties.SetHelpText(WaterUndo, Loc.Get("Quick_WaterUndo_Tip"));
        WaterOffText.Text = Loc.Get("Today_WaterOff");
        WaterOnLink.Content = Loc.Get("Today_WaterOn");
        AutomationProperties.SetName(WaterOnLink, Loc.Get("Today_WaterOn"));
        StartNowButton.Content = Loc.Get("Today_StartNow");
        AutomationProperties.SetName(StartNowButton, Loc.Get("Today_StartNow"));
        ConfigureStatusBars();
        ShowCrashNotice();
        ShowDiscoverTip();
        WrapButtonLabel(RecapDismiss);
        WrapButtonLabel(StartNowButton);
        WrapButtonLabel(NextUpResumeButton);
        WrapButtonLabel(NextUpSettingsButton);
        _timer.Tick += (_, _) => TickGuard.Run("home-refresh", Refresh);
        Loaded += (_, _) =>
        {
            _ctx.Hub.Changed -= OnHubChanged;
            _ctx.Hub.Changed += OnHubChanged;
            _ctx.Scheduler.Event -= OnSchedulerEvent;
            _ctx.Scheduler.Event += OnSchedulerEvent;
            UpdateSoundButton();
            UpdateResponsiveLayout();
        };
        Unloaded += (_, _) =>
        {
            _ctx.Hub.Changed -= OnHubChanged;
            _ctx.Scheduler.Event -= OnSchedulerEvent;
        };
        SizeChanged += (_, _) => UpdateResponsiveLayout();
        Scroller.SizeChanged += (_, _) => UpdateResponsiveLayout();
        SceneCard.SizeChanged += (_, _) => LayoutScene();
        RibbonScroller.SizeChanged += (_, _) => TickGuard.Run("ribbon-size", () => RefreshRibbon(force: true));
        RibbonCard.SizeChanged += (_, _) => TickGuard.Run("ribbon-card", UpdateRootMinHeight);
    }

    // A dock button: an icon and a short label; the explanation is the tooltip and the automation help text.
    private static void SetDock(Button button, string glyph, string text)
    {
        var icon = new FontIcon { Glyph = glyph, FontSize = 14 };
        AutomationProperties.SetAccessibilityView(icon, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        var label = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        button.Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Center, Children = { icon, label } };
        button.MinHeight = 36;
    }

    private void OnSchedulerEvent(SchedulerEvent e)
    {
        // A break was answered, a hold began or ended: the ribbon and the rings follow at once.
        if (_active) DispatcherQueue.TryEnqueue(() => TickGuard.Run("home-scheduler", Refresh));
    }

    private static void WrapButtonLabel(Button button)
    {
        if (button.Content is string text && !string.IsNullOrEmpty(text))
            button.Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
    }

    // Wide: stage and ribbon on the left, the 340 px day column on the right. Below 900 px the day column drops under the stage,
    // the ribbon scrolls sideways with Now kept in view, and the dock is a 2 x 2 block.
    private void UpdateResponsiveLayout()
    {
        var width = ActualWidth;
        if (width <= 0) return;
        _narrow = width < RoomSwitcherState.NarrowBelow;
        Root.Padding = _narrow ? new Thickness(14, 2, 14, 12) : new Thickness(16, 2, 16, 14);
        Root.ColumnSpacing = _narrow ? 0 : 16;
        DayColumnDef.Width = _narrow ? new GridLength(0) : new GridLength(340);
        StageRowDef.Height = _narrow ? GridLength.Auto : new GridLength(1, GridUnitType.Star);
        DayColumn.ColumnSpacing = _narrow ? 12 : 0;
        DayColumn2Def.Width = _narrow ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        if (_narrow)
        {
            Root.Height = double.NaN;
            Place(RibbonCard, 1, 0, 2, 1);
            Place(DayScroller, 2, 0, 2, 1);
            DayScroller.VerticalScrollMode = ScrollMode.Disabled;
            DayScroller.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
            Grid.SetColumnSpan(SceneCard, 2);
            Place(NextCard, 1, 0, 1, 1);
            Place(RingsCard, 1, 1, 1, 1);
            Place(StreakCard, 2, 0, 2, 1);
            Place(RecapCard, 3, 0, 2, 1);
            Place(TrendsHost, 4, 0, 2, 1);
        }
        else
        {
            var viewport = Scroller.ViewportHeight > 0 ? Scroller.ViewportHeight : ActualHeight;
            Root.Height = viewport > 0 ? viewport : double.NaN;
            Place(DayScroller, 0, 1, 1, 2);
            Place(RibbonCard, 1, 0, 1, 1);
            DayScroller.VerticalScrollMode = ScrollMode.Auto;
            // Always shown when the column scrolls, so a card cut at the bottom of the window reads as "more below", not as cut off.
            DayScroller.VerticalScrollBarVisibility = ScrollBarVisibility.Visible;
            DayScroller.Loaded -= ShowDayBar;
            DayScroller.Loaded += ShowDayBar;
            ShowDayBar(null, null);
            Grid.SetColumnSpan(SceneCard, 1);
            Place(NextCard, 1, 0, 2, 1);
            Place(RingsCard, 2, 0, 2, 1);
            Place(StreakCard, 3, 0, 2, 1);
            Place(RecapCard, 4, 0, 2, 1);
            Place(TrendsHost, 5, 0, 2, 1);
        }
        RefreshRibbon(force: true);
    }

    private static void Place(FrameworkElement e, int row, int column, int columnSpan, int rowSpan)
    {
        Grid.SetRow(e, row);
        Grid.SetColumn(e, column);
        Grid.SetColumnSpan(e, columnSpan);
        Grid.SetRowSpan(e, rowSpan);
    }

    // The scene adapts to the room it has. Bloop stays at 320 px (the 3D stage is built for it) at the bottom centre, standing
    // on the desk. The greeting, the one status line and the dock sit above the wall art at the top left: the dock is a row of
    // four equal buttons when every label fits whole, and a 2 x 2 block when it does not or the window is narrow. The window,
    // shelf, clock and lamp appear as width allows (none in high contrast). The scene is never shorter than its text plus Bloop.
    private void LayoutScene()
    {
        var w = SceneCard.ActualWidth;
        if (w <= 0) return;
        var art = !HighContrastOn();
        Art.Visibility = art ? Visibility.Visible : Visibility.Collapsed;
        var rich = w >= 860;
        WindowArt.Visibility = rich ? Visibility.Visible : Visibility.Collapsed;
        ShelfArt.Visibility = rich ? Visibility.Visible : Visibility.Collapsed;
        LampArt.Visibility = w >= 700 ? Visibility.Visible : Visibility.Collapsed;
        MugArt.Visibility = w >= 520 ? Visibility.Visible : Visibility.Collapsed;
        MugArt.Margin = new Thickness(40, 0, 0, Desk.Height - 10);
        LampArt.Margin = new Thickness(0, 0, 34, Desk.Height - 10);
        DeskLabel.Visibility = w >= 560 ? Visibility.Visible : Visibility.Collapsed;
        StageCanvas.Margin = new Thickness(0, 0, 0, Desk.Height - 54);
        SceneText.MaxWidth = Math.Max(240, Math.Min(w - 56 - (art && rich ? 200 : 0), 620));
        var natural = DockNaturalWidths();
        var columns = DockLayout.Columns(_narrow, SceneText.MaxWidth, natural);
        LayoutDock(columns);
        // Four equal buttons, as wide as the widest label needs (never wider than the text block).
        var cell = natural.Count == 0 ? 0 : Math.Ceiling(natural.Max());
        Dock.Width = cell <= 0 ? double.NaN : Math.Min(SceneText.MaxWidth, columns * cell + (columns - 1) * DockLayout.Gap);
        SceneText.Measure(new Windows.Foundation.Size(SceneText.MaxWidth, double.PositiveInfinity));
        PlaceClock(w, rich && art, SceneText.Margin.Left + Math.Max(SceneText.DesiredSize.Width, double.IsNaN(Dock.Width) ? 0 : Dock.Width), SceneText.Margin.Top + SceneText.DesiredSize.Height);
        // Bloop's picture has about 70 px of empty headroom, so the text block may reach into the top of the stage.
        var need = Math.Ceiling(SceneText.DesiredSize.Height) + 22 + 8 + (320 - 70) + (Desk.Height - 54);
        if (Math.Abs(StageRowDef.MinHeight - need) > 0.5 || Math.Abs(SceneCard.MinHeight - need) > 0.5)
        {
            StageRowDef.MinHeight = need;
            SceneCard.MinHeight = need;
        }
        UpdateRootMinHeight();
    }

    // The wall clock sits top right beside the window. When the text block reaches it, it moves below the dock; when it then
    // would sit on Bloop, it is left out (it is only a picture).
    private void PlaceClock(double cardWidth, bool visible, double textRight, double textBottom)
    {
        const double size = 92, windowSide = 232;
        var left = cardWidth - windowSide - size;
        var top = 36d;
        if (left < textRight + 16)
        {
            top = textBottom + 14;
            if (left < cardWidth / 2 + 110) visible = false;
        }
        ClockArt.Margin = new Thickness(0, top, windowSide, 0);
        ClockArt.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
    }

    private IReadOnlyList<double> DockNaturalWidths()
    {
        var widths = new List<double>();
        foreach (var b in new[] { StretchButton, EyeButton, GlassButton, SoundButton })
        {
            if (b.Content is not FrameworkElement content) continue;
            content.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
            widths.Add(content.DesiredSize.Width + b.Padding.Left + b.Padding.Right + 2);
        }
        return widths;
    }

    // The room is never shorter than the scene plus the ribbon (the page scrolls instead); a tall window gives the scene the rest.
    private void UpdateRootMinHeight()
    {
        if (_narrow) { Root.MinHeight = 0; return; }
        var min = StageRowDef.MinHeight + RibbonCard.ActualHeight + Root.RowSpacing + Root.Padding.Top + Root.Padding.Bottom;
        if (Math.Abs(Root.MinHeight - min) > 0.5) Root.MinHeight = min;
    }

    // ---- sections (Ctrl+1 the stage, Ctrl+2 the day column) ----

    public void ShowSection(string? section)
    {
        if (section == "day-column" || section == "ribbon")
        {
            if (_narrow)
            {
                var target = section == "ribbon" ? (FrameworkElement)RibbonCard : DayScroller;
                var y = target.TransformToVisual(Root).TransformPoint(new Windows.Foundation.Point(0, 0)).Y;
                Scroller.ChangeView(null, Math.Max(0, y - 8), null, disableAnimation: !Motion.Enabled);
            }
            else DayScroller.ChangeView(null, 0, null, disableAnimation: !Motion.Enabled);
            if (!AppData.OffScreen) (StartNowButton.Visibility == Visibility.Visible && StartNowButton.IsEnabled ? StartNowButton : (Control)WaterAdd).Focus(FocusState.Programmatic);
        }
        else
        {
            Scroller.ChangeView(null, 0, null, disableAnimation: !Motion.Enabled);
            DayScroller.ChangeView(null, 0, null, disableAnimation: !Motion.Enabled);
        }
    }

    // The scroll bar of the day column in its full (not auto-hiding thin) state, so "more below" shows without hovering.
    private void ShowDayBar(object? sender, RoutedEventArgs? e)
    {
        static void Walk(DependencyObject parent)
        {
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is Microsoft.UI.Xaml.Controls.Primitives.ScrollBar { Orientation: Orientation.Vertical } bar) VisualStateManager.GoToState(bar, "MouseIndicatorFull", false);
                else Walk(child);
            }
        }
        Walk(DayScroller);
    }

    // Scrolls the day column (the whole room when narrow) to its end, through the scroll viewer's own call, and says where it ended:
    // the capture run uses it to show the bottom cards, and logs that the column really scrolls.
    public string ScrollDayColumnToEnd()
    {
        var target = _narrow ? Scroller : DayScroller;
        target.UpdateLayout();
        target.ChangeView(null, target.ScrollableHeight, null, disableAnimation: true);
        if (!_narrow) ShowDayBar(null, null);
        return $"{(_narrow ? "room" : "day column")} scrolls {target.ScrollableHeight:F0} px, viewport {target.ViewportHeight:F0}, bar {target.ComputedVerticalScrollBarVisibility}";
    }

    // The three rings' values, for the capture log: a ring that is not full has a partial arc in a real window, even when the
    // locked-screen fallback render (which cannot draw a ProgressRing) shows it as a circle.
    public string RingValues() => $"rings (value of goal) move {MoveRing.Value:0.##}/{MoveRing.Maximum:0.##} eyes {EyesRing.Value:0.##}/{EyesRing.Maximum:0.##} water {WaterRing.Value:0.##}/{WaterRing.Maximum:0.##}";

    // ---- fit (capture and test runs): a piece of the room that needs more room than it got is reported as CLIPPED ----

    public sealed record FitRow(string Name, bool Clipped, string Detail);

    public IReadOnlyList<FitRow> Fit()
    {
        var rows = new List<FitRow>();
        void Check(string name, FrameworkElement? e, FrameworkElement container)
        {
            if (e is null || e.ActualWidth <= 0 || e.ActualHeight <= 0 || container.ActualWidth <= 0) return;
            for (DependencyObject? o = e; o is not null; o = VisualTreeHelper.GetParent(o))
                if (o is UIElement { Visibility: Visibility.Collapsed }) return;
            var r = e.TransformToVisual(container).TransformBounds(new Windows.Foundation.Rect(0, 0, e.ActualWidth, e.ActualHeight));
            var bad = r.Left < -1.5 || r.Right > container.ActualWidth + 1.5;
            rows.Add(new FitRow(name, bad, $"{r.Left:F0}..{r.Right:F0}/{container.ActualWidth:F0}"));
        }
        Check("greeting", GreetingText, SceneCard);
        Check("status", StatusPill, SceneCard);
        foreach (var (n, b) in new[] { ("dock-stretch", StretchButton), ("dock-eye", EyeButton), ("dock-glass", GlassButton), ("dock-sound", SoundButton) })
        {
            Check(n, b, SceneCard);
            if (b.Content is FrameworkElement inner) Check(n + "-label", inner, b);
        }
        // The text block must stay clear of the desk and of Bloop's head.
        if (SceneText.ActualHeight > 0 && SceneCard.ActualHeight > 0)
        {
            var t = SceneText.TransformToVisual(SceneCard).TransformBounds(new Windows.Foundation.Rect(0, 0, SceneText.ActualWidth, SceneText.ActualHeight));
            var bad = t.Bottom > SceneCard.ActualHeight - Desk.ActualHeight + 1.5;
            var s = StageCanvas.TransformToVisual(SceneCard).TransformBounds(new Windows.Foundation.Rect(0, 0, 320, 320));
            bad |= t.Bottom > s.Top + 70;
            rows.Add(new FitRow("scene-text", bad, $"bottom {t.Bottom:F0} stage top {s.Top:F0}"));
        }
        foreach (var (n, e) in new (string, FrameworkElement)[] { ("next-title", NextTitle), ("next-then", HoldsText), ("ring-move", MoveTile), ("ring-eyes", EyesTile), ("ring-water", WaterCard),
                     ("ring-score", DailyScoreText), ("streak", StreakOverall), ("streak-goals", StreakGoals), ("water-note", WaterNoteRow), ("start-now", StartNowButton), ("resume", NextUpResumeButton) })
            Check(n, e, DayColumn);
        foreach (var (n, e) in new (string, FrameworkElement)[] { ("ribbon-line", RibbonLine), ("ribbon-title", RibbonTitle), ("ribbon-legend", LegendHost) })
            Check(n, e, RibbonCard);
        // The ribbon's own labels: each has the room it asked for.
        rows.Add(new FitRow("ribbon", _ribbon.Fit().Any(f => f.Needed > f.Given + 1.5), $"beads {_ribbon.ItemCount}"));
        return rows;
    }

    private static bool HighContrastOn()
    {
        try { return new Windows.UI.ViewManagement.AccessibilitySettings().HighContrast; }
        catch { return false; }
    }

    private void LayoutDock(int columns)
    {
        if (columns == _dockColumns) return;
        _dockColumns = columns;
        Dock.ColumnDefinitions.Clear();
        Dock.RowDefinitions.Clear();
        for (var c = 0; c < columns; c++) Dock.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (var r = 0; r < 4 / columns; r++) Dock.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var buttons = new Button[] { StretchButton, EyeButton, GlassButton, SoundButton };
        for (var i = 0; i < buttons.Length; i++)
        {
            Grid.SetRow(buttons[i], i / columns);
            Grid.SetColumn(buttons[i], i % columns);
        }
    }

    private void OnHubChanged()
    {
        UpdateSoundButton();
        if (_active) TickGuard.Run("home-settings", () => { Refresh(); _ = LoadStyleAsync(); });
    }

    public void Dispose()
    {
        _ctx.Hub.Changed -= OnHubChanged;
        _timer.Stop();
        _viewport?.Dispose();
        _viewport = null;
    }

    // Shown once to a user whose old "ask first" crash setting moved to On: the same pre-ticked option, no focus taken.
    private void ShowCrashNotice()
    {
        var s = _ctx.Hub.Settings;
        if (!s.CrashNoticePending) return;
        var panel = new StackPanel { Spacing = 6 };
        panel.Children.Add(new TextBlock { Text = Loc.Get("Crash_NoticeTitle"), FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(CrashConsentUi.Build(_ctx.Hub, () => _ctx.Navigate("settings#" + Loc.Get("Settings_Section_Privacy"))));
        var done = new Button { Content = Loc.Get("Crash_NoticeDone"), HorizontalAlignment = HorizontalAlignment.Left };
        AutomationProperties.SetName(done, Loc.Get("Crash_NoticeDone"));
        var card = new Border
        {
            Padding = new Thickness(16),
            CornerRadius = Appearance.CardRadius,
            BorderThickness = new Thickness(1),
            Style = (Style)Application.Current.Resources["CardSurfaceStyle"],
            Child = panel,
        };
        done.Click += (_, _) =>
        {
            s.CrashNoticePending = false;
            _ctx.Hub.Commit(false);
            DayBars.Children.Remove(card);
        };
        panel.Children.Add(done);
        DayBars.Children.Insert(Math.Min(1, DayBars.Children.Count), card);
    }

    // Called when the page is on screen and the window is showing; false lets the 3D surface go to sleep.
    public void SetActive(bool active)
    {
        if (_active == active) return;
        _active = active;
        if (active)
        {
            Refresh();
            _timer.Start();
            _ = LoadStyleAsync();
        }
        else
        {
            _timer.Stop();
            _viewport?.Hide();
        }
    }

    private string CurrentStyle => AppData.Debug3D ? "3d" : _ctx.Hub.Settings.AvatarStyle;

    private void Refresh()
    {
        var s = _ctx.Scheduler;
        var now = TimeProvider.System.GetLocalNow();
        GreetingText.Text = HomeInfo.Greeting(DateTime.Now.Hour);
        var day = HomeInfo.Day(s, _ctx.Hub.Settings, now);
        NextText.Text = HomeInfo.StatusLine(day, now);
        ToolTipService.SetToolTip(NextText, day.MoreHolds > 0 ? HomeInfo.MoreHoldsTooltip(day) : null);
        DailyScoreText.Text = Loc.Format("Home_DailyScoreValue", s.DailyComplianceScore);
        ApplyBreakButton(StretchButton, day.StretchNow, "Quick_Tile_Stretch_Tip");
        ApplyBreakButton(EyeButton, day.EyeBreakNow, "Quick_Tile_Eye_Tip");
        RefreshScene(now);
        RefreshNextUp(s, day, now);
        // One action under the status line: Resume, End focus, Open settings or Change hours.
        var action = day.Resume.Visible ? day.Resume : day.EndFocus.Visible ? day.EndFocus : day.SettingsAction;
        _nextUpEndsFocus = day.EndFocus.Visible && !day.Resume.Visible;
        NextUpResumeButton.Visibility = day.Resume.Visible || day.EndFocus.Visible ? Visibility.Visible : Visibility.Collapsed;
        NextUpResumeButton.Style = day.Resume.IsPrimary || day.EndFocus.IsPrimary ? DpStyles.Primary : (Style)Application.Current.Resources["DefaultButtonStyle"];
        if (NextUpResumeButton.Visibility == Visibility.Visible)
        {
            var label = Loc.Get(action.LabelKey ?? "Common_Resume");
            NextUpResumeButton.Content = label;
            WrapButtonLabel(NextUpResumeButton);
            AutomationProperties.SetName(NextUpResumeButton, label);
        }
        NextUpSettingsButton.Visibility = day.SettingsAction.Visible ? Visibility.Visible : Visibility.Collapsed;
        if (day.SettingsAction.Visible)
        {
            _settingsTarget = day.Kind == DayKind.OutsideHours ? "settings#" + Loc.Get("Settings_Section_WorkingHours") : "settings";
            var label = Loc.Get(day.SettingsAction.LabelKey ?? "Home_OpenSettings.Content");
            NextUpSettingsButton.Content = label;
            WrapButtonLabel(NextUpSettingsButton);
            AutomationProperties.SetName(NextUpSettingsButton, label);
        }
        LayoutNextUpActions();
        RefreshStatusBars();
        RefreshRings(s);
        RefreshWater();
        RefreshStreaks(s);
        RefreshRibbon(force: false);
        _trends.Refresh(s.WeeklyTrends());
    }

    // The window, the clock and the lamp follow the time of day. Art colours: the sky is the mascot's, never the theme's.
    private void RefreshScene(DateTimeOffset now)
    {
        var phase = DeskScene.Phase(now.Hour);
        var (left, right, body, cloud) = phase switch
        {
            SkyPhase.Day => ("#A9CDF3", "#BBD8F7", "#FFD66B", "#CCFFFFFF"),
            SkyPhase.Evening => ("#F0B49A", "#F7C9A6", "#FFB45E", "#99FFFFFF"),
            _ => ("#2D3F63", "#33476E", "#F2F0FF", "#33FFFFFF"),
        };
        SkyLeft.Fill = Brush(left);
        SkyRight.Fill = Brush(right);
        SunMoon.Fill = Brush(body);
        SunMoon.VerticalAlignment = phase == SkyPhase.Evening ? VerticalAlignment.Bottom : VerticalAlignment.Top;
        SunMoon.Margin = phase == SkyPhase.Evening ? new Thickness(0, 0, 18, 22) : new Thickness(0, 16, 14, 0);
        CloudA.Background = Brush(cloud);
        CloudB.Background = Brush(cloud);
        var (hour, minute) = DeskScene.ClockAngles(TimeOnly.FromDateTime(now.LocalDateTime));
        _hourHand.Angle = hour;
        _minuteHand.Angle = minute;
    }

    private static Microsoft.UI.Xaml.Media.SolidColorBrush Brush(string hex)
    {
        var h = hex.TrimStart('#');
        var a = h.Length == 8 ? Convert.ToByte(h[..2], 16) : (byte)255;
        var o = h.Length == 8 ? 2 : 0;
        return new(Windows.UI.Color.FromArgb(a, Convert.ToByte(h.Substring(o, 2), 16), Convert.ToByte(h.Substring(o + 2, 2), 16), Convert.ToByte(h.Substring(o + 4, 2), 16)));
    }

    // Next up: the scheduler's next break (what and when), the one after it, and Start now for it.
    private void RefreshNextUp(NudgeScheduler s, DayState day, DateTimeOffset now)
    {
        var next = s.NextDue;
        _startNow = next;
        if (next is { } nd)
        {
            NextTitle.Text = Loc.Format("Home_NextAt", KindLabel(nd.Kind), RegionTime.DayAndTime(nd.At, now));
            var eyes = nd.Kind == NudgeKind.Eyes;
            NextGlyph.Glyph = eyes ? "\uE7B3" : "\uE945";
            NextGlyph.Style = (Style)Application.Current.Resources[eyes ? "DpFamilyEyesIconStyle" : "DpFamilyMoveIconStyle"];
            var then = _lastRibbon?.Beads.Where(b => b.State == BeadState.Upcoming && b.At > nd.At && b.Family != RibbonFamily.Water).OrderBy(b => b.At).FirstOrDefault();
            HoldsText.Text = then is null ? "" : Loc.Format("Today_ThenAt", HomeInfo.KindName(then.Kind), RegionTime.DayAndTime(then.At, now));
            HoldsText.Visibility = then is null ? Visibility.Collapsed : Visibility.Visible;
            StartNowButton.Visibility = Visibility.Visible;
            ApplyBreakButton(StartNowButton, eyes ? day.EyeBreakNow : day.StretchNow, "Today_StartNow_Tip");
            AutomationProperties.SetName(StartNowButton, Loc.Get("Today_StartNow") + ", " + KindLabel(nd.Kind));
        }
        else
        {
            NextTitle.Text = Loc.Get("Home_NextNothing");
            NextGlyph.Glyph = "\uE823";
            NextGlyph.Style = DpStyles.SecondaryIcon;
            HoldsText.Visibility = Visibility.Collapsed;
            StartNowButton.Visibility = Visibility.Collapsed;
        }
        NextUpActionsRow.Visibility = StartNowButton.Visibility == Visibility.Visible || day.Resume.Visible || day.EndFocus.Visible || day.SettingsAction.Visible
            ? Visibility.Visible : Visibility.Collapsed;
    }

    // The actions of the Next up card fill two equal columns, row by row, whichever of them are shown.
    private void LayoutNextUpActions()
    {
        var i = 0;
        foreach (var b in new[] { StartNowButton, NextUpResumeButton, NextUpSettingsButton })
        {
            if (b.Visibility != Visibility.Visible) continue;
            Grid.SetRow(b, i / 2);
            Grid.SetColumn(b, i % 2);
            i++;
        }
    }

    private static string KindLabel(NudgeKind kind) => Loc.Get(kind switch { NudgeKind.Eyes => "Home_Kind_Eyes", NudgeKind.Walk => "Home_Kind_Walk", _ => "Home_Kind_Stretch" });

    private DayRibbon? _lastRibbon;

    // The day ribbon: the model from the scheduler's log, drawn across the card; Now kept in view when it scrolls.
    private void RefreshRibbon(bool force)
    {
        var s = _ctx.Scheduler;
        var settings = _ctx.Hub.Settings;
        var now = TimeProvider.System.GetLocalNow();
        var hours = settings.WorkingHours;
        TimeSpan? Every(NudgeKind k) => settings.IsScheduled(k) ? settings.IntervalFor(k) : null;
        var input = new DayRibbonInput(
            now,
            Array.IndexOf(hours.Days, now.DayOfWeek) >= 0,
            hours.Start, hours.End,
            s.BreakLog, s.HoldSpansToday,
            Every(NudgeKind.Stretch), Every(NudgeKind.Eyes),
            settings.Water == WaterMode.Hourly ? TimeSpan.FromMinutes(DeskPalSettings.HourlyWaterMinutes) : null,
            s.NextDue, s.NextWorkStart(now),
            Enum.GetValues<NudgeKind>().Any(settings.IsScheduled));
        var model = DayRibbon.Evaluate(input, t => RegionTime.Short(t), k => HomeInfo.KindName(k));
        _lastRibbon = model;
        RibbonLine.Text = Loc.Format(model.LineKey, model.LineArgs.Cast<object>().ToArray());
        var available = RibbonScroller.ActualWidth;
        if (available <= 0) return;
        var hoursSpan = Math.Max(1, (model.DayEnd - model.DayStart).TotalHours);
        var track = Math.Max(available - DayRibbonView.PadX * 2 - 4, hoursSpan * (_narrow ? 110 : 60));
        var width = track + DayRibbonView.PadX * 2;
        var widthChanged = Math.Abs(width - _lastRibbonWidth) > 1;
        _lastRibbonWidth = width;
        _ribbon.Apply(model, track, k => HomeInfo.KindName(k));
        LegendHost.Visibility = RibbonCard.ActualWidth >= 660 ? Visibility.Visible : Visibility.Collapsed;
        RibbonScroller.HorizontalScrollMode = width > available + 1 ? ScrollMode.Auto : ScrollMode.Disabled;
        if (width > available + 1 && (force || widthChanged)) KeepNowInView();
    }

    // The ribbon scrolls sideways when it is wider than its card; Now stays visible (centred when it is off screen).
    private void KeepNowInView()
    {
        var viewport = RibbonScroller.ViewportWidth > 0 ? RibbonScroller.ViewportWidth : RibbonScroller.ActualWidth;
        var x = _ribbon.NowX;
        var offset = RibbonScroller.HorizontalOffset;
        if (x >= offset + 48 && x <= offset + viewport - 48) return;
        RibbonScroller.ChangeView(Math.Max(0, x - viewport / 2), null, null, disableAnimation: !Motion.Enabled);
    }

    private bool _nextUpEndsFocus;
    private string _settingsTarget = "settings";

    private static void ApplyBreakButton(Button button, DayControl control, string tipKey)
    {
        button.IsEnabled = control.Enabled;
        var tip = Loc.Get(!control.Enabled && control.DisabledReasonKey is { } reason ? reason : tipKey);
        ToolTipService.SetToolTip(button, tip);
        AutomationProperties.SetHelpText(button, tip);
    }

    private static DayOfWeek FirstDay => System.Globalization.CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek;

    private string? _streakNote;

    private void RefreshStreaks(NudgeScheduler s)
    {
        var sum = s.Streaks;
        StreakOverall.Text = Loc.Format("Home_StreakOverall", sum.All.Current);
        StreakGoals.Text = string.Join(Environment.NewLine, new[]
        {
            (StreakGoal.Stretch, "Streak_Kind_Stretch"), (StreakGoal.Eyes, "Streak_Kind_Eyes"), (StreakGoal.Walk, "Streak_Kind_Walk"),
        }.Select(g => Loc.Format("Home_StreakLine", Loc.Get(g.Item2), sum.For(g.Item1).Current, sum.For(g.Item1).Best)));
        if (sum.AnyNewBest)
        {
            var best = new[] { sum.All, sum.Stretch, sum.Eyes, sum.Walk }.Where(i => i.IsNewBest).Max(i => i.Best);
            _streakNote = Loc.Format("Home_StreakNewBest", best);
            s.AcknowledgeStreakBests();
            Celebrate();
        }
        else if (_streakNote is null && sum.All.Current == 0) StreakNote.Text = Loc.Get("Home_StreakFresh");
        if (_streakNote is not null) StreakNote.Text = _streakNote;
        StreakNote.Visibility = _streakNote is not null || sum.All.Current == 0 ? Visibility.Visible : Visibility.Collapsed;
        LastWeekLink.Visibility = s.LastWeekRecap(FirstDay) is null ? Visibility.Collapsed : Visibility.Visible;
        if (!_recapAutoShown && s.RecapDue(FirstDay))
        {
            _recapAutoShown = true;
            ShowRecap();
            s.MarkRecapShown(FirstDay);
        }
    }

    private bool _recapAutoShown;

    private void ShowRecap()
    {
        if (_ctx.Scheduler.LastWeekRecap(FirstDay) is not { } r) return;
        var lines = new List<string>();
        foreach (var (goal, key) in new[] { (StreakGoal.Stretch, "Streak_Kind_Stretch"), (StreakGoal.Eyes, "Streak_Kind_Eyes"), (StreakGoal.Walk, "Streak_Kind_Walk") })
            lines.Add(Loc.Format("Home_RecapLine", Loc.Get(key), r.Done(goal), r.GoalDays(goal)));
        lines.Add(Loc.Format("Home_RecapAllDays", r.AllDays));
        lines.Add(Loc.Format("Home_RecapBest", r.BestStreak));
        RecapLines.Text = string.Join(Environment.NewLine, lines);
        RecapCard.Visibility = Visibility.Visible;
    }

    private void OnLastWeek(object sender, RoutedEventArgs e) => ShowRecap();

    private void OnRecapDismiss(object sender, RoutedEventArgs e)
    {
        RecapCard.Visibility = Visibility.Collapsed;
        _ctx.Scheduler.MarkRecapShown(FirstDay);
    }

    private async Task LoadStyleAsync()
    {
        var style = CurrentStyle;
        var version = ++_loadVersion;
        var wantLive = style == "3d" && !Stage3D.Failed;
        if (!wantLive) _viewport?.Hide();
        _live = wantLive;
        LivePanel.Visibility = wantLive ? Visibility.Visible : Visibility.Collapsed;
        LivePanel.Opacity = 0;
        Avatar.Opacity = 1;
        SproutImage.Opacity = 1;
        SproutHit.Visibility = Visibility.Collapsed;
        var lookKey = Looks.Current.Key;
        if (style != _style || lookKey != _lookKey || Avatar.Source is null)
        {
            _style = style;
            _lookKey = lookKey;
            var bloop = await NudgeCardWindow.LoadAvatarAsync(style, "bloop-idle", 640);
            var sprout = await NudgeCardWindow.LoadAvatarAsync(style, "sprout-mood-happy", 192);
            if (version != _loadVersion) return;
            Avatar.Source = bloop;
            _flat.ResetPictures();
            SproutImage.Source = sprout;
        }
        if (wantLive && _active)
        {
            if (_viewport is null)
            {
                _viewport = new LiveViewport(LivePanel, home: true, centerX: 160);
                _viewport.FirstFrame += OnFirstFrame;
                _viewport.Failed += () =>
                {
                    _live = false;
                    LivePanel.Visibility = Visibility.Collapsed;
                    SproutHit.Visibility = Visibility.Collapsed;
                    Avatar.Opacity = 1;
                    SproutImage.Opacity = 1;
                };
                ActualThemeChanged += (_, _) => TickGuard.Run("home-theme", () => { if (_viewport is { } v) v.Backdrop = Backdrop(); });
            }
            _viewport.Backdrop = Backdrop();
            _viewport.SproutStage = _ctx.Hub.Settings.SproutStage;
            _viewport.Show(XamlRoot?.RasterizationScale ?? 1.0);
        }
        else if (_active) StartDebugGestures();
    }

    // The swap chain area shows the window backdrop directly: the NavigationView content layer (LayerFillColorDefault,
    // translucent) is not composed underneath it, so the empty surface looked darker than the page. Clearing to that
    // layer colour, premultiplied, makes the surface match the page around it.
    private Vortice.Mathematics.Color4 Backdrop() => ActualTheme switch
    {
        ElementTheme.Dark => new(0x3A / 255f * 0x4C / 255f, 0x3A / 255f * 0x4C / 255f, 0x3A / 255f * 0x4C / 255f, 0x4C / 255f),
        ElementTheme.Light => new(0x80 / 255f, 0x80 / 255f, 0x80 / 255f, 0x80 / 255f),
        _ => new(0, 0, 0, 0),
    };

    private void OnFirstFrame()
    {
        Motion.Fade(LivePanel, 0, 1, 150);
        Motion.Fade(Avatar, 1, 0, 150);
        var sprout3d = _viewport?.HasSprout == true;
        if (sprout3d) Motion.Fade(SproutImage, 1, 0, 150);
        SproutHit.Visibility = sprout3d ? Visibility.Visible : Visibility.Collapsed;
        Canvas.SetZIndex(SproutImage, sprout3d ? 0 : 1);

        StartDebugGestures();
        if (!AppData.DebugPoke || _debugPokes > 0) return;
        foreach (var at in new[] { 2.0, 5, 8, 11, 15 })
        {
            var n = ++_debugPokes;
            var t = DispatcherQueue.CreateTimer();
            t.IsRepeating = false;
            t.Interval = TimeSpan.FromSeconds(at);
            t.Tick += (_, _) => TickGuard.Run("debug-poke", () =>
            {
                Logger.Log($"debug poke {n} (main window)");
                if (n == 4) Celebrate();
                else if (n == 5) _viewport?.SproutHappy();
                else Poke();
            });
            t.Start();
        }
    }

    // The live 3D Bloop once it is on screen, else the picture.
    private IBloopReactor? CurrentReactor() =>
        _live && LivePanel.Visibility == Visibility.Visible && _viewport is { Ready: true } v ? v : _flat;

    private void StartDebugGestures()
    {
        if (AppData.DebugGesture is null || _debugGesturesStarted) return;
        _debugGesturesStarted = true;
        DebugGestures.Run(_touch, CurrentReactor, _live ? _viewport : null);
    }

    private void UpdateSoundButton()
    {
        var on = _ctx.Hub.InteractionSounds;
        SoundIcon.Glyph = on ? "\uE767" : "\uE74F";
        SoundText.Text = Loc.Get(on ? "Home_SoundsOn" : "Home_SoundsOff");
        var tip = Loc.Get(on ? "Home_SoundsOnAccessible" : "Home_SoundsOffAccessible");
        ToolTipService.SetToolTip(SoundButton, tip);
        AutomationProperties.SetName(SoundButton, tip);
        AutomationProperties.SetHelpText(SoundButton, tip);
    }

    private void OnToggleSound(object sender, RoutedEventArgs e) => _ctx.Hub.InteractionSounds = !_ctx.Hub.InteractionSounds;

    private void OnSproutPressed(object sender, PointerRoutedEventArgs e) => _viewport?.SproutHappy();

    private void Celebrate()
    {
        if (_live && LivePanel.Visibility == Visibility.Visible) _viewport?.Play("celebrate");
    }

    // Debug pokes go through the same touch path as a real tap on the belly.
    private void Poke()
    {
        if (CurrentReactor()?.PointFor(BodyRegion.Belly) is not { } p) return;
        if (_touch.SampleDown(p)) _touch.SampleUp(p);
    }

    private void OnPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (_viewport is null || !_live || LivePanel.Visibility != Visibility.Visible) return;
        var p = e.GetCurrentPoint(LivePanel).Position;
        _viewport.LookAt(new Vector2((float)((p.X - 160) / 450), (float)((p.Y - 140) / 300)));
    }

    private void OnPointerExited(object sender, PointerRoutedEventArgs e) => _viewport?.LookAway();

    private void OnStretchNow(object sender, RoutedEventArgs e) => _ctx.Scheduler.Execute(new TestNudgeCommand());

    private void OnEyeNow(object sender, RoutedEventArgs e) => _ctx.ShowEyeCue();

    // Start now: the next break on the ribbon, a stretch or walk as the scheduler would have shown it, or the eye cue.
    private void OnStartNow(object sender, RoutedEventArgs e) => TickGuard.Run("home-start-now", () =>
    {
        if (_startNow is not { } next) return;
        if (next.Kind == NudgeKind.Eyes) _ctx.ShowEyeCue();
        else _ctx.Scheduler.Execute(new BreakNowCommand(next.Kind == NudgeKind.Walk ? NudgeKind.Walk : NudgeKind.Stretch));
        Refresh();
    });

    private void OnWaterAdd(object sender, RoutedEventArgs e) => TickGuard.Run("home-water-add", () =>
    {
        _ctx.Scheduler.LogWater(WaterTracking.GlassMl);
        _ctx.SaveState();
        RefreshWater();
    });

    // Undo takes back only the app's own counter (the last glass logged since the app started).
    private void OnWaterUndo(object sender, RoutedEventArgs e) => TickGuard.Run("home-water-undo", () =>
    {
        _ctx.Scheduler.UndoWater();
        _ctx.SaveState();
        RefreshWater();
    });

    // Water reminders were off: turn them on the way Settings does (with breaks), the glass log never needed them.
    private void OnWaterTurnOn(object sender, RoutedEventArgs e) => TickGuard.Run("home-water-on", () =>
    {
        if (_ctx.Hub.File.IsNewerVersion) return;
        _ctx.Hub.Settings.Water = WaterMode.WithBreaks;
        _ctx.Hub.Commit(true);
    });

    private void RefreshRings(NudgeScheduler s)
    {
        var goals = DailyGoals.For(_ctx.Hub.Settings);
        SetRing(MoveRing, MoveCount, MoveTile, Loc.Get("Ribbon_Family_Move"), s.StretchesToday, goals.Stretches);
        SetRing(EyesRing, EyesCount, EyesTile, Loc.Get("Ribbon_Family_Eyes"), s.EyeBreaksToday, goals.EyeBreaks);
    }

    private static void SetRing(ProgressRing ring, TextBlock count, FrameworkElement tile, string word, int done, int goal)
    {
        ring.Maximum = Math.Max(1, goal);
        ring.Value = Math.Min(done, Math.Max(1, goal));
        count.Text = goal > 0 ? Loc.Format("Today_RingCount", done, goal) : done.ToString();
        var name = goal > 0 ? Loc.Format("Quick_StatAccessible", word, done, goal) : Loc.Format("Quick_StatAccessibleNoGoal", word, done);
        AutomationProperties.SetName(tile, name);
        ToolTipService.SetToolTip(tile, name);
    }

    private void RefreshWater()
    {
        var s = _ctx.Scheduler;
        var ml = s.WaterMlToday;
        var goal = _ctx.Hub.Settings.WaterGoalMl;
        WaterRing.Maximum = Math.Max(1, goal);
        WaterRing.Value = Math.Min(ml, goal);
        WaterText.Text = Loc.Format("Today_RingWater", ml, goal);
        var name = Loc.Format("Quick_WaterAccessible", WaterTracking.GlassMl, ml, goal);
        AutomationProperties.SetName(WaterCard, name);
        // Logging a glass works whether or not water reminders are on; with them off the card says so and offers to turn them on.
        var off = _ctx.Hub.Settings.Water == WaterMode.Off;
        WaterNoteRow.Visibility = off ? Visibility.Visible : Visibility.Collapsed;
        WaterOnLink.IsEnabled = !_ctx.Hub.File.IsNewerVersion;
        var onTip = Loc.Get(WaterOnLink.IsEnabled ? "Today_WaterOn_Tip" : "Today_WaterOn_Locked");
        ToolTipService.SetToolTip(WaterOnLink, onTip);
        AutomationProperties.SetHelpText(WaterOnLink, onTip);
        WaterUndo.Visibility = s.CanUndoWater ? Visibility.Visible : Visibility.Collapsed;
    }

    private bool _trayBarDismissed;
    private bool _saveBarDismissed;
    private bool _restoreBarDismissed;

    private void ConfigureStatusBars()
    {
        var searchLabel = Loc.Get("Nav_Search");
        var searchTip = Loc.Get("Nav_Search_Tip");
        TipSearchButton.Content = searchLabel;
        ToolTipService.SetToolTip(TipSearchButton, searchTip);
        AutomationProperties.SetName(TipSearchButton, searchLabel);
        AutomationProperties.SetHelpText(TipSearchButton, searchTip);
        AutomationProperties.SetAcceleratorKey(TipSearchButton, "Ctrl+K");
        NoticeBar.SetContent(TipBar, NoticeBar.MessageOf(TipBar));

        TrayFailedBar.Title = Loc.Get("Home_TrayFailed_Title");
        NoticeBar.SetContent(
            TrayFailedBar,
            Loc.Get("Home_TrayFailed_Body"),
            showCopyDetails: true,
            copyAutomationId: "HomeTrayCopyDetailsButton",
            getDetails: () => ErrorDetails.Format(Loc.Get("Home_TrayFailed_Title"), Loc.Get("Home_TrayFailed_Body"), _ctx.Hub.TrayLastError, CrashReporting.ReleaseText));
        TrayRetryButton.Content = Loc.Get("Common_Retry");
        ToolTipService.SetToolTip(TrayRetryButton, Loc.Get("Common_Retry_Tip"));
        AutomationProperties.SetName(TrayRetryButton, Loc.Get("Common_Retry"));
        AutomationProperties.SetHelpText(TrayRetryButton, Loc.Get("Common_Retry_Tip"));

        SaveBlockedBar.Title = Loc.Get("SaveBlocked_Title");
        SaveRetryButton.Content = Loc.Get("Common_Retry");
        ToolTipService.SetToolTip(SaveRetryButton, Loc.Get("Common_Retry_Tip"));
        AutomationProperties.SetName(SaveRetryButton, Loc.Get("Common_Retry"));
        AutomationProperties.SetHelpText(SaveRetryButton, Loc.Get("Common_Retry_Tip"));
        SaveFolderLink.Content = Loc.Get("About_DataFolder");
        ToolTipService.SetToolTip(SaveFolderLink, Loc.Get("About_DataFolder_Tip"));
        AutomationProperties.SetName(SaveFolderLink, Loc.Get("About_DataFolder"));
        AutomationProperties.SetHelpText(SaveFolderLink, Loc.Get("About_DataFolder_Tip"));
        SaveFolderLink.Padding = new Thickness(0, 4, 0, 4);
        SaveBlockedBar.Content = null;
        NoticeBar.SetContent(
            SaveBlockedBar,
            Loc.Get("SaveBlocked_Body"),
            showCopyDetails: true,
            copyAutomationId: "HomeSaveCopyDetailsButton",
            getDetails: () => ErrorDetails.Format(Loc.Get("SaveBlocked_Title"), Loc.Get("SaveBlocked_Body"), AppData.SettingsPath, CrashReporting.ReleaseText),
            SaveFolderLink);

        RestoreBar.Title = Loc.Get("Restore_Title");
        NoticeBar.SetContent(RestoreBar, RestoreText(_restoreFailed));
        RestoreButton.Content = Loc.Get("Restore_Button");
        ToolTipService.SetToolTip(RestoreButton, Loc.Get("Restore_Button"));
        AutomationProperties.SetName(RestoreButton, Loc.Get("Restore_Button"));
        AutomationProperties.SetHelpText(RestoreButton, Loc.Get("Restore_Body"));

        NextUpResumeButton.Content = Loc.Get("Common_Resume");
        ToolTipService.SetToolTip(NextUpResumeButton, Loc.Get("Quick_Tile_Pause_Tip"));
        AutomationProperties.SetName(NextUpResumeButton, Loc.Get("Quick_ResumeAccessible"));
        AutomationProperties.SetHelpText(NextUpResumeButton, Loc.Get("Quick_Tile_Pause_Tip"));

        NextUpSettingsButton.Content = Loc.Get("Home_OpenSettings.Content");
        ToolTipService.SetToolTip(NextUpSettingsButton, Loc.Get("Home_OpenSettingsTip"));
        AutomationProperties.SetName(NextUpSettingsButton, Loc.Get("Home_OpenSettings.Content"));
        AutomationProperties.SetHelpText(NextUpSettingsButton, Loc.Get("Home_OpenSettingsTip"));
    }

    private RestoreFailure? _restoreFailed;

    private static string RestoreText(RestoreFailure? failed) => failed is null ? Loc.Get("Restore_Body") : Loc.Format(failed.Key, failed.Args);

    private void RefreshStatusBars()
    {
        if (!_ctx.Hub.TrayIconFailed) _trayBarDismissed = false;
        var showTray = _ctx.Hub.TrayIconFailed && !_trayBarDismissed;
        TrayFailedBar.IsOpen = showTray;
        TrayFailedBar.Visibility = showTray ? Visibility.Visible : Visibility.Collapsed;

        if (!_ctx.Hub.SaveBlocked) _saveBarDismissed = false;
        var showSave = _ctx.Hub.SaveBlocked && !_saveBarDismissed;
        SaveBlockedBar.IsOpen = showSave;
        SaveBlockedBar.Visibility = showSave ? Visibility.Visible : Visibility.Collapsed;

        var pendingRestore = _ctx.Hub.HasPendingRestore?.Invoke() == true;
        // After a try that did not work, the bar says so, also when it was closed before and when the reason is the same as last time;
        // the button stays, because the file may only have been in use.
        if (!ReferenceEquals(_ctx.Hub.RestoreFailed, _restoreFailed))
        {
            _restoreFailed = _ctx.Hub.RestoreFailed;
            NoticeBar.SetContent(RestoreBar, RestoreText(_restoreFailed));
            if (_restoreFailed is not null) _restoreBarDismissed = false;
        }
        var showRestore = pendingRestore && !_restoreBarDismissed;
        RestoreBar.IsOpen = showRestore;
        RestoreBar.Visibility = showRestore ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnStatusBarClosed(InfoBar sender, InfoBarClosedEventArgs args)
    {
        sender.Visibility = Visibility.Collapsed;
        if (ReferenceEquals(sender, TrayFailedBar)) _trayBarDismissed = true;
        else if (ReferenceEquals(sender, SaveBlockedBar)) _saveBarDismissed = true;
        else if (ReferenceEquals(sender, RestoreBar)) _restoreBarDismissed = true;
    }

    private void OnTipSearch(object sender, RoutedEventArgs e) => TickGuard.Run("home-tip-search", () =>
    {
        CommandPaletteFlyout.Show(TipSearchButton, _ctx, TipSearchButton);
    });

    private void OnTrayRetry(object sender, RoutedEventArgs e) => TickGuard.Run("home-tray-retry", () => _ctx.Hub.RetryTray?.Invoke());

    private void OnSaveRetry(object sender, RoutedEventArgs e) => TickGuard.Run("home-save-retry", () =>
    {
        _ctx.Hub.RetrySave();
        RefreshStatusBars();
    });

    private void OnOpenDataFolder(object sender, RoutedEventArgs e) =>
        TickGuard.Run("home-data-folder", () => _ = OffscreenGate.OpenDataFolder());

    private void OnRestorePending(object sender, RoutedEventArgs e) =>
        TickGuard.Run("home-restore", () => _ctx.Hub.RestorePending?.Invoke());

    private void OnNextUpResume(object sender, RoutedEventArgs e) => TickGuard.Run("home-nextup-resume", () =>
    {
        _ctx.Scheduler.Execute(_nextUpEndsFocus ? new FocusOffCommand() : new ResumeCommand());
        Refresh();
    });

    // One-time pointer to the search button, longer pauses and the water card (the Ctrl+K palette is new in 1.3).
    private void ShowDiscoverTip()
    {
        if (_ctx.Ui.DiscoverTipSeen || _ctx.Hub.Settings.CrashNoticePending) return;
        TipBar.IsOpen = true;
    }

    private void OnTipClosed(InfoBar sender, InfoBarClosedEventArgs args) => TickGuard.Run("home-tip-closed", () =>
    {
        _ctx.Ui.DiscoverTipSeen = true;
        _ctx.SaveState();
    });

    private void OnNextUpSettings(object sender, RoutedEventArgs e) => _ctx.Navigate(_settingsTarget);
}
