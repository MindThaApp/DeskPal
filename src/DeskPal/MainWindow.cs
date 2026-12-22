using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using DeskPal.Core;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Portal.Shell.Flyouts;
using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using Windows.System;
using WinRT.Interop;

namespace DeskPal;

// The app's real window: a 40 px title bar (app menu, palette pill, Pro chip, Pause, gear), the centred room switcher
// (Today, Bloop, Garden) and the content area. Settings opens over the rooms with a Back button (Esc); Pro and About open
// as right-side panels beside the room (Esc or Close). Rooms, surfaces and panels are built once and kept; switching never rebuilds them. Closing only hides the window, so the tray
// app is never left without its window object; the Today room's 3D surface sleeps whenever it is not on screen.
public sealed class MainWindow : Window
{
    private readonly MainContext _ctx;
    private readonly MainWindowUi _ui;
    private readonly Action _saveUi;
    private readonly Action _firstClose;
    private readonly Action _exitApp;

    private readonly Grid _root = new();
    private readonly ShellTitleBar _titleBar;
    private readonly RoomSwitcher _switcher = new();
    private readonly Grid _switcherRow;
    private readonly Grid _surfaceBar;
    private readonly Button _back;
    private readonly FontIcon _backIcon;
    private readonly TextBlock _surfaceTitle;
    private readonly Border _guardLine;
    private readonly TextBlock _guardText;
    private readonly Grid _host = new();
    private readonly Border _panel;
    private readonly Button _panelClose;
    private readonly TextBlock _panelTitle;
    private readonly ContentPresenter _panelBody = new();
    private readonly TranslateTransform _panelSlide = new();
    private readonly TranslateTransform _hostSlide = new();
    private readonly DispatcherTimer _refresh = new() { Interval = TimeSpan.FromSeconds(10) };

    private readonly HomePage _home;
    private BloopPage? _bloopPage;
    private GardenPage? _gardenPage;
    private AboutPage? _aboutPage;
    private ProPage? _proPage;
    private SettingsPage? _settingsPage;

    private ShellRoom _room = ShellRoom.Today;
    private ShellSurface _surface = ShellSurface.None;
    private ShellPanel _panelKind = ShellPanel.None;
    private string _view = "today";
    private RoomSwitcherState _state;
    private bool _quit;

