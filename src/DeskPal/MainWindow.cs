using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using DeskPal.Core;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Portal.Shell.Flyouts;
using Windows.Graphics;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using Windows.System;
using WinRT.Interop;

namespace DeskPal;

// The app's real window. Closing only hides it, so the tray app is never left without its window object;
// the Home page's 3D surface sleeps whenever this window is hidden, minimized or on another page.
public sealed class MainWindow : Window
{
    private readonly MainContext _ctx;
    private readonly MainWindowUi _ui;
    private readonly Action _saveUi;
    private readonly Action _firstClose;
    private readonly NavigationView _nav = new();
    private readonly NavigationViewItem _homeItem = new() { Content = Loc.Get("Main_Nav_Home"), Icon = new SymbolIcon(Symbol.Home), Tag = "home" };
    private readonly HomePage _home;
    private TodayPage? _todayPage;
    private BloopPage? _bloopPage;
    private GardenPage? _gardenPage;
    private AboutPage? _aboutPage;
    private ProPage? _proPage;
    private SettingsPage? _settingsPage;
    private string _page = "home";
    private bool _quit;
    private string? _pendingPage;

    public MainWindow(MainContext ctx, MainWindowUi ui, Action saveUi, Action firstClose)
    {
        _ctx = ctx;
        _ui = ui;
        _saveUi = saveUi;
        _firstClose = firstClose;
        _home = new HomePage(ctx);

        Title = Loc.Get("Main_Title");
        SystemBackdrop = new Microsoft.UI.Xaml.Media.MicaBackdrop();
        var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "deskpal.ico");
        AppWindow.SetIcon(iconPath);
        ApplyTaskbarIcon(WinRT.Interop.WindowNative.GetWindowHandle(this), iconPath);
        RestoreBounds();
        if (AppData.OffScreen) ParkOffscreen();

