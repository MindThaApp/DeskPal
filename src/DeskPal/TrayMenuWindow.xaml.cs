using DeskPal.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Portal.Shell.Flyouts;

namespace DeskPal;

// Right-click panel: an info strip on top, then menu-style rows. It is a window rather than a MenuFlyout so it can host the strip.
public sealed partial class TrayMenuWindow : LightDismissWindow
{
    private const string Check = "";
    private const string ChevronDown = "";
    private const string ChevronUp = "";

    private (object Hover, object Pressed)? _softHover;
    private readonly TrayContext _ctx;
    private readonly TrayPanelHost _host;
    private readonly Button _resume;
    private readonly Button _stretchNow;
    private readonly Button _pauseToggle;
    private readonly FontIcon _pauseChevron;
    private readonly StackPanel _pauseSub = new() { Spacing = 2, Visibility = Visibility.Collapsed };
    private readonly Button _styleToggle;
    private readonly FontIcon _styleChevron;
    private readonly StackPanel _styleSub = new() { Spacing = 2, Visibility = Visibility.Collapsed };
    private readonly (string Key, Button Button, FontIcon Trail)[] _styles;
    private readonly (Button Button, FontIcon Trail) _animate;
    private readonly (Button Button, FontIcon Trail) _crash;

    public TrayMenuWindow(TrayContext ctx)
    {
        _ctx = ctx;
        InitializeComponent();
        Appearance.Register(this, Root, Appearance.Role.Surface);
        ApplyRowHighlight();
        Action onAppearance = () => TickGuard.Run("tray-menu-highlight", ApplyRowHighlight);
        Appearance.Applied += onAppearance;
        Closed += (_, _) => Appearance.Applied -= onAppearance;

        AddRow("", Loc.Get("Tray_Open"), () => _ctx.OpenMain(null), bold: true);
        _stretchNow = AddRow("", Loc.Get("Tray_StretchNow"), () => _ctx.Scheduler.Execute(new TestNudgeCommand())).Button;

        (_pauseToggle, _pauseChevron) = AddExpander("", Loc.Get("Tray_Pause"), _pauseSub);
        AddRow("", Loc.Get("Tray_Pause30"), () => _ctx.Scheduler.Execute(new PauseCommand(Minutes: 30)), into: _pauseSub, indent: 36);
        AddRow("", Loc.Get("Tray_Pause1h"), () => _ctx.Scheduler.Execute(new PauseCommand(Minutes: 60)), into: _pauseSub, indent: 36);
        AddRow("", Loc.Get("Tray_PauseTomorrow"), () => _ctx.Scheduler.Execute(new PauseCommand(UntilTomorrow: true)), into: _pauseSub, indent: 36);
        _resume = AddRow("", Loc.Get("Tray_Resume"), () => _ctx.Scheduler.Execute(new ResumeCommand())).Button;

        (_styleToggle, _styleChevron) = AddExpander("", Loc.Get("Tray_Style"), _styleSub);
        _styles =
        [
            StyleRow("flat", Loc.Get("Bloop_Style_Flat")),
            StyleRow("soft3d", Loc.Get("Bloop_Style_Soft3d")),
            StyleRow("3d", Loc.Get("Bloop_Style_3d")),
        ];

        _animate = AddRow("", Loc.Get("Tray_AnimateIcon"), () => _ctx.ToggleAnimateTray(), keepOpen: true);
        _crash = AddRow("", Loc.Get("Tray_CrashReports"), () => _ctx.ToggleCrashReports(), keepOpen: true);
        AddRow("", Loc.Get("SendFeedback"), () => FeedbackLink.Open());
        AddRow("", Loc.Get("Tray_Settings"), () => _ctx.OpenMain("settings"));
        var exitButton = AddRow("", Loc.Get("Tray_Exit"), () => _ctx.Exit(), into: ExitRows).Button;
        AutomationProperties.SetAutomationId(exitButton, "TrayExitButton");

        var controller = InitializeFlyout(Root);
        _host = new TrayPanelHost(this, Root, 340, controller, Scroller);
        Action onHubChanged = () => TickGuard.Run("tray-menu-settings", () => { if (_host.IsOpen) Refresh(); });
        _ctx.Hub.Changed += onHubChanged;
        Closed += (_, _) => _ctx.Hub.Changed -= onHubChanged;
    }

    // Under High Contrast the hovered and pressed row is filled with the system Highlight colours (the soft fill is the
    // window colour there, so the row would not change at all).
    private void ApplyRowHighlight()
    {
        _softHover ??= (Root.Resources["ButtonBackgroundPointerOver"], Root.Resources["ButtonBackgroundPressed"]);
        if (!Appearance.HighContrast())
        {
            Root.Resources["ButtonBackgroundPointerOver"] = _softHover.Value.Hover;
            Root.Resources["ButtonBackgroundPressed"] = _softHover.Value.Pressed;
            Root.Resources.Remove("ButtonForegroundPointerOver");
            Root.Resources.Remove("ButtonForegroundPressed");
            return;
        }
        var fill = new SolidColorBrush(Appearance.SystemColour("SystemColorHighlightColor"));
        var text = new SolidColorBrush(Appearance.SystemColour("SystemColorHighlightTextColor"));
        Root.Resources["ButtonBackgroundPointerOver"] = fill;
        Root.Resources["ButtonBackgroundPressed"] = fill;
        Root.Resources["ButtonForegroundPointerOver"] = text;
        Root.Resources["ButtonForegroundPressed"] = text;
    }