    public MainWindow(MainContext ctx, MainWindowUi ui, Action saveUi, Action firstClose, Action exitApp)
    {
        _ctx = ctx;
        _ui = ui;
        _saveUi = saveUi;
        _firstClose = firstClose;
        _exitApp = exitApp;
        _home = new HomePage(ctx);

        Title = Loc.Get("Main_Title");
        SystemBackdrop = new MicaBackdrop();
        Portal.Shell.Flyouts.FlyoutWindowTeardown.CloseToolTipsWhenClosing(this);
        var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "deskpal.ico");
        AppWindow.SetIcon(iconPath);
        ApplyTaskbarIcon(WindowNative.GetWindowHandle(this), iconPath);
        // No SetTitleBar: the window owns the caption region (the bar minus the caption buttons) and the passthrough
        // rects of the bar's controls itself (UpdateDragRegions), so WinUI's own layout passes cannot undo them.
        ExtendsContentIntoTitleBar = true;
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Standard;
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth = 640;
            presenter.PreferredMinimumHeight = 480;
        }
        RestoreBounds();
        if (AppData.OffScreen) ParkOffscreen();

        _state = RoomSwitcherState.Evaluate(new RoomSwitcherInput(_room, _surface, 0, SettingsReadOnly: ctx.Hub.File.IsNewerVersion, Panel: _panelKind));

        // ---- rows: title bar, switcher, the settings-file line, content ----
        _root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(ShellTitleBar.Height40) });
        _root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        _titleBar = new ShellTitleBar(ctx);
        _root.RowDefinitions[0].Height = new GridLength(_titleBar.BarHeight);
        _titleBar.MenuCommand += RunMenuCommand;
        _titleBar.PaletteRequested += anchor => CommandPaletteFlyout.Show(_root, _ctx, anchor);
        _titleBar.SettingsRequested += () => Navigate("settings");
        _titleBar.ProRequested += () => { if (_panelKind == ShellPanel.Pro) ClosePanel(); else Navigate("pro"); };
        _root.Children.Add(_titleBar);

        // The switcher row: the Back bar of an open surface on the left, the room switcher in the centre.
        _backIcon = new FontIcon { Glyph = "\uE72B", FontSize = 14 };
        AutomationProperties.SetAccessibilityView(_backIcon, AccessibilityView.Raw);
        _back = new Button
        {
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _backIcon, new TextBlock { Text = Loc.Get("Shell_Back") } } },
            Style = (Style)Application.Current.Resources["DpTitleBarButtonStyle"],
            Padding = new Thickness(10, 6, 12, 6),
            VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetAutomationId(_back, ShellRoutes.BackId);
        AutomationProperties.SetName(_back, Loc.Get("Shell_Back"));
        _back.Click += (_, _) => TickGuard.Run("surface-back", CloseSurface);
        _surfaceTitle = new TextBlock
        {
            FontSize = 14,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            IsTextSelectionEnabled = true,
            TextWrapping = TextWrapping.Wrap,
        };
        // Back keeps its size; the surface name wraps instead of trimming, and when the left third is too tight the bar moves to its own full-width row.
        _surfaceBar = new Grid
        {
            ColumnSpacing = 8,
            Margin = new Thickness(12, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = Visibility.Collapsed,
            Children = { _back, _surfaceTitle },
        };
        _surfaceBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _surfaceBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(_surfaceTitle, 1);
        // Three columns: equal outer thirds keep the switcher centred, and the Back bar can never run under it.
        _switcherRow = new Grid { Margin = new Thickness(0, 2, 0, 10), Children = { _surfaceBar, _switcher } };
        _switcherRow.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _switcherRow.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _switcherRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _switcherRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _switcherRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(_switcher, 1);
        _switcher.RoomInvoked += room => Navigate(room switch { ShellRoom.Bloop => "bloop", ShellRoom.Garden => "garden", _ => "home" });
        Grid.SetRow(_switcherRow, 1);
        _root.Children.Add(_switcherRow);

        // The one status line for a settings or state file that is not saved (from a newer Desk Pal, or unreadable) or was damaged: selectable, with Copy details.
        _guardText = new TextBlock { TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true, VerticalAlignment = VerticalAlignment.Center };
        var warn = new FontIcon { Glyph = "\uE7BA", FontSize = 16, Style = (Style)Application.Current.Resources["DpCautionIconStyle"] };
        AutomationProperties.SetAccessibilityView(warn, AccessibilityView.Raw);
        var copy = new Button { Content = Loc.Get("Common_CopyDetails"), VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetAutomationId(copy, "ShellSettingsNewerCopy");
        AutomationProperties.SetName(copy, Loc.Get("Common_CopyDetails"));
        ToolTipService.SetToolTip(copy, Loc.Get("Common_CopyDetails_Tip"));
        AutomationProperties.SetHelpText(copy, Loc.Get("Common_CopyDetails_Tip"));
        copy.Click += (_, _) => TickGuard.Run("settings-newer-copy", CopyGuardDetails);
        var guardGrid = new Grid { ColumnSpacing = 12 };
        guardGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        guardGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        guardGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        guardGrid.Children.Add(warn);
        Grid.SetColumn(_guardText, 1);
        guardGrid.Children.Add(_guardText);
        Grid.SetColumn(copy, 2);
        guardGrid.Children.Add(copy);
        _guardLine = new Border
        {
            Style = (Style)Application.Current.Resources["CardSurfaceStyle"],
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(14, 10, 10, 10),
            Margin = new Thickness(16, 0, 16, 10),
            Child = guardGrid,
            Visibility = Visibility.Collapsed,
        };
        AutomationProperties.SetAutomationId(_guardLine, "ShellSettingsNewerLine");
        AutomationProperties.SetLiveSetting(_guardLine, AutomationLiveSetting.Polite);
        Grid.SetRow(_guardLine, 2);
        _root.Children.Add(_guardLine);
        Action onNewer = () => DispatcherQueue.TryEnqueue(() => TickGuard.Run("settings-newer", () => { RefreshGuardLine(); ApplyState(animate: false); }));
        ctx.Hub.File.StatusChanged += onNewer;
        ctx.Hub.StateFile.StatusChanged += onNewer;
        Closed += (_, _) => { ctx.Hub.File.StatusChanged -= onNewer; ctx.Hub.StateFile.StatusChanged -= onNewer; };

        _host.RenderTransform = _hostSlide;
        AutomationProperties.SetAutomationId(_host, ShellRoutes.ContentId);
        Grid.SetRow(_host, 3);
        _root.Children.Add(_host);

        // The right-side panel (Pro, About) over the room: a header with the name and Close, the page below.
        var closeIcon = new FontIcon { Glyph = "\uE711", FontSize = 14 };
        AutomationProperties.SetAccessibilityView(closeIcon, AccessibilityView.Raw);
        _panelClose = new Button
        {
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { closeIcon, new TextBlock { Text = Loc.Get("Panel_Close") } } },
            Style = (Style)Application.Current.Resources["DpTitleBarButtonStyle"],
            Padding = new Thickness(10, 6, 12, 6),
            VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetAutomationId(_panelClose, ShellRoutes.PanelCloseId);
        AutomationProperties.SetName(_panelClose, Loc.Get("Panel_Close"));
        Keys.Annotate(_panelClose, Loc.Get("Panel_Close_Tip"), "Esc");
        _panelClose.Click += (_, _) => TickGuard.Run("panel-close", ClosePanel);
        _panelTitle = new TextBlock
        {
            FontSize = 16,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            IsTextSelectionEnabled = true,
            TextWrapping = TextWrapping.Wrap,
            // The page below carries its own big heading; this one names the panel for assistive technology only.
            Visibility = Visibility.Collapsed,
        };
        var panelHead = new Grid { ColumnSpacing = 8, Margin = new Thickness(16, 8, 8, 4) };
        panelHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        panelHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        panelHead.Children.Add(_panelTitle);
        _panelClose.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetColumn(_panelClose, 1);
        panelHead.Children.Add(_panelClose);
        var panelGrid = new Grid { Children = { panelHead, _panelBody } };
        panelGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        panelGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(_panelBody, 1);
        _panelBody.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        _panelBody.VerticalContentAlignment = VerticalAlignment.Stretch;
        _panel = new Border
        {
            Style = (Style)Application.Current.Resources["DpPanelStyle"],
            Margin = new Thickness(0, 0, 12, 12),
            HorizontalAlignment = HorizontalAlignment.Right,
            Width = 420,
            Child = panelGrid,
            Visibility = Visibility.Collapsed,
            RenderTransform = _panelSlide,
        };
        AutomationProperties.SetAutomationId(_panel, ShellRoutes.PanelAutomationId(ShellPanel.Pro));
        Grid.SetRow(_panel, 3);
        _root.Children.Add(_panel);

        Content = _root;
        Appearance.Register(this, _root, Appearance.Role.Chrome);
        AddShortcuts();
        RefreshGuardLine();
        Show("today", 0);
        ApplyState(animate: false);

        _root.SizeChanged += (_, e) => TickGuard.Run("main-size", () => { ApplyState(animate: false); UpdateDragRegions(); });
        _titleBar.LayoutUpdated += (_, _) => UpdateDragRegionsSoon();
        _root.Loaded += (_, _) => TickGuard.Run("main-loaded", () =>
        {
            UpdateDragRegions();
            DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => TickGuard.Run("shell-fit", LogFit));
            if (AppData.DebugScene is { } scene) DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => TickGuard.Run("debug-scene", () => RunDebugScene(scene)));
            if (AppData.OffScreen)
            {
                // A second reading once the day's data has been drawn (the capture harness reads the last lines).
                var again = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
                again.Tick += (_, _) => { again.Stop(); TickGuard.Run("shell-fit", LogFit); };
                again.Start();
            }
        });

        Action onProChanged = () => DispatcherQueue.TryEnqueue(() => _titleBar.Refresh());
        Pro.Changed += onProChanged;
        Closed += (_, _) => Pro.Changed -= onProChanged;
        Action onAppearanceApplied = () => DispatcherQueue.TryEnqueue(() => TickGuard.Run("main-appearance", () => { ApplyState(animate: false); UpdateDragRegions(); }));
        Appearance.Applied += onAppearanceApplied;
        Closed += (_, _) => Appearance.Applied -= onAppearanceApplied;
        Action<SchedulerEvent> onDay = _ => DispatcherQueue.TryEnqueue(() => TickGuard.Run("main-day", _titleBar.Refresh));
        ctx.Scheduler.Event += onDay;
        Closed += (_, _) => ctx.Scheduler.Event -= onDay;
        _refresh.Tick += (_, _) => TickGuard.Run("main-refresh", _titleBar.Refresh);
        Activated += (_, _) => _titleBar.Refresh();

        AppWindow.Closing += (_, e) =>
        {
            if (_quit) return;
            e.Cancel = true;
            HideMain();
            if (!_ui.CloseHintShown)
            {
                _ui.CloseHintShown = true;
                _saveUi();
                TickGuard.Run("main-close-hint", _firstClose);
            }
        };
        AppWindow.Changed += (_, e) =>
        {
            if (e.DidVisibilityChange || e.DidPresenterChange) TickGuard.Run("main-visibility", UpdateSurface);
            if (e.DidSizeChange || e.DidPresenterChange) UpdateDragRegionsSoon();
        };
        VisibilityChanged += (_, _) => TickGuard.Run("main-visibility", UpdateSurface);
    }

    // ---- keyboard ----

    // Ctrl+1..6 keep the targets they had in the old pane (Home, Today, Bloop, Garden, Pro, About); Ctrl+, opens Settings,
    // Ctrl+K (and Ctrl+Shift+P) the palette, F1 and Ctrl+/ the shortcut sheet. Esc closes an open panel (Pro, About) or goes back from Settings.
    private void AddShortcuts()
    {
        for (var i = 0; i < ShellRoutes.NumberKeyTags.Count; i++)
        {
            var tag = ShellRoutes.NumberKeyTags[i];
            Accelerator(VirtualKey.Number1 + i, VirtualKeyModifiers.Control, () => Navigate(tag));
        }
        Accelerator((VirtualKey)0xBC /* VK_OEM_COMMA */, VirtualKeyModifiers.Control, () => Navigate("settings"));
        Accelerator(VirtualKey.K, VirtualKeyModifiers.Control, ShowCommandPalette);
        Accelerator(VirtualKey.P, VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift, ShowCommandPalette);
        Accelerator(VirtualKey.F1, VirtualKeyModifiers.None, ShowShortcuts);
        Accelerator((VirtualKey)0xBF /* VK_OEM_2, the / key */, VirtualKeyModifiers.Control, ShowShortcuts);
        _root.KeyDown += (_, e) =>
        {
            if (e.Key != VirtualKey.Escape || e.Handled || (_surface == ShellSurface.None && _panelKind == ShellPanel.None)) return;
            if (e.OriginalSource is ComboBox { IsDropDownOpen: true }) return;
            e.Handled = true;
            // A panel sits on top, so Esc closes it first; Settings (never open together with a panel) goes back.
            // The language sheet (a card inside Settings) closes before Settings does.
            TickGuard.Run("surface-escape", () => { if (_settingsPage?.CloseLanguageSheetIfOpen() == true) return; if (_panelKind != ShellPanel.None) ClosePanel(); else CloseSurface(); });
        };
    }

    private void Accelerator(VirtualKey key, VirtualKeyModifiers modifiers, Action run)
    {
        var accel = new KeyboardAccelerator { Key = key, Modifiers = modifiers };
        accel.Invoked += (_, e) => { e.Handled = true; TickGuard.Run("main-shortcut", run); };
        _root.KeyboardAccelerators.Add(accel);
    }

    // ---- navigation ----

    public void ShowMain(string? page = null)
    {
        if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } p) p.Restore();
        if (page is not null) Navigate(page);
        if (AppData.OffScreen)
        {
            // Test and capture runs: shown where nobody looks, never activated, so focus stays where the user left it.
            AppWindow.Show(false);
        }
        else
        {
            AppWindow.Show(true);
            Activate();
        }
        UpdateSurface();
    }

    // Takes the old page tags ("home", "today", "bloop", "garden", "pro", "about", "settings", "settings#<heading>") from
    // links, the palette, the tour, the tray and toasts; ShellRoutes says where each lands in the new shell.
    public void Navigate(string tag)
    {
        var target = ShellRoutes.ForNavTag(tag);
        var oldRoom = _room;
        var oldSurface = _surface;
        var oldPanel = _panelKind;
        if (ShellRoutes.RoomOf(target) is { } room)
        {
            _room = room;
            _surface = ShellSurface.None;
            _panelKind = ShellPanel.None;
        }
        else if (ShellRoutes.PanelOf(target) is not ShellPanel.None and var panel)
        {
            // A panel opens beside the room that is on screen; opened from Settings it brings the room back first.
            _panelKind = panel;
            _surface = ShellSurface.None;
        }
        else
        {
            _surface = ShellRoutes.SurfaceOf(target);
            _panelKind = ShellPanel.None;
        }
        var direction = _surface != ShellSurface.None || oldSurface != ShellSurface.None || _panelKind != ShellPanel.None || oldPanel != ShellPanel.None
            ? 0 : Math.Sign((int)_room - (int)oldRoom);
        Show(_surface == ShellSurface.None ? RoomView(_room) : target.View ?? "settings", direction);
        ShowPanel(animate: oldPanel != _panelKind);
        ApplyState(animate: true);
        if (ShellRoutes.RoomOf(target) is ShellRoom.Today) _home.ShowSection(target.Section);
        if (target.Section is { } section && _surface == ShellSurface.Settings) _settingsPage?.ScrollToSection(section);
    }

    private static string RoomView(ShellRoom room) => room switch { ShellRoom.Bloop => "bloop", ShellRoom.Garden => "garden", _ => "today" };

    private void CloseSurface()
    {
        if (_surface == ShellSurface.None) return;
        _surface = ShellSurface.None;
        Show(RoomView(_room), 0);
        ApplyState(animate: true);
    }

    private void ClosePanel()
    {
        if (_panelKind == ShellPanel.None) return;
        _panelKind = ShellPanel.None;
        ShowPanel(animate: true);
        ApplyState(animate: true);
    }

    // The panel host: Pro or About body, slid in 8 px from the right with a fade (Motion tokens; Reduced or Off snaps).
    private void ShowPanel(bool animate)
    {
        if (_panelKind == ShellPanel.None)
        {
            if (_panel.Visibility == Visibility.Visible)
            {
                _panel.Visibility = Visibility.Collapsed;
                _panelBody.Content = null;
            }
            return;
        }
        FrameworkElement page = _panelKind == ShellPanel.Pro ? _proPage ??= new ProPage(_ctx) : _aboutPage ??= new AboutPage(_ctx);
        var wasOpen = _panel.Visibility == Visibility.Visible;
        _panelBody.Content = page;
        _panelTitle.Text = Loc.Get(_panelKind == ShellPanel.Pro ? "Main_Nav_Pro" : "Main_Nav_About");
        AutomationProperties.SetName(_panel, _panelTitle.Text);
        AutomationProperties.SetAutomationId(_panel, ShellRoutes.PanelAutomationId(_panelKind));
        _panel.Visibility = Visibility.Visible;
        if (animate || !wasOpen) Motion.FadeAndSlide(_panel, 0, 1, _panelSlide, "X", _root.FlowDirection == FlowDirection.RightToLeft ? -8 : 8, 0, 250);
        if (!AppData.OffScreen) _panelClose.Focus(FocusState.Programmatic);
    }

    private void RunMenuCommand(string id)
    {
        var entry = ShellRoutes.AppMenu.FirstOrDefault(m => m.Id == id);
        if (entry?.Tag is { } tag) { Navigate(tag); return; }
        switch (id)
        {
            case "shortcuts": ShowShortcuts(); break;
            case "whatsNew": WhatsNewWindow.Open(_ctx.Navigate); break;
            case "tour": TourWindow.Open(); break;
            case "feedback": FeedbackLink.Open(); break;
            case "hide": HideMain(); break;
            case "exit": _exitApp(); break;
        }
    }

    public void ShowCommandPalette() => CommandPaletteFlyout.Show(_root, _ctx);

    // The keyboard shortcut sheet: a light-dismiss flyout under the app menu; every line can be selected and copied.
    private void ShowShortcuts()
    {
        if (_root.XamlRoot is null) return;
        var grid = new Grid { ColumnSpacing = 16, RowSpacing = 6 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var row = 0;
        foreach (var (keys, labelKey) in ShellRoutes.Shortcuts)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var key = new TextBlock { Text = keys, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, IsTextSelectionEnabled = true };
            var label = new TextBlock { Text = Loc.Get(labelKey), TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
            Grid.SetRow(key, row);
            Grid.SetRow(label, row);
            Grid.SetColumn(label, 1);
            grid.Children.Add(key);
            grid.Children.Add(label);
            row++;
        }
        var panel = new StackPanel
        {
            Spacing = 12,
            MaxWidth = 380,
            FlowDirection = Loc.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
            Children =
            {
                new TextBlock { Text = Loc.Get("Shell_Shortcuts_Title"), FontSize = 16, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, IsTextSelectionEnabled = true },
                grid,
            },
        };
        AutomationProperties.SetAutomationId(panel, ShellRoutes.ShortcutSheetId);
        AutomationProperties.SetName(panel, Loc.Get("Shell_Shortcuts_Title"));
        var flyout = new Flyout { Content = panel, ShouldConstrainToRootBounds = true, LightDismissOverlayMode = LightDismissOverlayMode.Off };
        flyout.Opened += (_, _) => Motion.Fade(panel, 0, 1, 150, isOpen: true);
        flyout.ShowAt(_titleBar.MenuAnchor, new FlyoutShowOptions { Placement = FlyoutPlacementMode.BottomEdgeAlignedLeft });
    }

    // Puts a cached page in the content area. direction: -1 / +1 slides in from the left / right (room order), 0 fades in
    // with a short 8 px rise (surfaces). Motion tokens only; Reduced or Off motion fades or snaps.
    private void Show(string view, int direction)
    {
        FrameworkElement page = view switch
        {
            "bloop" => _bloopPage ??= new BloopPage(_ctx),
            "garden" => _gardenPage ??= new GardenPage(_ctx),
            "settings" => _settingsPage ??= new SettingsPage(_ctx.Hub, () => WindowNative.GetWindowHandle(this)),
            _ => _home,
        };
        _view = view;
        if (_host.Children.Count == 1 && ReferenceEquals(_host.Children[0], page)) { UpdateSurface(); return; }
        _host.Children.Clear();
        _host.Children.Add(page);
        if (_root.FlowDirection == FlowDirection.RightToLeft) direction = -direction;
        if (direction != 0) Motion.FadeAndSlide(_host, 0, 1, _hostSlide, "X", 24 * direction, 0, 192);
        else Motion.FadeAndSlide(_host, 0, 1, _hostSlide, "Y", 8, 0, 192);
        UpdateSurface();
    }

    private void ApplyState(bool animate)
    {
        var width = _root.ActualWidth > 0 ? _root.ActualWidth : AppWindow.ClientSize.Width / Math.Max(1, _root.XamlRoot?.RasterizationScale ?? 1);
        _state = RoomSwitcherState.Evaluate(new RoomSwitcherInput(_room, _surface, width, SettingsReadOnly: _ctx.Hub.File.IsNewerVersion, Panel: _panelKind));
        _root.RowDefinitions[0].Height = new GridLength(_titleBar.BarHeight);
        _backIcon.FontSize = Math.Max(8, 14 + Appearance.TextStep);
        _switcher.Apply(_state, animate);
        _titleBar.ApplyLayout(_state);
        _surfaceBar.Visibility = _state.BackVisible ? Visibility.Visible : Visibility.Collapsed;
        var stackSurfaceBar = false;
        if (_state.BackVisible)
        {
            _surfaceTitle.Text = Loc.Get("Settings_Title");
            var roomName = Loc.Get(RoomSwitcherState.RoomInfo[_state.Room].LabelKey);
            var status = Loc.Format(_state.StatusKey, roomName);
            Keys.Annotate(_back, Loc.Format("Shell_Back_Tip", roomName), "Esc");
            // The status line of the shell state (Settings open, read-only, Pro, About), read out with the Back button.
            AutomationProperties.SetHelpText(_back, status);

            var inf = new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity);
            _switcher.Measure(inf);
            _surfaceBar.Measure(inf);
            stackSurfaceBar = RoomSwitcherState.ShouldStackSurfaceBar(width, _switcher.DesiredSize.Width, _surfaceBar.DesiredSize.Width);
        }
        Grid.SetRow(_surfaceBar, 0);
        Grid.SetColumn(_surfaceBar, 0);
        Grid.SetColumnSpan(_surfaceBar, stackSurfaceBar ? 3 : 1);
        Grid.SetRow(_switcher, stackSurfaceBar ? 1 : 0);
        _switcherRow.RowSpacing = stackSurfaceBar ? 4 : 0;
        AutomationProperties.SetAutomationId(_surfaceBar, _state.Surface == ShellSurface.None ? "ShellSurfaceBar" : ShellRoutes.SurfaceAutomationId(_state.Surface));
        // The panel: narrow windows give it most of the width; its status line is read out with the Close button.
        _panel.Width = Math.Max(300, Math.Min(420, width - 32));
        if (_state.Panel != ShellPanel.None)
        {
            var roomName = Loc.Get(RoomSwitcherState.RoomInfo[_state.Room].LabelKey);
            AutomationProperties.SetHelpText(_panelClose, Loc.Format(_state.StatusKey, roomName));
            AutomationProperties.SetAutomationId(_panel, ShellRoutes.PanelAutomationId(_state.Panel));
        }
    }

    private void RefreshGuardLine()
    {
        // Both files can have something to say (after going back to an older version): each is named.
        var lines = new[] { _ctx.Hub.File.StatusLine(), _ctx.Hub.StateFile.StatusLine() }.OfType<(string Key, object[] Args)>().Select(l => Loc.Format(l.Key, l.Args)).ToList();
        if (lines.Count > 0)
        {
            _guardText.Text = string.Join(Environment.NewLine, lines);
            AutomationProperties.SetName(_guardLine, _guardText.Text);
            _guardLine.Visibility = Visibility.Visible;
        }
        else _guardLine.Visibility = Visibility.Collapsed;
    }

    private void CopyGuardDetails()
    {
        var text = _guardText.Text;
        foreach (var details in new[] { _ctx.Hub.File.Details(), _ctx.Hub.StateFile.Details() })
            if (details is { } d) text += Environment.NewLine + Environment.NewLine + Loc.Format(d.Key, d.Args);
        NoticeBar.CopyToClipboard(text);
    }

    // ---- title bar regions ----

    private bool _dragQueued;

    private void UpdateDragRegionsSoon()
    {
        if (_dragQueued) return;
        _dragQueued = true;
        DispatcherQueue.TryEnqueue(() => { _dragQueued = false; TickGuard.Run("main-drag-regions", UpdateDragRegions); });
    }

    // The caption (drag) region is the whole bar up to the caption buttons; each control in the bar passes its clicks
    // through. Recomputed on every size change and layout pass of the bar.
    private void UpdateDragRegions()
    {
        if (_root.XamlRoot is not { } root || _titleBar.ActualWidth <= 0) return;
        var scale = root.RasterizationScale;
        _titleBar.SetCaptionInset(AppWindow.TitleBar.RightInset / scale);
        var source = InputNonClientPointerSource.GetForWindowId(AppWindow.Id);
        var barWidth = Math.Max(1, Math.Min((int)Math.Ceiling(_titleBar.ActualWidth * scale), AppWindow.ClientSize.Width) - AppWindow.TitleBar.RightInset);
        RectInt32[] caption = [new(0, 0, barWidth, (int)Math.Ceiling(_titleBar.BarHeight * scale))];
        var pass = new List<RectInt32>();
        foreach (var element in _titleBar.InteractiveElements())
        {
            if (element.ActualWidth <= 0 || element.Visibility != Visibility.Visible) continue;
            var b = element.TransformToVisual(_root).TransformBounds(new Windows.Foundation.Rect(0, 0, element.ActualWidth, element.ActualHeight));
            pass.Add(new RectInt32((int)Math.Floor(b.X * scale), (int)Math.Floor(b.Y * scale), (int)Math.Ceiling(b.Width * scale), (int)Math.Ceiling(b.Height * scale)));
        }
        if (!caption.AsSpan().SequenceEqual(source.GetRegionRects(NonClientRegionKind.Caption))) source.SetRegionRects(NonClientRegionKind.Caption, caption);
        var rects = pass.ToArray();
        if (!rects.AsSpan().SequenceEqual(source.GetRegionRects(NonClientRegionKind.Passthrough))) source.SetRegionRects(NonClientRegionKind.Passthrough, rects);
    }

    // --debug-scene: the states a capture needs that a person reaches by a click. Each calls what the click calls.
    private void RunDebugScene(string scene)
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            TickGuard.Run("debug-scene-" + scene, () =>
            {
                if (scene.StartsWith("tour:", StringComparison.Ordinal) && int.TryParse(scene.AsSpan(5), out var tourStep))
                {
                    TourWindow.OpenForCapture(tourStep);
                    Logger.Log("scene tour: step " + tourStep + " open");
                    return;
                }
                switch (scene)
                {
                    case "language-sheet":
                        Logger.Log("scene language-sheet: " + (_settingsPage?.OpenLanguageSheet() == true ? "open" : "not opened"));
                        break;
                    case "remove-undo":
                        Logger.Log("scene remove-undo: " + (_settingsPage?.DebugRemoveFirstApp() == true ? "removed one app, toast up" : "no app to remove"));
                        break;
                    case "day-bottom":
                        Logger.Log("scene day-bottom: " + _home.ScrollDayColumnToEnd() + "; " + _home.RingValues());
                        break;
                }
            });
        };
        timer.Start();
    }

    // Capture and test runs write the measured fit of the switcher labels to the log: a label that needs more room than it
    // got is clipped. The capture harness reads these lines.
    private void LogFit()
    {
        if (!AppData.OffScreen) return;
        // One line per check, measured on the real controls after layout; the capture harness fails a run on CLIPPED.
        var clipped = false;
        var rooms = string.Join(", ", _switcher.Fit().Select(f =>
        {
            // Text measures up to a pixel wider than it lays out (layout rounding); more than that is a cut label.
            var bad = f.Needed > f.Given + 1.5;
            clipped |= bad;
            return $"{f.Room} {f.Needed:F0}/{f.Given:F0}";
        }));
        var pill = _titleBar.PaletteWidth;
        var bar = _titleBar.IsClipped();
        clipped |= bar;
        // The Today room: every piece of text, the dock, the rings and the ribbon stay inside the card that holds them.
        var room = _home.Fit();
        var roomBad = room.Where(r => r.Clipped).Select(r => $"{r.Name} {r.Detail}").ToList();
        clipped |= roomBad.Count > 0;
        Logger.Log($"shell fit: width {_root.ActualWidth:F0} narrow {_state.Narrow} rooms [{rooms}] pill {pill:F0} title bar {(bar ? "overlaps" : "fits")} today [{room.Count} checked{(roomBad.Count > 0 ? ": " + string.Join("; ", roomBad) : "")}] {(clipped ? "CLIPPED" : "ok")}");
    }

    // ---- visibility and lifetime ----

    public void HideMain()
    {
        SaveBounds();
        AppWindow.Hide();
        UpdateSurface();
    }

    internal async Task CaptureQaSnapshotAsync()
    {
        var snapshotDir = Environment.GetEnvironmentVariable("DESKPAL_QA_SNAPSHOT_DIR");
        if (!AppData.IsDebugRun || string.IsNullOrWhiteSpace(snapshotDir) || _root.XamlRoot is null) return;

        var fullDir = Path.GetFullPath(snapshotDir);
        var requestPath = Path.Combine(fullDir, "request.txt");
        if (!File.Exists(requestPath)) return;

        string? outPath = null;
        try
        {
            var requested = File.ReadAllText(requestPath).Trim();
            if (string.IsNullOrWhiteSpace(requested)) return;

            var candidate = Path.GetFullPath(Path.Combine(fullDir, requested));
            if (!candidate.StartsWith(fullDir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return;

            outPath = candidate;
            Directory.CreateDirectory(fullDir);

            await QaSnapshot.SaveAsync(_root, outPath);
        }
        catch (Exception ex)
        {
            if (outPath is not null)
            {
                try { File.WriteAllText(outPath + ".done", "error:" + ex.Message); } catch { }
            }
        }
    }

    public void Quit()
    {
        SaveBounds();
        _quit = true;
        _refresh.Stop();
        // Removals still waiting for their Undo toast are dropped, never committed: the items are still in the settings file.
        _settingsPage?.Exiting();
        FlyoutWindowTeardown.CloseOpenPopups(Content?.XamlRoot);
        _home.SetActive(false);
        _home.Dispose();
        Close();
    }

    private void UpdateSurface()
    {
        var shown = AppWindow.IsVisible && AppWindow.Presenter is not OverlappedPresenter { State: OverlappedPresenterState.Minimized };
        _home.SetActive(shown && _view == "today");
        if (shown) _refresh.Start(); else _refresh.Stop();
    }

    private void RestoreBounds()
    {
        var scale = GetDpiForWindow(WindowNative.GetWindowHandle(this)) / 96.0;
        var rect = new RectInt32(_ui.X, _ui.Y, _ui.Width, _ui.Height);
        if (AppData.OffScreen)
        {
            var (w, h) = OffscreenMode.ParseSize(Environment.GetEnvironmentVariable(OffscreenMode.SizeVariable)) ?? (1000, 700);
            AppWindow.MoveAndResize(new RectInt32(OffscreenMode.ParkX, OffscreenMode.ParkY, (int)(w * scale), (int)(h * scale)));
            return;
        }
        if (AppData.IsDebugRun && Environment.GetEnvironmentVariable("DESKPAL_DEBUG_WINPOS")?.Split(',') is [var px, var py]
            && int.TryParse(px, out var dx) && int.TryParse(py, out var dy))
        {
            AppWindow.MoveAndResize(new RectInt32(dx, dy, (int)(1000 * scale), (int)(700 * scale)));
            return;
        }
        if (AppData.DebugGesture is not null)
        {
            // Scripted gesture runs stay off the desktop; frames are checked through --debug-3d-dump.
            AppWindow.MoveAndResize(new RectInt32(-6000, 100, (int)(1000 * scale), (int)(700 * scale)));
            return;
        }
        if (_ui.Width >= 400 && _ui.Height >= 300)
        {
            var work = DisplayArea.GetFromRect(rect, DisplayAreaFallback.Nearest).WorkArea;
            var visible = rect.X < work.X + work.Width - 100 && rect.X + rect.Width > work.X + 100
                && rect.Y >= work.Y - 10 && rect.Y < work.Y + work.Height - 100;
            if (visible)
            {
                AppWindow.MoveAndResize(rect);
                return;
            }
        }
        AppWindow.Resize(new SizeInt32((int)(1000 * scale), (int)(700 * scale)));
    }

    private void SaveBounds()
    {
        if (AppData.OffScreen) return;
        if (AppWindow.Presenter is OverlappedPresenter { State: not OverlappedPresenterState.Restored }) return;
        var pos = AppWindow.Position;
        var size = AppWindow.Size;
        _ui.X = pos.X;
        _ui.Y = pos.Y;
        _ui.Width = size.Width;
        _ui.Height = size.Height;
        _saveUi();
    }

    // --offscreen: the window can never take focus (no-activate), has no taskbar button or Alt+Tab entry.
    // Its parked position is never saved as the window position (see SaveBounds).
    private void ParkOffscreen()
    {
        var hwnd = WindowNative.GetWindowHandle(this);
        const int GWL_EXSTYLE = -20;
        const long WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
        var style = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
        SetWindowLongPtr(hwnd, GWL_EXSTYLE, new IntPtr(style | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE));
        try { AppWindow.IsShownInSwitchers = false; } catch { }
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hWnd);

    private static void ApplyTaskbarIcon(nint hwnd, string iconPath)
    {
        if (hwnd == 0 || !File.Exists(iconPath)) return;
        const uint IMAGE_ICON = 1;
        const uint LR_LOADFROMFILE = 0x0010;
        const uint LR_DEFAULTSIZE = 0x0040;
        const uint WM_SETICON = 0x0080;
        var small = LoadImage(0, iconPath, IMAGE_ICON, 16, 16, LR_LOADFROMFILE);
        var big = LoadImage(0, iconPath, IMAGE_ICON, 0, 0, LR_LOADFROMFILE | LR_DEFAULTSIZE);
        if (small != 0) SendMessage(hwnd, WM_SETICON, 0, small);
        if (big != 0) SendMessage(hwnd, WM_SETICON, 1, big);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint LoadImage(nint hInst, string name, uint type, int cx, int cy, uint fuLoad);

    [DllImport("user32.dll")]
    private static extern nint SendMessage(nint hWnd, uint msg, nint wParam, nint lParam);
}
