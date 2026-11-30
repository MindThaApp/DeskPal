using DeskPal.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media.Animation;

namespace DeskPal;

// What the two tray panels need from the app.
public sealed record TrayContext(
    NudgeScheduler Scheduler,
    SettingsHub Hub,
    Action ShowEyeCue,
    Action<string?> OpenMain,
    Action<string> SetStyle,
    Action ToggleAnimateTray,
    Action ToggleCrashReports,
    Action Exit,
    Action SaveState);

// Left-click panel: Bloop, what is next, today's progress and the three quick actions.
public sealed partial class QuickPanelWindow : Window
{
    private readonly TrayContext _ctx;
    private readonly TrayPanelHost _host;
    private readonly (ProgressRing Ring, TextBlock Count, TextBlock Name)[] _stats;

    public QuickPanelWindow(TrayContext ctx)
    {
        _ctx = ctx;
        InitializeComponent();
        Appearance.Register(this, Root, Appearance.Role.Surface);
        Keys.Wire(Root, null, () => Keys.Invoke(StretchButton));
        Keys.Hint(StretchButton, "Enter");
        _stats = [BuildStat(StretchStat, Loc.Get("Quick_Stat_Stretches")), BuildStat(EyeStat, Loc.Get("Quick_Stat_EyeBreaks")), BuildStat(WalkStat, Loc.Get("Quick_Stat_Walks"))];
        BuildWater();
        _host = new TrayPanelHost(this, Root, 320);
        _settleTimer.Tick += (_, _) => { _settleTimer.Stop(); TickGuard.Run("quick-settle", _host.Relayout); };
        _host.Placed += p => TickGuard.Run("quick-bloop-place", () => BloopStage.Move(this, p));
        _host.Hidden += () => TickGuard.Run("quick-bloop-leave", () => BloopStage.Release(this));
        Closed += (_, _) => BloopStage.CloseAll();
        SoundButton.Visibility = SoundsSetting is null ? Visibility.Collapsed : Visibility.Visible;
    }

    // Bloop sits in its own clear window beside the card (shared with the nudge card), so the card holds only text
    // and buttons.
    private static BloopBuddyWindow? Bloop => BloopStage.Window;

    // The interaction sounds switch lives in the shared settings; the toggle shows only when that setting exists.
    private static readonly System.Reflection.PropertyInfo? SoundsSetting =
        typeof(DeskPalSettings).GetProperty("InteractionSounds") is { PropertyType: var t } prop && t == typeof(bool) ? prop : null;