    public bool IsOpen => _host.IsOpen;

    public new bool JustDeactivated => _host.JustDeactivated;

    public TrayClickAction HandleTrayClick() => _host.HandleTrayClick();

    public void ShowPanel(TrayAnchor anchor)
    {
        _pauseSub.Visibility = Visibility.Collapsed;
        _styleSub.Visibility = Visibility.Collapsed;
        Refresh();
        _host.Show(anchor);
        (Rows.Children.FirstOrDefault() as Control)?.Focus(FocusState.Programmatic);
    }

    public void HidePanel() => _host.Hide();

    public void QuitPanel()
    {
        FlyoutWindowTeardown.CloseOpenPopups(Content?.XamlRoot);
        _host.Quit();
    }

    public void Refresh()
    {
        var s = _ctx.Scheduler;
        var settings = _ctx.Hub.Settings;
        GreetingText.Text = HomeInfo.Greeting(DateTime.Now.Hour);
        var now = TimeProvider.System.GetLocalNow();
        var day = HomeInfo.Day(s, settings, now);
        // The status line (one cause) with the next break under it when it is not the status itself.
        NextText.Text = day.ShowNextUpLine ? Loc.Format("Tray_NextUp", HomeInfo.NextUp(s)) : HomeInfo.StatusLine(day, now);
        HoldsText.Text = day.ShowNextUpLine ? HomeInfo.StatusLine(day, now) : "";
        ToolTipService.SetToolTip(HoldsText, day.MoreHolds > 0 ? HomeInfo.MoreHoldsTooltip(day) : null);
        HoldsText.Visibility = HoldsText.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        StatsText.Text = Loc.Format("Tray_Today", s.StretchesToday, s.EyeBreaksToday, s.WalksToday);
        _resume.Visibility = day.Resume.Visible ? Visibility.Visible : Visibility.Collapsed;
        _pauseToggle.Visibility = day.PauseResume.Visible ? Visibility.Visible : Visibility.Collapsed;
        if (!day.PauseResume.Visible) _pauseSub.Visibility = Visibility.Collapsed;
        _stretchNow.IsEnabled = day.StretchNow.Enabled;
        ToolTipService.SetToolTip(_stretchNow, day.StretchNow.Enabled ? null : Loc.Get(day.StretchNow.DisabledReasonKey ?? DayState.BreakShowingReason));

        var current = settings.AvatarStyle is "soft3d" or "3d" ? settings.AvatarStyle : "flat";
        foreach (var (key, button, trail) in _styles) SetChecked(button, trail, key == current);
        SetChecked(_animate.Button, _animate.Trail, settings.AnimateTray);
        SetChecked(_crash.Button, _crash.Trail, settings.CrashReports == CrashReportingMode.Always);
        _host.Relayout();
    }

    private static void SetChecked(Button button, FontIcon trail, bool on)
    {
        trail.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        var name = AutomationProperties.GetHelpText(button);
        AutomationProperties.SetName(button, Loc.Format(on ? "Tray_On" : "Tray_Off", name));
    }

    private (string, Button, FontIcon) StyleRow(string key, string text)
    {
        var (button, trail) = AddRow("", text, () => _ctx.SetStyle(key), into: _styleSub, indent: 36, keepOpen: true);
        return (key, button, trail);
    }

    private (Button, FontIcon) AddExpander(string glyph, string text, StackPanel sub)
    {
        var (button, trail) = AddRow(glyph, text, () => { }, keepOpen: true);
        trail.Glyph = ChevronDown;
        trail.Visibility = Visibility.Visible;
        button.Click += (_, _) => TickGuard.Run("tray-menu-expand", () =>
        {
            var open = sub.Visibility == Visibility.Collapsed;
            sub.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            trail.Glyph = open ? ChevronUp : ChevronDown;
            _host.Relayout();
        });
        Rows.Children.Add(sub);
        return (button, trail);
    }

    private (Button Button, FontIcon Trail) AddRow(string glyph, string text, Action click, bool bold = false,
        Panel? into = null, double indent = 0, bool keepOpen = false)
    {
        var grid = new Grid { ColumnSpacing = 12 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        var icon = new FontIcon { Glyph = glyph, FontSize = 16 };
        AutomationProperties.SetAccessibilityView(icon, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        var label = new TextBlock
        {
            Text = text,
            FontWeight = bold ? Microsoft.UI.Text.FontWeights.Bold : Microsoft.UI.Text.FontWeights.Normal,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var trail = new FontIcon { Glyph = Check, FontSize = 12, Visibility = Visibility.Collapsed };
        AutomationProperties.SetAccessibilityView(trail, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        Grid.SetColumn(label, 1);
        Grid.SetColumn(trail, 2);
        grid.Children.Add(icon);
        grid.Children.Add(label);
        grid.Children.Add(trail);

        var button = new Button
        {
            Content = grid,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(12 + indent, 8, 12, 8),
            CornerRadius = new CornerRadius(4),
            MinHeight = 36,
        };
        AutomationProperties.SetName(button, text);
        AutomationProperties.SetHelpText(button, text);
        button.Click += (_, _) => TickGuard.Run("tray-menu-row", () =>
        {
            if (!keepOpen) _host?.Hide();
            click();
        });
        (into ?? Rows).Children.Add(button);
        return (button, trail);
    }
}
