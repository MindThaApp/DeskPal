using System.Numerics;
using DeskPal.Core;
using DeskPal.Render;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Input;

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

    public HomePage(MainContext ctx)
    {
        _ctx = ctx;
        InitializeComponent();
        _flat = new Bloop2D(Avatar, Stage, () => _style, 640);
        _touch = new BloopTouch(Stage, CurrentReactor);
        UpdateSoundButton();
        ToolTipService.SetToolTip(StretchButton, Loc.Get("Quick_Tile_Stretch_Tip"));
        AutomationProperties.SetName(StretchButton, Loc.Get("Home_StretchNow.Content"));
        AutomationProperties.SetHelpText(StretchButton, Loc.Get("Quick_Tile_Stretch_Tip"));
        ToolTipService.SetToolTip(EyeButton, Loc.Get("Quick_Tile_Eye_Tip"));
        AutomationProperties.SetName(EyeButton, Loc.Get("Home_EyeNow.Content"));
        AutomationProperties.SetHelpText(EyeButton, Loc.Get("Quick_Tile_Eye_Tip"));
        ToolTipService.SetToolTip(SettingsButton, Loc.Get("Home_OpenSettingsTip"));
        AutomationProperties.SetName(SettingsButton, Loc.Get("Home_OpenSettings.Content"));
        AutomationProperties.SetHelpText(SettingsButton, Loc.Get("Home_OpenSettingsTip"));
        AutomationProperties.SetAcceleratorKey(SettingsButton, "Ctrl+,");
        ToolTipService.SetToolTip(WeeklyTrendsLink, Loc.Get("Home_WeeklyTrendsLink_Tip"));
        AutomationProperties.SetName(WeeklyTrendsLink, Loc.Get("Home_WeeklyTrendsLink.Content"));
        AutomationProperties.SetHelpText(WeeklyTrendsLink, Loc.Get("Home_WeeklyTrendsLink_Tip"));
        ToolTipService.SetToolTip(LastWeekLink, Loc.Get("Home_LastWeekLink_Tip"));
        AutomationProperties.SetName(LastWeekLink, Loc.Get("Home_LastWeekLink.Content"));
        AutomationProperties.SetHelpText(LastWeekLink, Loc.Get("Home_LastWeekLink_Tip"));
        ToolTipService.SetToolTip(RecapDismiss, Loc.Get("Home_RecapDismiss_Tip"));
        AutomationProperties.SetName(RecapDismiss, Loc.Get("Home_RecapDismiss.Content"));
        AutomationProperties.SetHelpText(RecapDismiss, Loc.Get("Home_RecapDismiss_Tip"));
        WaterUndo.Content = Loc.Get("Quick_WaterUndo");
        ToolTipService.SetToolTip(WaterUndo, Loc.Get("Quick_WaterUndo_Tip"));
        AutomationProperties.SetName(WaterUndo, Loc.Get("Quick_WaterUndo"));
        AutomationProperties.SetHelpText(WaterUndo, Loc.Get("Quick_WaterUndo_Tip"));
        ConfigureStatusBars();
        ShowCrashNotice();
        ShowDiscoverTip();
        WrapButtonLabel(StretchButton);
        WrapButtonLabel(EyeButton);
        WrapButtonLabel(SettingsButton);
        WrapButtonLabel(RecapDismiss);
        WrapButtonLabel(NextUpResumeButton);
        WrapButtonLabel(NextUpSettingsButton);
        _timer.Tick += (_, _) => TickGuard.Run("home-refresh", Refresh);
        Loaded += (_, _) =>
        {
            _ctx.Hub.Changed -= OnHubChanged;
            _ctx.Hub.Changed += OnHubChanged;
            UpdateSoundButton();
            UpdateResponsiveLayout();
        };
        Unloaded += (_, _) => _ctx.Hub.Changed -= OnHubChanged;
        SizeChanged += (_, _) => UpdateResponsiveLayout();
    }

    private static void WrapButtonLabel(Button button)
    {
        if (button.Content is string text && !string.IsNullOrEmpty(text))
            button.Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
    }

    private void UpdateResponsiveLayout()
    {
        var width = ActualWidth;
        if (width <= 0) return;

        var stacked = width < 720;
        var compactStage = width < 400;
        var stageSize = compactStage ? 220.0 : 320.0;
        Stage.Width = stageSize;
        Stage.Height = stageSize;
        SproutImage.Width = compactStage ? 68 : 96;
        SproutImage.Height = compactStage ? 68 : 96;
        SproutImage.Margin = compactStage ? new Thickness(0, 0, -20, 0) : new Thickness(0, 0, -40, 0);

        if (stacked)
        {
            Root.Padding = width < 460 ? new Thickness(16, 12, 16, 20) : new Thickness(20, 16, 20, 24);
            Root.ColumnSpacing = 0;
            AvatarColumnDef.Width = new GridLength(1, GridUnitType.Star);
            InfoColumnDef.Width = new GridLength(0);
            Grid.SetRow(AvatarColumn, 0);
            Grid.SetColumn(AvatarColumn, 0);
            Grid.SetColumnSpan(AvatarColumn, 2);
            AvatarColumn.HorizontalAlignment = HorizontalAlignment.Center;
            Grid.SetRow(InfoColumn, 1);
            Grid.SetColumn(InfoColumn, 0);
            Grid.SetColumnSpan(InfoColumn, 2);
            InfoColumn.Padding = new Thickness(0, 8, 0, 0);
            InfoColumn.MaxWidth = double.PositiveInfinity;
        }
        else
        {
            Root.Padding = new Thickness(28, 20, 28, 28);
            Root.ColumnSpacing = 28;
            AvatarColumnDef.Width = GridLength.Auto;
            InfoColumnDef.Width = new GridLength(1, GridUnitType.Star);
            Grid.SetRow(AvatarColumn, 0);
            Grid.SetColumn(AvatarColumn, 0);
            Grid.SetColumnSpan(AvatarColumn, 1);
            AvatarColumn.HorizontalAlignment = HorizontalAlignment.Left;
            Grid.SetRow(InfoColumn, 0);
            Grid.SetColumn(InfoColumn, 1);
            Grid.SetColumnSpan(InfoColumn, 1);
            InfoColumn.Padding = new Thickness(24, 0, 0, 0);
            InfoColumn.MaxWidth = 560;
        }

        var narrowActions = width < 480;
        QuickActionsRow1.Orientation = width < 400 ? Orientation.Vertical : Orientation.Horizontal;
        QuickActionsRow2.Orientation = narrowActions ? Orientation.Vertical : Orientation.Horizontal;
        NextUpActionsRow.Orientation = narrowActions ? Orientation.Vertical : Orientation.Horizontal;
        WaterActionsRow.Orientation = width < 400 ? Orientation.Vertical : Orientation.Horizontal;
        StreakLinksRow.Orientation = width < 420 ? Orientation.Vertical : Orientation.Horizontal;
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
            InfoColumn.Children.Remove(card);
        };
        panel.Children.Add(done);
        InfoColumn.Children.Insert(1, card);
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
        GreetingText.Text = HomeInfo.Greeting(DateTime.Now.Hour);
        var s = _ctx.Scheduler;
        var now = TimeProvider.System.GetLocalNow();
        var day = HomeInfo.Day(s, _ctx.Hub.Settings, now);
        NextText.Text = HomeInfo.StatusLine(day, now);
        ToolTipService.SetToolTip(NextText, day.MoreHolds > 0 ? HomeInfo.MoreHoldsTooltip(day) : null);
        HoldsText.Text = HomeInfo.NextUp(s);
        HoldsText.Visibility = day.ShowNextUpLine ? Visibility.Visible : Visibility.Collapsed;
        CountsText.Text = HomeInfo.CountsLine(s);
        DailyScoreText.Text = Loc.Format("Home_DailyScoreValue", s.DailyComplianceScore);
        ApplyBreakButton(StretchButton, day.StretchNow, "Quick_Tile_Stretch_Tip");
        ApplyBreakButton(EyeButton, day.EyeBreakNow, "Quick_Tile_Eye_Tip");
        PauseButton.Visibility = day.PauseResume.Visible ? Visibility.Visible : Visibility.Collapsed;
        var pauseLabel = Loc.Get(day.PauseResume.LabelKey ?? "Common_Pause30");
        PauseButton.Content = pauseLabel;
        WrapButtonLabel(PauseButton);
        ToolTipService.SetToolTip(PauseButton, Loc.Get("Quick_Tile_Pause_Tip"));
        AutomationProperties.SetName(PauseButton, pauseLabel);
        AutomationProperties.SetHelpText(PauseButton, Loc.Get("Quick_Tile_Pause_Tip"));
        PauseMore.Visibility = day.PauseResume.Visible && !day.Resume.Visible && !day.EndFocus.Visible ? Visibility.Visible : Visibility.Collapsed;
        // One action under the status line: Resume, End focus, Open settings or Change hours.
        var action = day.Resume.Visible ? day.Resume : day.EndFocus.Visible ? day.EndFocus : day.SettingsAction;
        _nextUpEndsFocus = day.EndFocus.Visible && !day.Resume.Visible;
        NextUpResumeButton.Visibility = day.Resume.Visible || day.EndFocus.Visible ? Visibility.Visible : Visibility.Collapsed;
        NextUpResumeButton.Style = day.Resume.IsPrimary || day.EndFocus.IsPrimary ? DpStyles.Primary : (Style)Application.Current.Resources["DefaultButtonStyle"];
        if (NextUpResumeButton.Visibility == Visibility.Visible)
        {
            var label = Loc.Get(action.LabelKey ?? "Common_Resume");
            NextUpResumeButton.Content = label;
            AutomationProperties.SetName(NextUpResumeButton, label);
        }
        NextUpSettingsButton.Visibility = day.SettingsAction.Visible ? Visibility.Visible : Visibility.Collapsed;
        if (day.SettingsAction.Visible)
        {
            _settingsTarget = day.Kind == DayKind.OutsideHours ? "settings#" + Loc.Get("Settings_Section_WorkingHours") : "settings";
            var label = Loc.Get(day.SettingsAction.LabelKey ?? "Home_OpenSettings.Content");
            NextUpSettingsButton.Content = label;
            AutomationProperties.SetName(NextUpSettingsButton, label);
        }
        NextUpActionsRow.Visibility = NextUpResumeButton.Visibility == Visibility.Visible || NextUpSettingsButton.Visibility == Visibility.Visible
            ? Visibility.Visible : Visibility.Collapsed;
        RefreshStatusBars();
        RefreshWater();
        RefreshStreaks(s);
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

    private void OnWeeklyTrends(object sender, RoutedEventArgs e) => _ctx.Navigate("today");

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

    private void OnPause(object sender, RoutedEventArgs e)
    {
        _ctx.Scheduler.Execute(_ctx.Scheduler.ManualHold is null ? new PauseCommand(Minutes: 30) : new ResumeCommand());
        Refresh();
    }

    private void OnPause30(object sender, RoutedEventArgs e) { _ctx.Scheduler.Execute(new PauseCommand(Minutes: 30)); Refresh(); }

    private void OnPause1h(object sender, RoutedEventArgs e) { _ctx.Scheduler.Execute(new PauseCommand(Minutes: 60)); Refresh(); }

    private void OnPauseTomorrow(object sender, RoutedEventArgs e) { _ctx.Scheduler.Execute(new PauseCommand(UntilTomorrow: true)); Refresh(); }

    private void OnWaterAdd(object sender, RoutedEventArgs e) => TickGuard.Run("home-water-add", () =>
    {
        _ctx.Scheduler.LogWater(WaterTracking.GlassMl);
        _ctx.SaveState();
        WaterUndo.Visibility = Visibility.Visible;
        RefreshWater();
    });

    private void OnWaterUndo(object sender, RoutedEventArgs e) => TickGuard.Run("home-water-undo", () =>
    {
        _ctx.Scheduler.UndoWater();
        _ctx.SaveState();
        WaterUndo.Visibility = Visibility.Collapsed;
        RefreshWater();
    });

    private void RefreshWater()
    {
        // The card is always reachable; with water reminders off it still logs by hand.
        WaterText.Text = Loc.Format("Home_WaterLine", _ctx.Scheduler.WaterMlToday, _ctx.Hub.Settings.WaterGoalMl);
        var waterTip = Loc.Format("Quick_WaterAdd_Tip", WaterTracking.GlassMl);
        ToolTipService.SetToolTip(WaterAdd, waterTip);
        AutomationProperties.SetName(WaterAdd, waterTip);
        AutomationProperties.SetHelpText(WaterAdd, waterTip);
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

        TrayFailedBar.Title = Loc.Get("Home_TrayFailed_Title");
        TrayFailedBar.Message = Loc.Get("Home_TrayFailed_Body");
        TrayRetryButton.Content = Loc.Get("Common_Retry");
        ToolTipService.SetToolTip(TrayRetryButton, Loc.Get("Common_Retry_Tip"));
        AutomationProperties.SetName(TrayRetryButton, Loc.Get("Common_Retry"));
        AutomationProperties.SetHelpText(TrayRetryButton, Loc.Get("Common_Retry_Tip"));

        SaveBlockedBar.Title = Loc.Get("SaveBlocked_Title");
        SaveBlockedBar.Message = Loc.Get("SaveBlocked_Body");
        SaveRetryButton.Content = Loc.Get("Common_Retry");
        ToolTipService.SetToolTip(SaveRetryButton, Loc.Get("Common_Retry_Tip"));
        AutomationProperties.SetName(SaveRetryButton, Loc.Get("Common_Retry"));
        AutomationProperties.SetHelpText(SaveRetryButton, Loc.Get("Common_Retry_Tip"));
        SaveFolderLink.Content = Loc.Get("About_DataFolder");
        ToolTipService.SetToolTip(SaveFolderLink, Loc.Get("About_DataFolder_Tip"));
        AutomationProperties.SetName(SaveFolderLink, Loc.Get("About_DataFolder"));
        AutomationProperties.SetHelpText(SaveFolderLink, Loc.Get("About_DataFolder_Tip"));

        RestoreBar.Title = Loc.Get("Restore_Title");
        RestoreBar.Message = Loc.Get("Restore_Body");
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
        _ctx.Hub.Commit(true);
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

    private void OnSettings(object sender, RoutedEventArgs e) => _ctx.Navigate("settings");

    private void OnNextUpSettings(object sender, RoutedEventArgs e) => _ctx.Navigate(_settingsTarget);
}
