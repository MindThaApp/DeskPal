using DeskPal.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

namespace DeskPal;

// The main window's 40 px title bar: the app menu on the icon, the "Find or do anything" palette pill, the Pro trial chip,
// the Pause split button and the gear. The window's caption buttons sit in the right inset; every other empty part drags
// (MainWindow sets the caption and passthrough regions from InteractiveElements).
internal sealed class ShellTitleBar : Grid
{
    public const double Height40 = 40;

    private readonly MainContext _ctx;
    private readonly Button _menuButton;
    private readonly Button _palette;
    private readonly TextBlock _paletteText;
    private readonly Button _proChip;
    private readonly TextBlock _proText;
    private readonly SplitButton _pause;
    private readonly TextBlock _pauseText;
    private readonly FontIcon _pauseIcon;
    private readonly Button _gear;
    private readonly StackPanel _left;
    private readonly StackPanel _right;
    private readonly ColumnDefinition _captionColumn = new() { Width = new GridLength(138) };
    private DayState? _day;
    private bool _proAllowed = true;

    public event Action<string>? MenuCommand;
    public event Action<FrameworkElement>? PaletteRequested;
    public event Action? SettingsRequested;
    public event Action? ProRequested;
    // Raised after a pause action so the window can refresh what depends on the day state.
    public event Action? DayChanged;

    public ShellTitleBar(MainContext ctx)
    {
        _ctx = ctx;
        Height = Height40;
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ColumnDefinitions.Add(_captionColumn);

        // ---- left: the app icon opens the app menu; the name next to it is part of the drag area ----
        var icon = new Image
        {
            Width = 24,
            Height = 24,
            // The app's own icon file (the Store tile images exist only inside the package).
            Source = new BitmapImage(new Uri(Path.Combine(AppContext.BaseDirectory, "Assets", "deskpal.ico"))) { DecodePixelWidth = 48 },
        };
        AutomationProperties.SetAccessibilityView(icon, AccessibilityView.Raw);
        var chevron = new FontIcon { Glyph = "\uE70D", FontSize = 10, Style = DpStyles.SecondaryIcon };
        AutomationProperties.SetAccessibilityView(chevron, AccessibilityView.Raw);
        _menuButton = new Button
        {
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { icon, chevron } },
            Padding = new Thickness(6, 4, 6, 4),
            Margin = new Thickness(2, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Style = (Style)Application.Current.Resources["DpTitleBarButtonStyle"],
            Flyout = BuildAppMenu(),
        };
        AutomationProperties.SetAutomationId(_menuButton, ShellRoutes.AppMenuId);
        AutomationProperties.SetName(_menuButton, Loc.Get("Shell_AppMenu_Name"));
        ToolTipService.SetToolTip(_menuButton, Loc.Get("Shell_AppMenu_Tip"));
        AutomationProperties.SetHelpText(_menuButton, Loc.Get("Shell_AppMenu_Tip"));
        var title = new TextBlock
        {
            Text = Loc.Get("Main_Title"),
            FontSize = 13,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(6, 0, 12, 1),
            IsHitTestVisible = false,
            Style = (Style)Application.Current.Resources["DpAppTitleStyle"],
        };
        _left = new StackPanel { Orientation = Orientation.Horizontal, Children = { _menuButton, title }, VerticalAlignment = VerticalAlignment.Center };
        Children.Add(_left);

        // ---- centre: the palette pill (Ctrl+K), a 30 px pill with the keycap at its end ----
        var search = new FontIcon { Glyph = "\uE721", FontSize = 13, Style = DpStyles.SecondaryIcon };
        AutomationProperties.SetAccessibilityView(search, AccessibilityView.Raw);
        _paletteText = new TextBlock
        {
            Text = Loc.Get("Shell_Palette_Pill"),
            FontSize = 13,
            Style = DpStyles.Secondary,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var keycap = new Border
        {
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(6, 1, 6, 2),
            BorderThickness = new Thickness(1),
            Style = (Style)Application.Current.Resources["DpKeycapStyle"],
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = "Ctrl K", FontSize = 11, Style = DpStyles.Secondary },
        };
        AutomationProperties.SetAccessibilityView(keycap, AccessibilityView.Raw);
        var pillContent = new Grid { ColumnSpacing = 8 };
        pillContent.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        pillContent.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        pillContent.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        pillContent.Children.Add(search);
        Grid.SetColumn(_paletteText, 1);
        pillContent.Children.Add(_paletteText);
        Grid.SetColumn(keycap, 2);
        pillContent.Children.Add(keycap);
        _palette = new Button
        {
            Content = pillContent,
            Height = 30,
            // Up to the model's width, centred; it gives way (the hint trims) before anything else in the bar is clipped.
            MaxWidth = 420,
            MinWidth = 120,
            Margin = new Thickness(8, 0, 8, 0),
            Padding = new Thickness(12, 0, 4, 0),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Center,
            Style = (Style)Application.Current.Resources["DpPalettePillStyle"],
        };
        AutomationProperties.SetAutomationId(_palette, ShellRoutes.PaletteId);
        AutomationProperties.SetName(_palette, Loc.Get("Shell_Palette_Pill"));
        Keys.Annotate(_palette, Loc.Get("Shell_Palette_Tip"), "Ctrl+K");
        _palette.Click += (_, _) => TickGuard.Run("titlebar-palette", () => PaletteRequested?.Invoke(_palette));
        Grid.SetColumn(_palette, 1);
        Children.Add(_palette);

        // ---- right: Pro trial chip, Pause split button, gear ----
        _proText = new TextBlock { MaxWidth = 200, FontSize = 12, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Style = (Style)Application.Current.Resources["DpProTextStyle"], TextTrimming = TextTrimming.CharacterEllipsis };
        var star = new FontIcon { Glyph = "\uE734", FontSize = 12, Style = (Style)Application.Current.Resources["DpProIconStyle"] };
        AutomationProperties.SetAccessibilityView(star, AccessibilityView.Raw);
        _proChip = new Button
        {
            Content = new Border
            {
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(10, 4, 10, 5),
                Style = (Style)Application.Current.Resources["DpProBadgeStyle"],
                Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { star, _proText } },
            },
            Padding = new Thickness(0),
            Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Style = (Style)Application.Current.Resources["DpTitleBarButtonStyle"],
            Visibility = Visibility.Collapsed,
        };
        AutomationProperties.SetAutomationId(_proChip, ShellRoutes.ProChipId);
        _proChip.Click += (_, _) => TickGuard.Run("titlebar-pro-chip", () => ProRequested?.Invoke());

