using DeskPal.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;

namespace DeskPal;

internal static class PageKit
{
    public static ScrollViewer Scroll(StackPanel body)
    {
        body.Padding = new Thickness(32, 24, 32, 32);
        body.Spacing = 16;
        body.MaxWidth = 760;
        body.HorizontalAlignment = HorizontalAlignment.Stretch;
        return new ScrollViewer
        {
            Content = body,
            IsTabStop = false,
            HorizontalScrollMode = ScrollMode.Disabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
    }

    public static TextBlock Title(string text)
    {
        var t = new TextBlock { Text = text, FontSize = 28, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetHeadingLevel(t, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level1);
        return t;
    }

    public static TextBlock Heading(string text)
    {
        var t = new TextBlock { Text = text, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetHeadingLevel(t, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level2);
        return t;
    }

    public static TextBlock Body(string text, double opacity = 1) => new() { Text = text, TextWrapping = TextWrapping.Wrap, Opacity = opacity };

    public static void WrapButtonContent(Button button)
    {
        if (button.Content is string text && !string.IsNullOrEmpty(text))
            button.Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
    }

    public static void ApplyResponsivePadding(StackPanel body, double actualWidth)
    {
        if (actualWidth <= 0) return;
        body.Padding = actualWidth < 520
            ? new Thickness(16, 14, 16, 24)
            : new Thickness(32, 24, 32, 32);
    }

    public static async Task<Image> ImageAsync(string style, string name, int size)
    {
        var image = new Image { Width = size, Height = size };
        image.Source = await NudgeCardWindow.LoadAvatarAsync(style, name, size * 2);
        return image;
    }
}

public sealed class TodayPage : Page, IDisposable
{
    private readonly MainContext _ctx;
    private readonly TextBlock _status = PageKit.Body("", 0.85);
    private readonly TextBlock _next = PageKit.Body("");
    private readonly TextBlock _holds = PageKit.Body("", 0.8);
    private readonly TextBlock _stretch = PageKit.Body("");
    private readonly TextBlock _eyes = PageKit.Body("");
    private readonly TextBlock _walks = PageKit.Body("");
    private readonly StackPanel _empty = new() { Spacing = 8, Margin = new Thickness(0, 12, 0, 0) };
    private readonly StackPanel _nextActions = new() { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 6, 0, 0), Visibility = Visibility.Collapsed };
    private readonly Button _startStretchButton;
    private readonly Button _resumeButton;
    private readonly Button _endFocusButton;
    private readonly Button _openSettingsButton;
    private readonly WeeklyTrendsView _trends;
    private readonly Border _nextCard;
    private readonly Border _doneCard;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(5) };

    public TodayPage(MainContext ctx)
    {
        _ctx = ctx;
        Typography.SetNumeralAlignment(_next, FontNumeralAlignment.Tabular);
        Typography.SetNumeralAlignment(_stretch, FontNumeralAlignment.Tabular);
        Typography.SetNumeralAlignment(_eyes, FontNumeralAlignment.Tabular);
        Typography.SetNumeralAlignment(_walks, FontNumeralAlignment.Tabular);
        _trends = new WeeklyTrendsView(ctx, accentCta: false);
        _startStretchButton = new Button { Content = Loc.Get("Palette_Stretch"), HorizontalAlignment = HorizontalAlignment.Left, Style = (Style)Application.Current.Resources["AccentButtonStyle"] };
        PageKit.WrapButtonContent(_startStretchButton);
        ToolTipService.SetToolTip(_startStretchButton, Loc.Get("Quick_Tile_Stretch_Tip"));
        AutomationProperties.SetName(_startStretchButton, Loc.Get("Palette_Stretch"));
        AutomationProperties.SetHelpText(_startStretchButton, Loc.Get("Quick_Tile_Stretch_Tip"));
        AutomationProperties.SetAutomationId(_startStretchButton, "TodayEmptyStretchButton");
        _startStretchButton.Click += (_, _) => TickGuard.Run("today-stretch", () => _ctx.Scheduler.Execute(new TestNudgeCommand()));
        _empty.Children.Add(PageKit.Body(Loc.Get("Today_EmptyText"), 0.8));
        _empty.Children.Add(_startStretchButton);

        _resumeButton = new Button { Content = Loc.Get("Common_Resume"), Visibility = Visibility.Collapsed };
        PageKit.WrapButtonContent(_resumeButton);
        ToolTipService.SetToolTip(_resumeButton, Loc.Get("Quick_Tile_Pause_Tip"));
        AutomationProperties.SetName(_resumeButton, Loc.Get("Quick_ResumeAccessible"));
        AutomationProperties.SetHelpText(_resumeButton, Loc.Get("Quick_Tile_Pause_Tip"));
        AutomationProperties.SetAutomationId(_resumeButton, "TodayNextUpResumeButton");
        _resumeButton.Click += (_, _) => TickGuard.Run("today-resume", () =>
        {
            _ctx.Scheduler.Execute(new ResumeCommand());
            Refresh();
        });

        _endFocusButton = new Button { Content = Loc.Get("Today_EndFocus"), Visibility = Visibility.Collapsed };
        PageKit.WrapButtonContent(_endFocusButton);
        ToolTipService.SetToolTip(_endFocusButton, Loc.Get("Today_EndFocus_Tip"));
        AutomationProperties.SetName(_endFocusButton, Loc.Get("Today_EndFocus"));
        AutomationProperties.SetHelpText(_endFocusButton, Loc.Get("Today_EndFocus_Tip"));
        AutomationProperties.SetAutomationId(_endFocusButton, "TodayNextUpEndFocusButton");
        _endFocusButton.Click += (_, _) => TickGuard.Run("today-end-focus", () =>
        {
            _ctx.Scheduler.Execute(new FocusOffCommand());
            Refresh();
        });

        _openSettingsButton = new Button { Content = Loc.Get("Home_OpenSettings.Content"), Visibility = Visibility.Collapsed };
        PageKit.WrapButtonContent(_openSettingsButton);
        ToolTipService.SetToolTip(_openSettingsButton, Loc.Get("Home_OpenSettingsTip"));
        AutomationProperties.SetName(_openSettingsButton, Loc.Get("Home_OpenSettings.Content"));
        AutomationProperties.SetHelpText(_openSettingsButton, Loc.Get("Home_OpenSettingsTip"));
        AutomationProperties.SetAutomationId(_openSettingsButton, "TodayNextUpSettingsButton");
        _openSettingsButton.Click += (_, _) => TickGuard.Run("today-open-settings", () => _ctx.Navigate("settings"));

        _nextActions.Children.Add(_resumeButton);
        _nextActions.Children.Add(_endFocusButton);
        _nextActions.Children.Add(_openSettingsButton);

        _nextCard = MakeCard(new StackPanel { Spacing = 4, Children = { PageKit.Heading(Loc.Get("Today_NextUp")), _status, _next, _holds, _nextActions } });
        _doneCard = MakeCard(new StackPanel { Spacing = 4, Children = { PageKit.Heading(Loc.Get("Today_DoneToday")), _stretch, _eyes, _walks, _empty } });
        var body = new StackPanel
        {
            Children =
            {
                PageKit.Title(Loc.Get("Today_Title")),
                _nextCard,
                _doneCard,
                _trends,
            },
        };
        Content = PageKit.Scroll(body);
        SizeChanged += (_, _) => PageKit.ApplyResponsivePadding(body, ActualWidth);
        Loaded += (_, _) =>
        {
            Appearance.Applied -= Restyle;
            Appearance.Applied += Restyle;
            Restyle();
            Refresh();
            PageKit.ApplyResponsivePadding(body, ActualWidth);
            _timer.Start();
        };
        Unloaded += (_, _) =>
        {
            Appearance.Applied -= Restyle;
            _timer.Stop();
        };
        _timer.Tick += (_, _) => TickGuard.Run("today-refresh", Refresh);
    }

    public void Dispose()
    {
        Appearance.Applied -= Restyle;
        _timer.Stop();
    }

    private static Border MakeCard(UIElement child) => new()
    {
        Style = (Style)Application.Current.Resources["CardSurfaceStyle"],
        BorderThickness = new Thickness(1),
        CornerRadius = Appearance.CardRadius,
        Padding = Appearance.CardPadding,
        Child = child,
    };

    private void Restyle()
    {
        foreach (var card in new[] { _nextCard, _doneCard })
        {
            card.CornerRadius = Appearance.CardRadius;
            card.Padding = Appearance.CardPadding;
        }
    }

    private void Refresh()
    {
        var s = _ctx.Scheduler;
        var holds = s.Holds;
        var holdReasons = holds.Select(h => h.Reason).ToList();
        var state = TodayPageState.Evaluate(new TodayPageInput(
            NextDue: s.NextDue,
            HasManualHold: s.ManualHold is not null,
            HasFocusHold: s.FocusHold is not null,
            HoldReasons: holdReasons,
            StretchesToday: s.StretchesToday,
            EyeBreaksToday: s.EyeBreaksToday,
            WalksToday: s.WalksToday));

        _status.Text = Loc.Get(state.StatusKey);
        if (s.NextDue is { } n)
        {
            var what = n.Kind switch { NudgeKind.Eyes => Loc.Get("Home_Kind_Eyes"), NudgeKind.Walk => Loc.Get("Home_Kind_Walk"), _ => Loc.Get("Home_Kind_Stretch") };
            _next.Text = Loc.Format("Home_NextAt", what, n.At.ToString("HH:mm"));
        }
        else
        {
            _next.Text = Loc.Get("Home_NextNothing");
        }

        _holds.Text = state.ShowHoldReasons
            ? Loc.Format("Home_Holding", string.Join(", ", holdReasons))
            : Loc.Get("Home_NoHolds");
        _holds.Visibility = state.ShowHoldReasons ? Visibility.Visible : Visibility.Collapsed;

        ApplyControlState(_resumeButton, state.ResumeButton, "Quick_Tile_Pause_Tip");
        ApplyControlState(_endFocusButton, state.EndFocusButton, "Today_EndFocus_Tip");
        ApplyControlState(_openSettingsButton, state.OpenSettingsButton, "Home_OpenSettingsTip");
        ApplyControlState(_startStretchButton, state.EmptyStretchButton, "Quick_Tile_Stretch_Tip");
        _nextActions.Visibility = state.ShowActionsBar ? Visibility.Visible : Visibility.Collapsed;

        _stretch.Text = Loc.Format("Today_Stretches", s.StretchesToday);
        _eyes.Text = Loc.Format("Today_EyeBreaks", s.EyeBreaksToday);
        _walks.Text = Loc.Format("Today_Walks", s.WalksToday);
        _empty.Visibility = state.ShowEmptyState ? Visibility.Visible : Visibility.Collapsed;
        _trends.Refresh(s.WeeklyTrends());
    }

    private static void ApplyControlState(Button button, TodayControlState control, string defaultTipKey)
    {
        button.Visibility = control.Visible ? Visibility.Visible : Visibility.Collapsed;
        button.IsEnabled = control.Enabled;
        button.Style = control.IsPrimary
            ? (Style)Application.Current.Resources["AccentButtonStyle"]
            : (Style)Application.Current.Resources["DefaultButtonStyle"];
        var tipKey = !control.Enabled && !string.IsNullOrEmpty(control.DisabledReasonKey)
            ? control.DisabledReasonKey
            : defaultTipKey;
        var tip = Loc.Get(tipKey);
        ToolTipService.SetToolTip(button, tip);
        AutomationProperties.SetHelpText(button, tip);
    }
}

public sealed class BloopPage : Page
{
    public BloopPage(MainContext ctx)
    {
        var settings = ctx.Hub.Settings;
        var row = new Grid { ColumnSpacing = 12, RowSpacing = 12 };
        for (var i = 0; i < 3; i++) row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (var i = 0; i < 3; i++) row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var styles = new (string Key, string Label, string Note)[]
        {
            ("flat", Loc.Get("Bloop_Style_Flat"), Loc.Get("Bloop_Style_FlatNote")),
            ("soft3d", Loc.Get("Bloop_Style_Soft3d"), Loc.Get("Bloop_Style_Soft3dNote")),
            ("3d", Loc.Get("Bloop_Style_3d"), Loc.Get("Bloop_Style_3dNote")),
        };
        var buttons = new List<(string Key, ToggleButton Button)>();
        var previews = new List<(Image Image, string Key)>();
        for (var idx = 0; idx < styles.Length; idx++)
        {
            var (key, label, note) = styles[idx];
            var preview = new Image { Width = 120, Height = 120 };
            previews.Add((preview, key));
            var button = new ToggleButton
            {
                Padding = new Thickness(14),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                IsChecked = Current(settings) == key,
                Content = new StackPanel
                {
                    Spacing = 6,
                    Children =
                    {
                        preview,
                        new TextBlock { Text = label, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center },
                        new TextBlock { Text = note, FontSize = 12, Opacity = 0.7, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center },
                    },
                },
            };
            AutomationProperties_SetName(button, label);
            AutomationProperties.SetHelpText(button, note);
            ToolTipService.SetToolTip(button, note);
            var k = key;
            button.Click += (_, _) =>
            {
                settings.AvatarStyle = k;
                ctx.Hub.Commit(false);
            };
            Grid.SetColumn(button, idx);
            buttons.Add((key, button));
            row.Children.Add(button);
        }
        var sounds = new ToggleSwitch { Header = Loc.Get("Bloop_Sounds"), OnContent = Loc.Get("Common_On"), OffContent = Loc.Get("Common_Off"), IsOn = ctx.Hub.InteractionSounds };
        AutomationProperties_SetName(sounds, Loc.Get("Bloop_Sounds"));
        sounds.Toggled += (_, _) => ctx.Hub.InteractionSounds = sounds.IsOn;
        void OnHubChanged() => TickGuard.Run("bloop-page-settings", () =>
        {
            foreach (var (key, b) in buttons) b.IsChecked = Current(settings) == key;
            if (sounds.IsOn != ctx.Hub.InteractionSounds) sounds.IsOn = ctx.Hub.InteractionSounds;
        });

        // The style pictures show Bloop in the chosen look.
        var shownLook = "";
        void Pictures()
        {
            var key = Looks.Current.Key;
            if (key == shownLook) return;
            shownLook = key;
            foreach (var (image, k) in previews) _ = LoadAsync(image, k);
        }
        void OnLook() => TickGuard.Run("bloop-page-look", Pictures);
        Loaded += (_, _) =>
        {
            ctx.Hub.Changed -= OnHubChanged;
            ctx.Hub.Changed += OnHubChanged;
            Looks.Changed -= OnLook;
            Looks.Changed += OnLook;
            OnHubChanged();
            Pictures();
        };
        Unloaded += (_, _) =>
        {
            ctx.Hub.Changed -= OnHubChanged;
            Looks.Changed -= OnLook;
        };

        var body = new StackPanel
        {
            Children =
            {
                PageKit.Title(Loc.Get("Bloop_Title")),
                PageKit.Heading(Loc.Get("Bloop_Look")), row,
                PageKit.Heading(Loc.Get("Bloop_Play")), PageKit.Body(Loc.Get("Bloop_PlayText")),
                sounds,
                new CustomisePanel(ctx),
                PageKit.Heading(Loc.Get("Bloop_Bond")), PageKit.Body(Loc.Get("Bloop_BondText"), 0.7),
                PageKit.Heading(Loc.Get("Bloop_Evolution")), PageKit.Body(Loc.Get("Bloop_EvolutionText"), 0.7),
            },
        };
        Content = PageKit.Scroll(body);
        void LayoutBloop()
        {
            PageKit.ApplyResponsivePadding(body, ActualWidth);
            var narrow = ActualWidth > 0 && ActualWidth < 600;
            row.ColumnDefinitions[1].Width = narrow ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
            row.ColumnDefinitions[2].Width = narrow ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
            for (var idx = 0; idx < buttons.Count; idx++)
            {
                Grid.SetColumn(buttons[idx].Button, narrow ? 0 : idx);
                Grid.SetRow(buttons[idx].Button, narrow ? idx : 0);
            }
        }
        SizeChanged += (_, _) => LayoutBloop();
        Loaded += (_, _) => LayoutBloop();
    }