        _nav.PaneDisplayMode = NavigationViewPaneDisplayMode.Auto;
        _nav.CompactModeThresholdWidth = 640;
        _nav.ExpandedModeThresholdWidth = 900;
        _nav.IsBackButtonVisible = NavigationViewBackButtonVisible.Collapsed;
        _nav.IsSettingsVisible = true;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(_homeItem, "MainNavHome");
        _nav.MenuItems.Add(_homeItem);
        var todayItem = new NavigationViewItem { Content = Loc.Get("Main_Nav_Today"), Icon = new SymbolIcon(Symbol.Calendar), Tag = "today" };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(todayItem, "MainNavToday");
        _nav.MenuItems.Add(todayItem);
        var bloopItem = new NavigationViewItem { Content = Loc.Get("Main_Nav_Bloop"), Icon = new SymbolIcon(Symbol.Emoji2), Tag = "bloop" };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(bloopItem, "MainNavBloop");
        _nav.MenuItems.Add(bloopItem);
        var gardenItem = new NavigationViewItem { Content = Loc.Get("Main_Nav_Garden"), Icon = new SymbolIcon(Symbol.Favorite), Tag = "garden" };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(gardenItem, "MainNavGarden");
        _nav.MenuItems.Add(gardenItem);
        var proItem = new NavigationViewItem { Content = Loc.Get("Main_Nav_Pro"), Icon = new SymbolIcon(Symbol.OutlineStar), Tag = "pro" };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(proItem, "MainNavPro");
        _nav.FooterMenuItems.Add(proItem);
        var aboutItem = new NavigationViewItem { Content = Loc.Get("Main_Nav_About"), Icon = new SymbolIcon(Symbol.Help), Tag = "about" };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(aboutItem, "MainNavAbout");
        _nav.FooterMenuItems.Add(aboutItem);
        BuildTrialChip();
        _nav.SelectionChanged += (_, e) =>
            TickGuard.Run("main-nav", () => Show(e.IsSettingsSelected ? "settings" : (e.SelectedItem as NavigationViewItem)?.Tag as string ?? "home"));
        _nav.DisplayModeChanged += (_, _) => UpdateMinimalContentPadding();
        _nav.Loaded += (_, _) => UpdateMinimalContentPadding();
        Content = _nav;
        Appearance.Register(this, _nav, Appearance.Role.Chrome);
        _nav.SelectedItem = _homeItem;
        AddShortcuts();
        AddSearchItem();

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
        };
        VisibilityChanged += (_, _) => TickGuard.Run("main-visibility", UpdateSurface);
    }

    // A small Pro-coloured chip at the foot of the pane during the trial (and after it ends, until the summary is read).
    // It opens the Pro page; the explanation sits in its tooltip.
    private void BuildTrialChip()
    {
        var label = new TextBlock { FontSize = 12, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = ProMark.Foreground(), TextTrimming = TextTrimming.CharacterEllipsis };
        var trialIcon = new FontIcon { Glyph = "", FontSize = 12, Foreground = ProMark.Foreground() };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(trialIcon, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        var face = new Border
        {
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(8, 4, 8, 5),
            Background = ProMark.Background(),
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Children = { trialIcon, label },
            },
        };
        var chip = new Button
        {
            Content = face,
            Padding = new Thickness(0),
            Margin = new Thickness(12, 4, 12, 8),
            Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Left,
            Visibility = Visibility.Collapsed,
        };
        ToolTipService.SetToolTip(chip, Loc.Get("Pro_Chip_Tip"));
        chip.Click += (_, _) => TickGuard.Run("main-trial-chip", () => Navigate("pro"));
        _nav.PaneFooter = chip;

        void Update()
        {
            var text = Pro.ChipText();
            chip.Visibility = text is null ? Visibility.Collapsed : Visibility.Visible;
            if (text is null) return;
            label.Text = text;
            ToolTipService.SetToolTip(chip, text + ". " + Loc.Get("Pro_Chip_Tip"));
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(chip, text);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(chip, Loc.Get("Pro_Chip_Tip"));
            // A narrow pane shows the star alone; the words appear with the open pane.
            label.Visibility = _nav.IsPaneOpen ? Visibility.Visible : Visibility.Collapsed;
            chip.Margin = _nav.IsPaneOpen ? new Thickness(12, 4, 12, 8) : new Thickness(6, 4, 6, 8);
        }
        _nav.PaneOpening += (_, _) => DispatcherQueue.TryEnqueue(Update);
        _nav.PaneClosing += (_, _) => DispatcherQueue.TryEnqueue(Update);
        _nav.DisplayModeChanged += (_, _) => DispatcherQueue.TryEnqueue(Update);
        Action onProChanged = () => DispatcherQueue.TryEnqueue(Update);
        Pro.Changed += onProChanged;
        Closed += (_, _) => Pro.Changed -= onProChanged;
        _nav.Loaded += (_, _) => Update();
        Activated += (_, _) => Update();
        Update();
    }

    // A visible way into the Ctrl+K palette: a pane item that opens it instead of selecting a page.
    private void AddSearchItem()
    {
        var search = new NavigationViewItem { Content = Loc.Get("Nav_Search"), Icon = new SymbolIcon(Symbol.Find), SelectsOnInvoked = false };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(search, Loc.Get("Nav_Search"));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(search, "MainNavSearch");
        Keys.Annotate(search, Loc.Get("Nav_Search_Tip"), "Ctrl+K");
        _nav.MenuItems.Insert(0, search);
        _nav.ItemInvoked += (_, e) =>
        {
            if (ReferenceEquals(e.InvokedItemContainer, search))
                TickGuard.Run("main-search", () => CommandPaletteFlyout.Show(_nav, _ctx, search));
        };
    }

    // Ctrl+1..9 jump to the nav pages in order (top items, then Pro and About); Ctrl+, opens Settings.
    private void AddShortcuts()
    {
        var items = _nav.MenuItems.Concat(_nav.FooterMenuItems).OfType<NavigationViewItem>().Take(9).ToList();
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            var key = VirtualKey.Number1 + i;
            var accel = new KeyboardAccelerator { Key = key, Modifiers = VirtualKeyModifiers.Control };
            accel.Invoked += (_, e) => { e.Handled = true; TickGuard.Run("main-shortcut", () => _nav.SelectedItem = item); };
            _nav.KeyboardAccelerators.Add(accel);
            Keys.Annotate(item, item.Content?.ToString() ?? "", $"Ctrl+{i + 1}");
        }
        var settings = new KeyboardAccelerator { Key = (VirtualKey)0xBC /* VK_OEM_COMMA */, Modifiers = VirtualKeyModifiers.Control };
        settings.Invoked += (_, e) => { e.Handled = true; TickGuard.Run("main-shortcut", () => Navigate("settings")); };
        _nav.KeyboardAccelerators.Add(settings);
        var palette = new KeyboardAccelerator { Key = VirtualKey.K, Modifiers = VirtualKeyModifiers.Control };
        palette.Invoked += (_, e) => { e.Handled = true; TickGuard.Run("main-shortcut", () => CommandPaletteFlyout.Show(_nav, _ctx)); };
        _nav.KeyboardAccelerators.Add(palette);
        var paletteAlt = new KeyboardAccelerator { Key = VirtualKey.P, Modifiers = VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift };
        paletteAlt.Invoked += (_, e) => { e.Handled = true; TickGuard.Run("main-shortcut", () => CommandPaletteFlyout.Show(_nav, _ctx)); };
        _nav.KeyboardAccelerators.Add(paletteAlt);
        _nav.Loaded += (_, _) =>
        {
            if (_pendingPage is { } pending)
            {
                _pendingPage = null;
                TickGuard.Run("main-pending-nav", () => Navigate(pending));
            }
            if (_nav.SettingsItem is NavigationViewItem s)
            {
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(s, "MainNavSettings");
                Keys.Annotate(s, s.Content?.ToString() ?? "", "Ctrl+,");
            }
        };
    }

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

    public void Navigate(string tag)
    {
        // "settings#<heading>" opens Settings scrolled to that section (the tour uses it).
        string? section = null;
        if (tag.IndexOf('#') is var hash and > 0) { section = tag[(hash + 1)..]; tag = tag[..hash]; }
        // The settings item only exists once the NavigationView has loaded, so an early request waits for Loaded.
        if (!_nav.IsLoaded) { _pendingPage = section is null ? tag : tag + "#" + section; return; }
        if (tag == "settings") _nav.SelectedItem = _nav.SettingsItem;
        else
            foreach (var o in _nav.MenuItems.Concat(_nav.FooterMenuItems))
                if (o is NavigationViewItem { Tag: string t } item && t == tag) _nav.SelectedItem = item;
        if (section is not null && tag == "settings") _settingsPage?.ScrollToSection(section);
    }

    public void HideMain()
    {
        SaveBounds();
        AppWindow.Hide();
        UpdateSurface();
    }

    public void ShowCommandPalette() => CommandPaletteFlyout.Show(_nav, _ctx);

    internal async Task CaptureQaSnapshotAsync()
    {
        var snapshotDir = Environment.GetEnvironmentVariable("DESKPAL_QA_SNAPSHOT_DIR");
        if (!AppData.IsDebugRun || string.IsNullOrWhiteSpace(snapshotDir) || _nav.XamlRoot is null) return;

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

            var rtb = new RenderTargetBitmap();
            await rtb.RenderAsync(_nav);
            var w = rtb.PixelWidth;
            var h = rtb.PixelHeight;
            var pixels = (await rtb.GetPixelsAsync()).ToArray();
            if (w <= 0 || h <= 0 || pixels.Length < w * h * 4) return;

            var dark = _nav.ActualTheme == ElementTheme.Dark;
            byte bg = dark ? (byte)0x20 : (byte)0xF3;
            for (var i = 0; i + 3 < pixels.Length; i += 4)
            {
                var a = pixels[i + 3];
                if (a < 255)
                {
                    var inv = 255 - a;
                    pixels[i] = (byte)Math.Min(255, pixels[i] + (bg * inv) / 255);
                    pixels[i + 1] = (byte)Math.Min(255, pixels[i + 1] + (bg * inv) / 255);
                    pixels[i + 2] = (byte)Math.Min(255, pixels[i + 2] + (bg * inv) / 255);
                    pixels[i + 3] = 255;
                }
            }

            using (var ms = new InMemoryRandomAccessStream())
            {
                var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, ms);
                encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, (uint)w, (uint)h, 96, 96, pixels);
                await encoder.FlushAsync();
                ms.Seek(0);
                using var outStream = File.Create(outPath);
                await ms.AsStreamForRead().CopyToAsync(outStream);
            }

            File.WriteAllText(outPath + ".done", "ok");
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
        FlyoutWindowTeardown.CloseOpenPopups(Content?.XamlRoot);
        _home.SetActive(false);
        _home.Dispose();
        _todayPage?.Dispose();
        Close();
    }

    private void Show(string tag)
    {
        _page = tag;
        _nav.Content = tag switch
        {
            "today" => _todayPage ??= new TodayPage(_ctx),
            "bloop" => _bloopPage ??= new BloopPage(_ctx),
            "garden" => _gardenPage ??= new GardenPage(_ctx),
            "about" => _aboutPage ??= new AboutPage(_ctx),
            "pro" => _proPage ??= new ProPage(_ctx),
            "settings" => _settingsPage ??= new SettingsPage(_ctx.Hub, () => WindowNative.GetWindowHandle(this)),
            _ => _home,
        };
        UpdateMinimalContentPadding();
        UpdateSurface();
    }

    private void UpdateMinimalContentPadding()
    {
        if (_nav.Content is FrameworkElement page)
            page.Margin = _nav.DisplayMode == NavigationViewDisplayMode.Minimal
                ? new Thickness(0, 46, 0, 0)
                : new Thickness(0);
    }

    private void UpdateSurface()
    {
        var shown = AppWindow.IsVisible && AppWindow.Presenter is not OverlappedPresenter { State: OverlappedPresenterState.Minimized };
        _home.SetActive(shown && _page == "home");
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