    private readonly Microsoft.UI.Xaml.DispatcherTimer _settleTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };

    public bool IsOpen => _host.IsOpen;

    public bool JustDeactivated => _host.JustDeactivated;

    public void ShowPanel(TrayAnchor anchor)
    {
        Refresh();
        _host.Show(anchor);
        // Text scaling lands a moment after the first measure; re-measure once it has so the card fits its content.
        _settleTimer.Stop();
        _settleTimer.Start();
        StretchButton.Focus(FocusState.Programmatic);
        if (_host.Placement is { } placement)
        {
            BloopStage.Claim(new BloopClaim(this, _host.Hwnd, placement, _ctx.Hub.Settings.AvatarStyle, "bloop-idle"));
            if (Bloop is { } bloop)
            {
                _host.CompanionHwnd = bloop.Hwnd;
                _host.CompanionInteracting = () => bloop.IsInteracting;
                _host.CompanionReleaseTick = () => bloop.LastReleaseTick;
            }
        }
    }

    public void HidePanel() => _host.Hide();

    // Debug only: pulls Bloop away through the drag code, and with --debug-bloop-exit closes the panel while away.
    public void DebugActivateBloop() { Bloop?.DebugMouseActivate(); _host.DebugDeactivate(); }

    public void DebugDragBloop(System.Numerics.Vector2 by) => Bloop?.DebugDrag(by);

    private void OnSound(object sender, RoutedEventArgs e) => TickGuard.Run("quick-sound", () =>
    {
        if (SoundsSetting is null) return;
        var on = (bool)SoundsSetting.GetValue(_ctx.Hub.Settings)!;
        SoundsSetting.SetValue(_ctx.Hub.Settings, !on);
        _ctx.Hub.Commit(false);
        UpdateSound();
    });

    private void UpdateSound()
    {
        if (SoundsSetting is null) return;
        var on = (bool)SoundsSetting.GetValue(_ctx.Hub.Settings)!;
        SoundIcon.Glyph = on ? "" : "";
        var name = Loc.Get(on ? "Quick_SoundsOnAccessible" : "Quick_SoundsOffAccessible");
        AutomationProperties.SetName(SoundButton, name);
        ToolTipService.SetToolTip(SoundButton, Loc.Get(on ? "Home_SoundsOn" : "Home_SoundsOff"));
    }

    public void Refresh()
    {
        _host.WidthDip = 320 + 50 * Math.Max(0, Appearance.TextStep);
        var s = _ctx.Scheduler;
        StatusText.Text = HomeInfo.Status(s, TimeProvider.System.GetLocalNow());
        SubText.Text = s.Holds.Count > 0 && s.ManualHold is not null ? HomeInfo.HoldsLine(s) : HomeInfo.Greeting(DateTime.Now.Hour);
        var goals = DailyGoals.For(_ctx.Hub.Settings);
        SetStat(_stats[0], s.StretchesToday, goals.Stretches);
        SetStat(_stats[1], s.EyeBreaksToday, goals.EyeBreaks);
        SetStat(_stats[2], s.WalksToday, goals.Walks);
        var waterOn = _ctx.Hub.Settings.Water != WaterMode.Off;
        WaterStat.Visibility = waterOn ? Visibility.Visible : Visibility.Collapsed;
        WaterColumn.Width = waterOn ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        if (waterOn) ShowWater(s.WaterMlToday);
        var paused = s.ManualHold is not null;
        PauseButton.Content = paused ? Loc.Get("Common_Resume") : Loc.Get("Common_Pause30");
        AutomationProperties.SetName(PauseButton, Loc.Get(paused ? "Quick_ResumeAccessible" : "Quick_Pause30Accessible"));
        UpdateSound();
        _host.Relayout();
    }

    private static (ProgressRing, TextBlock, TextBlock) BuildStat(StackPanel host, string name)
    {
        var ring = new ProgressRing { Width = 46, Height = 46, IsIndeterminate = false, Minimum = 0, Maximum = 1, Value = 0, IsActive = true,
            Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(0x40, 0x80, 0x80, 0x80)) };
        var count = new TextBlock { FontSize = 12, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var label = new TextBlock { Text = name, FontSize = 12, Opacity = 0.7, HorizontalAlignment = HorizontalAlignment.Center };
        var face = new Grid { Width = 46, Height = 46 };
        face.Children.Add(ring);
        face.Children.Add(count);
        host.Children.Add(face);
        host.Children.Add(label);
        AutomationProperties.SetAccessibilityView(ring, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        return (ring, count, label);
    }

    // The water ring is also the "add a glass" button; Undo shows beside it for a few seconds after each glass.
    private Button _waterButton = null!;
    private HyperlinkButton _waterUndo = null!;
    private ProgressRing _waterRing = null!;
    private TextBlock _waterCount = null!;
    private TextBlock _waterLabel = null!;
    private readonly Microsoft.UI.Xaml.DispatcherTimer _undoTimer = new() { Interval = TimeSpan.FromSeconds(5) };

    private void BuildWater()
    {
        var (ring, count, label) = BuildStat(WaterStat, Loc.Get("Quick_Stat_Water"));
        _waterLabel = label; // held so its scaled base size is not lost when the wrapper is collected
        _waterRing = ring;
        _waterCount = count;
        var face = (FrameworkElement)WaterStat.Children[0];
        WaterStat.Children.RemoveAt(0);
        _waterButton = new Button { Content = face, Padding = new Thickness(0), Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent), BorderThickness = new Thickness(0), HorizontalAlignment = HorizontalAlignment.Center };
        _waterButton.Click += OnWaterAdd;
        ToolTipService.SetToolTip(_waterButton, Loc.Format("Quick_WaterAdd_Tip", WaterTracking.GlassMl));
        WaterStat.Children.Insert(0, _waterButton);
        _waterUndo = new HyperlinkButton { Content = Loc.Get("Quick_WaterUndo"), Padding = new Thickness(0), FontSize = 12, Visibility = Visibility.Collapsed, HorizontalAlignment = HorizontalAlignment.Center };
        _waterUndo.Click += OnWaterUndo;
        WaterStat.Children.Add(_waterUndo);
        _undoTimer.Tick += (_, _) => { _undoTimer.Stop(); _waterUndo.Visibility = Visibility.Collapsed; _host.Relayout(); };
        Closed += (_, _) => _undoTimer.Stop();
    }

    private void ShowWater(int ml)
    {
        _waterRing.Maximum = _ctx.Hub.Settings.WaterGoalMl;
        _waterRing.Value = Math.Min(ml, _ctx.Hub.Settings.WaterGoalMl);
        _waterCount.Text = ml.ToString();
        var name = Loc.Format("Quick_WaterAccessible", WaterTracking.GlassMl, ml, _ctx.Hub.Settings.WaterGoalMl);
        AutomationProperties.SetName(_waterButton, name);
    }

    private void OnWaterAdd(object sender, RoutedEventArgs e) => TickGuard.Run("quick-water-add", () =>
    {
        ShowWater(_ctx.Scheduler.LogWater(WaterTracking.GlassMl));
        _ctx.SaveState();
        _waterUndo.Visibility = Visibility.Visible;
        _undoTimer.Stop();
        _undoTimer.Start();
        _host.Relayout();
    });

    private void OnWaterUndo(object sender, RoutedEventArgs e) => TickGuard.Run("quick-water-undo", () =>
    {
        ShowWater(_ctx.Scheduler.UndoWater());
        _ctx.SaveState();
        _undoTimer.Stop();
        _waterUndo.Visibility = Visibility.Collapsed;
        _host.Relayout();
    });

    private static void SetStat((ProgressRing Ring, TextBlock Count, TextBlock Name) stat, int done, int goal)
    {
        stat.Ring.Maximum = Math.Max(1, goal);
        stat.Ring.Value = Math.Min(done, Math.Max(1, goal));
        stat.Count.Text = goal > 0 ? $"{done}/{goal}" : done.ToString();
        var text = goal > 0 ? Loc.Format("Quick_StatAccessible", stat.Name.Text, done, goal) : Loc.Format("Quick_StatAccessibleNoGoal", stat.Name.Text, done);
        AutomationProperties.SetName(stat.Count.Parent as FrameworkElement ?? stat.Count, text);
    }

    private void OnStretch(object sender, RoutedEventArgs e) => TickGuard.Run("quick-stretch", () =>
    {
        _host.Hide();
        _ctx.Scheduler.Execute(new TestNudgeCommand());
    });

    private void OnEye(object sender, RoutedEventArgs e) => TickGuard.Run("quick-eye", () =>
    {
        _host.Hide();
        _ctx.ShowEyeCue();
    });

    private void OnPause(object sender, RoutedEventArgs e) => TickGuard.Run("quick-pause", () =>
    {
        _host.Hide();
        _ctx.Scheduler.Execute(_ctx.Scheduler.ManualHold is null ? new PauseCommand(Minutes: 30) : new ResumeCommand());
    });

    private void OnOpen(object sender, RoutedEventArgs e) => TickGuard.Run("quick-open", () =>
    {
        _host.Hide();
        _ctx.OpenMain(null);
    });
}