    private static string Current(DeskPalSettings s) => s.AvatarStyle is "soft3d" or "3d" ? s.AvatarStyle : "flat";

    private static void AutomationProperties_SetName(DependencyObject o, string name) =>
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(o, name);

    private static async Task LoadAsync(Image image, string style) =>
        image.Source = await NudgeCardWindow.LoadAvatarAsync(style, "bloop-idle", 240);
}

public sealed class GardenPage : Page
{
    public GardenPage(MainContext ctx)
    {
        var stageGrid = new Grid { ColumnSpacing = 12, RowSpacing = 12 };
        for (var c = 0; c < 4; c++) stageGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (var r = 0; r < 2; r++) stageGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var stages = new (int Stage, string Asset, string Label)[]
        {
            (1, "sprout-growth-1-seedling", Loc.Get("Garden_Seedling")),
            (2, "sprout-growth-2-young", Loc.Get("Garden_Young")),
            (3, "sprout-growth-3-bushy", Loc.Get("Garden_Bushy")),
            (4, "sprout-growth-4-bloom", Loc.Get("Garden_Bloom")),
        };
        var currentStage = Math.Clamp(ctx.Hub.Settings.SproutStage, 1, 4);
        var images = new List<(Image Image, string Asset)>();
        var stageCards = new List<(int Stage, Border Card, TextBlock Badge)>();
        for (var idx = 0; idx < stages.Length; idx++)
        {
            var (stage, asset, label) = stages[idx];
            var image = new Image { Width = 120, Height = 120 };
            images.Add((image, asset));
            var badge = new TextBlock
            {
                Text = Loc.Get("Garden_CurrentStage"),
                FontSize = 12,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Visibility = stage == currentStage ? Visibility.Visible : Visibility.Collapsed,
            };
            var card = new Border
            {
                Style = (Style)Application.Current.Resources["CardSurfaceStyle"],
                CornerRadius = Appearance.CardRadius,
                Padding = new Thickness(12),
                BorderThickness = new Thickness(stage == currentStage ? 2 : 1),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Child = new StackPanel
                {
                    Spacing = 6,
                    Children =
                    {
                        image,
                        new TextBlock { Text = label, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center },
                        badge,
                    },
                },
            };
            if (stage == currentStage)
            {
                card.BorderBrush = (Brush)Application.Current.Resources["AccentFillColorDefaultBrush"];
                ToolTipService.SetToolTip(card, $"{label} — {Loc.Get("Garden_CurrentStage")}");
                AutomationProperties.SetName(card, $"{label} ({Loc.Get("Garden_CurrentStage")})");
            }
            else
            {
                AutomationProperties.SetName(card, label);
            }
            Grid.SetColumn(card, idx);
            stageCards.Add((stage, card, badge));
            stageGrid.Children.Add(card);
        }

        var stretch = new Button
        {
            Content = Loc.Get("Palette_Stretch"),
            Style = (Style)Application.Current.Resources["AccentButtonStyle"],
        };
        PageKit.WrapButtonContent(stretch);
        ToolTipService.SetToolTip(stretch, Loc.Get("Quick_Tile_Stretch_Tip"));
        AutomationProperties.SetName(stretch, Loc.Get("Palette_Stretch"));
        AutomationProperties.SetHelpText(stretch, Loc.Get("Quick_Tile_Stretch_Tip"));
        AutomationProperties.SetAutomationId(stretch, "GardenStretchButton");
        stretch.Click += (_, _) => TickGuard.Run("garden-stretch", () => ctx.Scheduler.Execute(new TestNudgeCommand()));

        var goToday = new Button
        {
            Content = Loc.Format("Palette_GoTo", Loc.Get("Main_Nav_Today")),
        };
        PageKit.WrapButtonContent(goToday);
        ToolTipService.SetToolTip(goToday, Loc.Get("Home_WeeklyTrendsLink_Tip"));
        AutomationProperties.SetName(goToday, Loc.Format("Palette_GoTo", Loc.Get("Main_Nav_Today")));
        AutomationProperties.SetHelpText(goToday, Loc.Get("Home_WeeklyTrendsLink_Tip"));
        AutomationProperties.SetAutomationId(goToday, "GardenTodayButton");
        goToday.Click += (_, _) => TickGuard.Run("garden-today", () => ctx.Navigate("today"));

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { stretch, goToday } };
        var body = new StackPanel
        {
            Children =
            {
                PageKit.Title(Loc.Get("Garden_Title")),
                PageKit.Body(Loc.Get("Garden_Intro")),
                stageGrid,
                actions,
            },
        };
        Content = PageKit.Scroll(body);