        _pauseIcon = new FontIcon { Glyph = "\uE769", FontSize = 13 };
        AutomationProperties.SetAccessibilityView(_pauseIcon, AccessibilityView.Raw);
        _pauseText = new TextBlock { FontSize = 13, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 160 };
        _pause = new SplitButton
        {
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { _pauseIcon, _pauseText } },
            Height = 30,
            Padding = new Thickness(10, 0, 8, 0),
            Margin = new Thickness(0, 0, 4, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Flyout = BuildPauseMenu(),
        };
        AutomationProperties.SetAutomationId(_pause, ShellRoutes.PauseId);
        _pause.Click += (_, _) => TickGuard.Run("titlebar-pause", OnPausePrimary);

        _gear = new Button
        {
            Content = new FontIcon { Glyph = "\uE713", FontSize = 15 },
            Width = 36,
            Height = 32,
            Padding = new Thickness(0),
            Margin = new Thickness(0, 0, 4, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Style = (Style)Application.Current.Resources["DpTitleBarButtonStyle"],
        };
        AutomationProperties.SetAutomationId(_gear, ShellRoutes.GearId);
        AutomationProperties.SetName(_gear, Loc.Get("Settings_Title"));
        Keys.Annotate(_gear, Loc.Get("Shell_Settings_Tip"), "Ctrl+,");
        _gear.Click += (_, _) => TickGuard.Run("titlebar-gear", () => SettingsRequested?.Invoke());

        _right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { _proChip, _pause, _gear } };
        Grid.SetColumn(_right, 2);
        Children.Add(_right);
        Refresh();
    }

    // Everything in the bar that takes its own clicks; the rest of the bar drags the window.
    public IEnumerable<FrameworkElement> InteractiveElements()
    {
        yield return _menuButton;
        yield return _palette;
        if (_proChip.Visibility == Visibility.Visible) yield return _proChip;
        if (_pause.Visibility == Visibility.Visible) yield return _pause;
        yield return _gear;
    }

    public FrameworkElement MenuAnchor => _menuButton;

    // The palette pill's laid-out width (it gives way before other controls do; below its minimum something is clipped).
    public double PaletteWidth => _palette.ActualWidth;

    // Measured after layout: true when the left group, the pill, the right group and the caption buttons overlap or the right
    // group did not get the width it asked for.
    public bool IsClipped()
    {
        if (FlowDirection == FlowDirection.RightToLeft) return _right.DesiredSize.Width > _right.ActualWidth + 0.5;
        double X(FrameworkElement e) => e.TransformToVisual(this).TransformPoint(new Windows.Foundation.Point(0, 0)).X;
        var leftEnd = X(_left) + _left.ActualWidth;
        var pillStart = X(_palette);
        var pillEnd = pillStart + _palette.ActualWidth;
        var rightStart = X(_right);
        var captionStart = ActualWidth - _captionColumn.ActualWidth;
        return leftEnd > pillStart + 0.5 || pillEnd > rightStart + 0.5 || rightStart + _right.ActualWidth > captionStart + 0.5
            || _right.DesiredSize.Width > _right.ActualWidth + 0.5;
    }

    // Width of the system caption buttons, in device-independent pixels.
    public void SetCaptionInset(double dip) => _captionColumn.Width = new GridLength(Math.Max(0, dip));

    public void ApplyLayout(RoomSwitcherState state)
    {
        _palette.MaxWidth = state.PalettePillWidth;
        _pauseText.MaxWidth = state.Narrow ? 110 : 160;
        _proAllowed = state.ProChipInTitleBar;
        RefreshPro();
    }

    public void Refresh()
    {
        RefreshPro();
        RefreshPause();
    }

    // One state model (ProChipState) decides the chip: Free and Owned show the plain Pro mark, a trial counts its days, an ended
    // trial says so until its summary is read. It is in the bar in every Pro state; only a narrow window moves it to the app menu.
    private void RefreshPro()
    {
        var chip = ProChipState.Evaluate(new ProChipInput(Pro.State, Pro.SummaryDue, !_proAllowed));
        _proChip.Visibility = chip.InTitleBar ? Visibility.Visible : Visibility.Collapsed;
        var text = chip.TextArg is { } n ? Loc.Format(chip.TextKey, n) : Loc.Get(chip.TextKey);
        var tip = Loc.Get(chip.TipKey);
        _proText.Text = text;
        AutomationProperties.SetName(_proChip, text);
        ToolTipService.SetToolTip(_proChip, text + ". " + tip);
        AutomationProperties.SetHelpText(_proChip, tip);
    }

    // One state model (DayState) decides the button: Pause 30 min, Resume or End focus; hidden when there is nothing to
    // pause (all reminders off, outside working hours).
    private void RefreshPause()
    {
        _day = HomeInfo.Day(_ctx.Scheduler, _ctx.Hub.Settings);
        var control = _day.PauseResume;
        _pause.Visibility = control.Visible ? Visibility.Visible : Visibility.Collapsed;
        if (!control.Visible) return;
        var label = Loc.Get(control.LabelKey ?? "Common_Pause30");
        _pauseText.Text = label;
        _pauseIcon.Glyph = _day.Resume.Visible || _day.EndFocus.Visible ? "\uE768" : "\uE769";
        AutomationProperties.SetName(_pause, label);
        var tip = Loc.Get("Quick_Tile_Pause_Tip");
        ToolTipService.SetToolTip(_pause, label + ". " + tip);
        AutomationProperties.SetHelpText(_pause, tip);
        _pause.IsEnabled = control.Enabled;
    }

    private void OnPausePrimary()
    {
        var day = _day ?? HomeInfo.Day(_ctx.Scheduler, _ctx.Hub.Settings);
        _ctx.Scheduler.Execute(day.Resume.Visible ? new ResumeCommand() : day.EndFocus.Visible ? new FocusOffCommand() : new PauseCommand(Minutes: 30));
        Refresh();
        DayChanged?.Invoke();
    }

    private MenuFlyout BuildPauseMenu()
    {
        var menu = new MenuFlyout { Placement = FlyoutPlacementMode.BottomEdgeAlignedRight };
        void Add(string key, PauseCommand command, string id)
        {
            var item = new MenuFlyoutItem { Text = Loc.Get(key) };
            AutomationProperties.SetAutomationId(item, id);
            item.Click += (_, _) => TickGuard.Run("titlebar-pause-menu", () =>
            {
                _ctx.Scheduler.Execute(command);
                Refresh();
                DayChanged?.Invoke();
            });
            menu.Items.Add(item);
        }
        Add("Home_Pause30.Text", new PauseCommand(Minutes: 30), "ShellPause30");
        Add("Home_Pause1h.Text", new PauseCommand(Minutes: 60), "ShellPause1h");
        Add("Home_PauseTomorrow.Text", new PauseCommand(UntilTomorrow: true), "ShellPauseTomorrow");
        return menu;
    }

    private MenuFlyout BuildAppMenu()
    {
        var menu = new MenuFlyout { Placement = FlyoutPlacementMode.BottomEdgeAlignedLeft };
        foreach (var entry in ShellRoutes.AppMenu)
        {
            if (entry.SeparatorBefore) menu.Items.Add(new MenuFlyoutSeparator());
            var item = new MenuFlyoutItem { Text = Loc.Get(entry.LabelKey) };
            AutomationProperties.SetAutomationId(item, "ShellMenu_" + entry.Id);
            if (entry.Shortcut is { } keys)
            {
                item.KeyboardAcceleratorTextOverride = keys;
                AutomationProperties.SetAcceleratorKey(item, keys);
            }
            var id = entry.Id;
            item.Click += (_, _) => TickGuard.Run("app-menu-" + id, () => MenuCommand?.Invoke(id));
            menu.Items.Add(item);
        }
        return menu;
    }
}
