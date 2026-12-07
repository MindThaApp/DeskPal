using System.Numerics;
using DeskPal.Core;
using DeskPal.Render;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media.Animation;

namespace DeskPal;

// Everything the main window's pages need from the app.
public sealed record MainContext(
    NudgeScheduler Scheduler,
    SettingsHub Hub,
    Action<string> Navigate,
    Action ShowEyeCue,
    Action SaveState,
    MainWindowUi Ui);

public sealed partial class HomePage : Page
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
        AutomationProperties.SetHelpText(StretchButton, Loc.Get("Quick_Tile_Stretch_Tip"));
        ToolTipService.SetToolTip(EyeButton, Loc.Get("Quick_Tile_Eye_Tip"));
        AutomationProperties.SetHelpText(EyeButton, Loc.Get("Quick_Tile_Eye_Tip"));
        ToolTipService.SetToolTip(SettingsButton, Loc.Get("Home_OpenSettingsTip"));
        AutomationProperties.SetHelpText(SettingsButton, Loc.Get("Home_OpenSettingsTip"));
        AutomationProperties.SetAcceleratorKey(SettingsButton, "Ctrl+,");
        WaterUndo.Content = Loc.Get("Quick_WaterUndo");
        ShowCrashNotice();
        ShowDiscoverTip();
        GreetingText.ContextFlyout = Appearance.BuildDensityMenu(_ctx.Hub);
        QuickActionsPanel.ContextFlyout = Appearance.BuildDensityMenu(_ctx.Hub);
        ApplyDensity();
        Loaded += (_, _) =>
        {
            Appearance.Applied -= ApplyDensity;
            Appearance.Applied += ApplyDensity;
            ApplyDensity();
        };
        Unloaded += (_, _) => Appearance.Applied -= ApplyDensity;
        _timer.Tick += (_, _) => TickGuard.Run("home-refresh", Refresh);
        _ctx.Hub.Changed += () => { UpdateSoundButton(); if (_active) TickGuard.Run("home-settings", () => { Refresh(); _ = LoadStyleAsync(); }); };
    }

    private void ApplyDensity()
    {
        var d = Appearance.Density;
        InfoColumn.Spacing = Appearance.RowSpacing;
        QuickActionsPanel.Spacing = d.ActionGap;
        ActionRow1.Spacing = d.ActionGap;
        ActionRow2.Spacing = d.ActionGap;
        WaterActionRow.Spacing = d.ActionGap;
        Appearance.StyleButton(SoundButton, SoundIcon);
        Appearance.StyleButton(StretchButton);
        Appearance.StyleButton(EyeButton);
        Appearance.StyleButton(PauseButton);
        Appearance.StyleButton(SettingsButton);
        Appearance.StyleButton(WaterAdd, WaterAddIcon);
        Appearance.StyleButton(RecapDismissButton);
        PauseMore.MinHeight = d.ButtonMinHeight;
        PauseMore.Padding = Appearance.ButtonPadding;
        Appearance.SetScaledFontSize(PauseMoreIcon, Math.Max(10, d.ButtonIconSize - 1));
        var pad = Appearance.CardPadding;
        var rad = Appearance.CardRadius;
        foreach (var card in new[] { RecapCard, NextUpCard, TodayCard, WaterCard, StreakCard })
        {
            card.Padding = pad;
            card.CornerRadius = rad;
        }
    }

    // Shown once to a user whose old "ask first" crash setting moved to On: the same pre-ticked option, no focus taken.
    private void ShowCrashNotice()
    {
        var s = _ctx.Hub.Settings;
        if (!s.CrashNoticePending) return;
        var panel = new StackPanel { Spacing = 6 };
        panel.Children.Add(new TextBlock { Text = Loc.Get("Crash_NoticeTitle"), FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(CrashConsentUi.Build(_ctx.Hub));
        var done = new Button { Content = Loc.Get("Crash_NoticeDone"), HorizontalAlignment = HorizontalAlignment.Left };
        var card = new Border
        {
            Padding = new Thickness(16),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Background = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["CardBackgroundFillColorDefaultBrush"],
            BorderBrush = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["CardStrokeColorDefaultBrush"],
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
        NextText.Text = HomeInfo.NextUp(s);
        HoldsText.Text = HomeInfo.HoldsLine(s);
        CountsText.Text = HomeInfo.CountsLine(s);
        DailyScoreText.Text = Loc.Format("Home_DailyScoreValue", s.DailyComplianceScore);
        PauseButton.Content = s.ManualHold is null ? Loc.Get("Common_Pause30") : Loc.Get("Common_Resume");
        ToolTipService.SetToolTip(PauseButton, Loc.Get("Quick_Tile_Pause_Tip"));
        AutomationProperties.SetHelpText(PauseButton, Loc.Get("Quick_Tile_Pause_Tip"));
        PauseMore.Visibility = s.ManualHold is null ? Visibility.Visible : Visibility.Collapsed;
        RefreshWater();
        RefreshStreaks(s);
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
        var d = new Duration(Motion.Ms(150));
        var sb = new Storyboard();
        Fade(LivePanel, 0, 1);
        Fade(Avatar, 1, 0);
        var sprout3d = _viewport?.HasSprout == true;
        if (sprout3d) Fade(SproutImage, 1, 0);
        SproutHit.Visibility = sprout3d ? Visibility.Visible : Visibility.Collapsed;
        Canvas.SetZIndex(SproutImage, sprout3d ? 0 : 1);
        sb.Begin();

        void Fade(UIElement target, double from, double to)
        {
            var a = new DoubleAnimation { From = from, To = to, Duration = d };
            Storyboard.SetTarget(a, target);
            Storyboard.SetTargetProperty(a, "Opacity");
            sb.Children.Add(a);
        }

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
        ToolTipService.SetToolTip(SoundButton, Loc.Get(on ? "Home_SoundsOn" : "Home_SoundsOff"));
        AutomationProperties.SetName(SoundButton, Loc.Get(on ? "Home_SoundsOnAccessible" : "Home_SoundsOffAccessible"));
        AutomationProperties.SetHelpText(SoundButton, Loc.Get(on ? "Home_SoundsOnAccessible" : "Home_SoundsOffAccessible"));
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
        ToolTipService.SetToolTip(WaterAdd, Loc.Format("Quick_WaterAdd_Tip", WaterTracking.GlassMl));
        AutomationProperties.SetName(WaterAdd, Loc.Format("Quick_WaterAdd_Tip", WaterTracking.GlassMl));
    }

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
}