        void UpdateLayoutForWidth()
        {
            var width = ActualWidth;
            if (width <= 0) return;
            PageKit.ApplyResponsivePadding(body, width);
            var twoCol = width < 620;
            var compactImg = width < 420 ? 84.0 : 120.0;
            foreach (var (img, _) in images)
            {
                img.Width = compactImg;
                img.Height = compactImg;
            }
            stageGrid.ColumnDefinitions[2].Width = twoCol ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
            stageGrid.ColumnDefinitions[3].Width = twoCol ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
            for (var idx = 0; idx < stageCards.Count; idx++)
            {
                Grid.SetColumn(stageCards[idx].Card, twoCol ? idx % 2 : idx);
                Grid.SetRow(stageCards[idx].Card, twoCol ? idx / 2 : 0);
            }
            actions.Orientation = width < 480 ? Orientation.Vertical : Orientation.Horizontal;
        }
        SizeChanged += (_, _) => UpdateLayoutForWidth();
        void UpdateStages()
        {
            var active = Math.Clamp(ctx.Hub.Settings.SproutStage, 1, 4);
            for (var idx = 0; idx < stageCards.Count; idx++)
            {
                var (s, card, badge) = stageCards[idx];
                var label = stages[idx].Label;
                var isCurrent = s == active;
                card.CornerRadius = Appearance.CardRadius;
                card.BorderThickness = new Thickness(isCurrent ? 2 : 1);
                badge.Visibility = isCurrent ? Visibility.Visible : Visibility.Collapsed;
                if (isCurrent)
                {
                    card.BorderBrush = (Brush)Application.Current.Resources["AccentFillColorDefaultBrush"];
                    ToolTipService.SetToolTip(card, $"{label} — {Loc.Get("Garden_CurrentStage")}");
                    AutomationProperties.SetName(card, $"{label} ({Loc.Get("Garden_CurrentStage")})");
                }
                else
                {
                    card.ClearValue(Border.BorderBrushProperty);
                    ToolTipService.SetToolTip(card, label);
                    AutomationProperties.SetName(card, label);
                }
            }
        }
        void OnLook() => TickGuard.Run("garden-look", () => Pictures(ctx.Hub.Settings.AvatarStyle, images));
        void OnSettings() => TickGuard.Run("garden-settings", () =>
        {
            Pictures(ctx.Hub.Settings.AvatarStyle, images);
            UpdateStages();
        });
        Loaded += (_, _) =>
        {
            Looks.Changed -= OnLook; Looks.Changed += OnLook;
            ctx.Hub.Changed -= OnSettings; ctx.Hub.Changed += OnSettings;
            Appearance.Applied -= OnSettings; Appearance.Applied += OnSettings;
            Pictures(ctx.Hub.Settings.AvatarStyle, images);
            UpdateStages();
            UpdateLayoutForWidth();
        };
        Unloaded += (_, _) =>
        {
            Looks.Changed -= OnLook;
            ctx.Hub.Changed -= OnSettings;
            Appearance.Applied -= OnSettings;
        };
    }

    private string _shownLook = "";

    // Sprout is drawn with the chosen pot; reloaded when the style or look changes.
    private void Pictures(string style, List<(Image Image, string Asset)> images)
    {
        var key = style + "/" + Looks.Current.Key;
        if (key == _shownLook) return;
        _shownLook = key;
        foreach (var (image, asset) in images) _ = Load(image, style, asset);
    }

    private static async Task Load(Image image, string style, string asset) =>
        image.Source = await NudgeCardWindow.LoadAvatarAsync(style, asset, 240);
}

public sealed class AboutPage : Page
{
    public AboutPage(MainContext ctx)
    {
        var crash = new HyperlinkButton { Padding = new Thickness(0) };
        ToolTipService.SetToolTip(crash, Loc.Get("About_CrashLink_Tip"));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(crash, Loc.Get("About_CrashLink_Tip"));
        crash.Click += (_, _) => ctx.Navigate("settings");
        var privacy = new HyperlinkButton { Content = Loc.Get("About_Privacy"), Padding = new Thickness(0), NavigateUri = new Uri("https://github.com/MindThaApp/desk-pal-privacy") };
        ToolTipService.SetToolTip(privacy, Loc.Get("About_Privacy_Tip"));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(privacy, Loc.Get("About_Privacy"));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(privacy, Loc.Get("About_Privacy_Tip"));
        var whatsNew = new HyperlinkButton { Content = Loc.Get("About_WhatsNew"), Padding = new Thickness(0) };
        ToolTipService.SetToolTip(whatsNew, Loc.Get("About_WhatsNew_Tip"));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(whatsNew, Loc.Get("About_WhatsNew"));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(whatsNew, Loc.Get("About_WhatsNew_Tip"));
        whatsNew.Click += (_, _) => TickGuard.Run("about-whats-new", () => WhatsNewWindow.Open(ctx.Navigate));
        var tour = new HyperlinkButton { Content = Loc.Get("Tour_Open"), Padding = new Thickness(0) };
        ToolTipService.SetToolTip(tour, Loc.Get("Tour_Open_Tip"));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(tour, Loc.Get("Tour_Open"));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(tour, Loc.Get("Tour_Open_Tip"));
        tour.Click += (_, _) => TickGuard.Run("about-tour", () => TourWindow.Open());
        var feedback = new Button
        {
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                Children = { new FontIcon { Glyph = "\uED15", FontSize = 14 }, new TextBlock { Text = Loc.Get("SendFeedback") } },
            },
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        ToolTipService.SetToolTip(feedback, Loc.Get("SendFeedbackTip"));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(feedback, Loc.Get("SendFeedback"));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(feedback, Loc.Get("SendFeedbackTip"));
        feedback.Click += (_, _) => TickGuard.Run("about-feedback", () => FeedbackLink.Open());
        var folder = new HyperlinkButton { Content = Loc.Get("About_DataFolder"), Padding = new Thickness(0) };
        ToolTipService.SetToolTip(folder, Loc.Get("About_DataFolder_Tip"));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(folder, Loc.Get("About_DataFolder"));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(folder, Loc.Get("About_DataFolder_Tip"));
        folder.Click += (_, _) => TickGuard.Run("about-data-folder", () => _ = Windows.System.Launcher.LaunchFolderPathAsync(AppData.Dir));
        var licenceText = PageKit.Body("", 0.8);
        void Refresh()
        {
            var m = ctx.Hub.Settings.CrashReports switch { CrashReportingMode.Never => Loc.Get("About_CrashOff"), _ => Loc.Get("About_CrashOn") };
            var crashLabel = Loc.Format("About_CrashLink", m);
            crash.Content = crashLabel;
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(crash, crashLabel);
            licenceText.Text = Loc.Format("About_Licence", ProPage.StatusText(Pro.State));
        }
        void OnChanged() => TickGuard.Run("about-refresh", Refresh);
        Loaded += (_, _) =>
        {
            ctx.Hub.Changed -= OnChanged; ctx.Hub.Changed += OnChanged;
            Pro.Changed -= OnChanged; Pro.Changed += OnChanged;
            Refresh();
        };
        Unloaded += (_, _) =>
        {
            ctx.Hub.Changed -= OnChanged;
            Pro.Changed -= OnChanged;
        };
        Refresh();

        var versionText = PageKit.Body(Loc.Format("About_Version", CrashReporting.ReleaseText), 0.8);
        versionText.IsTextSelectionEnabled = true;
        if (BuildFlavor.IsPersonalBuild)
        {
            var meta = System.Reflection.CustomAttributeExtensions.GetCustomAttributes<System.Reflection.AssemblyMetadataAttribute>(typeof(AboutPage).Assembly).ToList();
            string? Stamp(string key) => meta.FirstOrDefault(a => a.Key == key)?.Value;
            versionText.Text += "\n" + BuildStamp.AboutLine(true, Loc.Get("About_PersonalBuild"), Stamp(BuildStamp.CommitKey), Stamp(BuildStamp.DateKey));
        }

        Content = PageKit.Scroll(new StackPanel
        {
            Children =
            {
                PageKit.Title(Loc.Get("About_Title")),
                PageKit.Body(Loc.Get("About_Tagline")),
                versionText,
                licenceText,
                whatsNew,
                tour,
                feedback,
                crash,
                privacy,
                folder,
            },
        });
    }
}
