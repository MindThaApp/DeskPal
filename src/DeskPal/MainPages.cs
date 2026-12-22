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

    // A value below 1 means secondary text: it takes the theme's secondary text brush, it is never faded.
    public static TextBlock Body(string text, double secondaryLevel = 1)
    {
        var t = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap };
        if (secondaryLevel < 1) t.Style = DpStyles.Secondary;
        return t;
    }

    public static void SetButtonText(Button button, string text)
    {
        if (button.Content is TextBlock tb) tb.Text = text; else button.Content = text;
        WrapButtonContent(button);
        AutomationProperties.SetName(button, text);
    }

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

// The Bloop room ("wardrobe"): Bloop's stage with a live preview of the look being chosen, the look tiles, Customise (colour,
// hat, pot; a Pro feature everyone can preview), sounds, and how to play. Everything applies at once. Wide windows put the
// controls in a 400 px column beside the stage; narrow ones stack them under it (BloopRoomLayout decides from the width).
public sealed class BloopPage : Page
{
    private readonly List<Border> _cards = [];

    public BloopPage(MainContext ctx)
    {
        var settings = ctx.Hub.Settings;
        var customise = new CustomisePanel(ctx);

        // ---- the stage: the wall, Bloop and Sprout in the chosen look, standing on the Midnight Ink desk ----
        var edge = new Border { Height = 3, VerticalAlignment = VerticalAlignment.Top, Style = (Style)Application.Current.Resources["DpStageDeskEdgeStyle"] };
        var deskLabel = new TextBlock
        {
            Text = Loc.Get("Bloop_Stage_Label"),
            FontSize = 12,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 16, 8),
            IsTextSelectionEnabled = true,
            Style = (Style)Application.Current.Resources["DpDeskTextStyle"],
        };
        var desk = new Border
        {
            Height = 64,
            VerticalAlignment = VerticalAlignment.Bottom,
            Style = (Style)Application.Current.Resources["DpStageDeskStyle"],
            Child = new Grid { Children = { edge, deskLabel } },
        };
        customise.StagePreview.HorizontalAlignment = HorizontalAlignment.Center;
        customise.StagePreview.VerticalAlignment = VerticalAlignment.Bottom;
        customise.StagePreview.Margin = new Thickness(0, 24, 0, 28);
        var stage = new Border
        {
            Style = (Style)Application.Current.Resources["DpStageCardStyle"],
            MinHeight = 320,
            Child = new Grid { Children = { desk, customise.StagePreview } },
        };
        AutomationProperties.SetAutomationId(stage, "BloopStage");
        AutomationProperties.SetName(stage, Loc.Get("Custom_PreviewName"));
        ToolTipService.SetToolTip(stage, Loc.Get("Custom_PreviewName"));
        AutomationProperties.SetHelpText(stage, Loc.Get("Custom_PreviewName"));

        // ---- the look tiles: Flat, Soft 3D, 3D; the note is the tooltip, never a line under the tile ----
        var row = new Grid { ColumnSpacing = 12 };
        for (var i = 0; i < 3; i++) row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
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
            var preview = new Image { Width = 88, Height = 88 };
            previews.Add((preview, key));
            var button = new ToggleButton
            {
                Padding = new Thickness(10),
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
                    },
                },
            };
            AutomationProperties_SetName(button, label);
            AutomationProperties.SetHelpText(button, note);
            AutomationProperties.SetAutomationId(button, "BloopLook_" + key);
            ToolTipService.SetToolTip(button, label + ". " + note);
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
        var lookCard = Card(new StackPanel { Spacing = 10, Children = { PageKit.Heading(Loc.Get("Bloop_Look")), row } });

        // ---- ways to play (the gestures the Today stage answers) ----
        var playBody = PageKit.Body(Loc.Get("Bloop_PlayText"));
        playBody.IsTextSelectionEnabled = true;
        var playCard = Card(new StackPanel { Spacing = 6, Children = { PageKit.Heading(Loc.Get("Bloop_Play")), playBody } });

        // ---- sounds ----
        var sounds = new ToggleSwitch { Header = Loc.Get("Bloop_Sounds"), OnContent = Loc.Get("Common_On"), OffContent = Loc.Get("Common_Off"), IsOn = ctx.Hub.InteractionSounds };
        AutomationProperties_SetName(sounds, Loc.Get("Bloop_Sounds"));
        ToolTipService.SetToolTip(sounds, Loc.Get("Settings_BloopSoundsSub"));
        AutomationProperties.SetHelpText(sounds, Loc.Get("Settings_BloopSoundsSub"));
        AutomationProperties.SetAutomationId(sounds, "BloopSounds");
        sounds.Toggled += (_, _) => ctx.Hub.InteractionSounds = sounds.IsOn;
        var soundsCard = Card(sounds);

        // ---- bond and evolution lines ----
        var bondText = PageKit.Body(Loc.Get("Bloop_BondText"), 0.7);
        var evolutionText = PageKit.Body(Loc.Get("Bloop_EvolutionText"), 0.7);
        bondText.IsTextSelectionEnabled = true;
        evolutionText.IsTextSelectionEnabled = true;
        var bondCard = Card(new StackPanel
        {
            Spacing = 4,
            Children = { PageKit.Heading(Loc.Get("Bloop_Bond")), bondText, new Border { Height = 8 }, PageKit.Heading(Loc.Get("Bloop_Evolution")), evolutionText },
        });

        // ---- Customise (colour, hat, pot): its own card in the controls column ----
        var customiseCard = Card(customise);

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
        void OnAppearance() => TickGuard.Run("bloop-page-appearance", () => { foreach (var card in _cards) Restyle(card); });
        Loaded += (_, _) =>
        {
            ctx.Hub.Changed -= OnHubChanged;
            ctx.Hub.Changed += OnHubChanged;
            Looks.Changed -= OnLook;
            Looks.Changed += OnLook;
            Appearance.Applied -= OnAppearance;
            Appearance.Applied += OnAppearance;
            OnHubChanged();
            Pictures();
            OnAppearance();
        };
        Unloaded += (_, _) =>
        {
            ctx.Hub.Changed -= OnHubChanged;
            Looks.Changed -= OnLook;
            Appearance.Applied -= OnAppearance;
        };

        var left = new StackPanel { Spacing = 16, Children = { stage, lookCard, playCard } };
        var right = new StackPanel { Spacing = 16, Children = { customiseCard, soundsCard, bondCard } };
        var body = new Grid { ColumnSpacing = 16, RowSpacing = 16, MaxWidth = 1400, HorizontalAlignment = HorizontalAlignment.Stretch, Children = { left, right } };
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(BloopRoomLayout.ControlsColumn) });
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Content = new ScrollViewer
        {
            Content = body,
            IsTabStop = false,
            HorizontalScrollMode = ScrollMode.Disabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        AutomationProperties.SetAutomationId(this, "BloopRoomPage");

        void LayoutRoom()
        {
            var layout = BloopRoomLayout.Evaluate(ActualWidth);
            body.Padding = new Thickness(layout.Padding, 2, layout.Padding, layout.Padding);
            body.ColumnDefinitions[1].Width = layout.TwoColumns ? new GridLength(layout.ControlsWidth) : new GridLength(0);
            Grid.SetRow(left, 0);
            Grid.SetColumn(left, 0);
            Grid.SetColumnSpan(left, layout.TwoColumns ? 1 : 2);
            Grid.SetRow(right, layout.TwoColumns ? 0 : 1);
            Grid.SetColumn(right, layout.TwoColumns ? 1 : 0);
            Grid.SetColumnSpan(right, layout.TwoColumns ? 1 : 2);
            customise.SetPreviewSize(layout.PreviewSize);
            // Stage height follows the preview so the desk never covers Bloop.
            stage.MinHeight = layout.PreviewSize + 120;
        }
        SizeChanged += (_, _) => LayoutRoom();
        Loaded += (_, _) => LayoutRoom();
    }

    private Border Card(UIElement child)
    {
        var card = new Border { Style = (Style)Application.Current.Resources["CardSurfaceStyle"], BorderThickness = new Thickness(1), Child = child };
        Restyle(card);
        _cards.Add(card);
        return card;
    }

    // Cards follow the corner and density choices live, like the Settings cards.
    private static void Restyle(Border card)
    {
        card.CornerRadius = Appearance.CardRadius;
        card.Padding = Appearance.CardPadding;
    }

    private static string Current(DeskPalSettings s) => s.AvatarStyle is "soft3d" or "3d" ? s.AvatarStyle : "flat";

    private static void AutomationProperties_SetName(DependencyObject o, string name) =>
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(o, name);

    private static async Task LoadAsync(Image image, string style) =>
        image.Source = await NudgeCardWindow.LoadAvatarAsync(style, "bloop-idle", 240);
}

// The Garden room: Sprout's four stages standing on a shelf (a sky card, a sill line and a soil band). Desk Pal does not track
// Sprout's growth yet, so this is a gallery: the stored stage is marked "you are here" as it is stored and no stage is made up.
public sealed class GardenPage : Page
{
    public GardenPage(MainContext ctx)
    {
        var stageGrid = new Grid { ColumnSpacing = 0, RowSpacing = 0 };
        for (var c = 0; c < 4; c++) stageGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (var r = 0; r < 2; r++) stageGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var stages = GardenShelfLayout.Stages.Select(s => (s.Stage, s.Asset, Label: Loc.Get(s.LabelKey))).ToArray();
        var currentStage = GardenShelfLayout.CurrentStage(ctx.Hub.Settings.SproutStage);
        var images = new List<(Image Image, string Asset)>();
        var stageCards = new List<(int Stage, Grid Card, FrameworkElement Badge)>();
        for (var idx = 0; idx < stages.Length; idx++)
        {
            var (stage, asset, label) = stages[idx];
            var image = new Image { Width = 132, Height = 132, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, -6) };
            AutomationProperties.SetAccessibilityView(image, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
            images.Add((image, asset));
            // "You are here": a small pill in the identity colour (the same pair as the Now chip on the day ribbon).
            var badge = new Border
            {
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(10, 2, 10, 3),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 6, 0, 0),
                Style = (Style)Application.Current.Resources["DpRibbonNowChipStyle"],
                Visibility = stage == currentStage ? Visibility.Visible : Visibility.Collapsed,
                Child = new TextBlock
                {
                    Text = Loc.Get("Garden_CurrentStage"),
                    FontSize = 12,
                    FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                    TextWrapping = TextWrapping.Wrap,
                    TextAlignment = TextAlignment.Center,
                    Style = (Style)Application.Current.Resources["DpRibbonNowTextStyle"],
                },
            };
            var sill = new Border { Height = 3, Style = (Style)Application.Current.Resources["DpShelfSillStyle"] };
            var soil = new Border
            {
                Padding = new Thickness(8, 10, 8, 12),
                Style = (Style)Application.Current.Resources["DpShelfSoilStyle"],
                Child = new StackPanel
                {
                    VerticalAlignment = VerticalAlignment.Top,
                    Children =
                    {
                        new TextBlock { Text = label, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, IsTextSelectionEnabled = true, Style = (Style)Application.Current.Resources["DpShelfTextStyle"] },
                        badge,
                    },
                },
            };
            var card = new Grid { HorizontalAlignment = HorizontalAlignment.Stretch };
            card.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            card.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            card.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            Grid.SetRow(sill, 1);
            Grid.SetRow(soil, 2);
            card.Children.Add(image);
            card.Children.Add(sill);
            card.Children.Add(soil);
            if (stage == currentStage)
            {
                ToolTipService.SetToolTip(card, $"{label} — {Loc.Get("Garden_CurrentStage")}");
                AutomationProperties.SetName(card, $"{label} ({Loc.Get("Garden_CurrentStage")})");
                AutomationProperties.SetHelpText(card, Loc.Get("Garden_CurrentStage"));
            }
            else
            {
                ToolTipService.SetToolTip(card, label);
                AutomationProperties.SetName(card, label);
                AutomationProperties.SetHelpText(card, Loc.Get("Garden_Intro"));
            }
            Grid.SetColumn(card, idx);
            stageCards.Add((stage, card, badge));
            stageGrid.Children.Add(card);
        }

        var stretch = new Button
        {
            Content = Loc.Get("Palette_Stretch"),
            Style = DpStyles.Primary,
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
        var heading = new TextBlock
        {
            Text = Loc.Get("Garden_Title"),
            FontSize = 28,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap,
            IsTextSelectionEnabled = true,
            Style = (Style)Application.Current.Resources["DpShelfTextStyle"],
        };
        AutomationProperties.SetHeadingLevel(heading, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level1);
        var intro = new TextBlock { Text = Loc.Get("Garden_Intro"), TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true, Style = (Style)Application.Current.Resources["DpShelfTextStyle"] };
        var header = new StackPanel { Spacing = 4, Margin = new Thickness(24, 22, 24, 12), Children = { heading, intro } };
        var shelf = new Grid { MinHeight = 380 };
        shelf.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        shelf.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(stageGrid, 1);
        stageGrid.VerticalAlignment = VerticalAlignment.Bottom;
        shelf.Children.Add(header);
        shelf.Children.Add(stageGrid);
        var sky = new Border { Style = (Style)Application.Current.Resources["DpShelfSkyStyle"], Child = shelf };
        AutomationProperties.SetAutomationId(sky, "GardenShelf");
        var body = new StackPanel { Spacing = 16, HorizontalAlignment = HorizontalAlignment.Stretch, Children = { sky, actions } };
        Content = new ScrollViewer
        {
            Content = body,
            IsTabStop = false,
            HorizontalScrollMode = ScrollMode.Disabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };

        void UpdateLayoutForWidth()
        {
            var width = ActualWidth;
            if (width <= 0) return;
            var layout = GardenShelfLayout.Evaluate(width);
            body.Padding = new Thickness(layout.Padding, 2, layout.Padding, layout.Padding);
            var twoCol = width < 620;
            foreach (var (img, _) in images)
            {
                img.Width = layout.PotSize;
                img.Height = layout.PotSize;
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
            var active = GardenShelfLayout.CurrentStage(ctx.Hub.Settings.SproutStage);
            for (var idx = 0; idx < stageCards.Count; idx++)
            {
                var (s, card, badge) = stageCards[idx];
                var label = stages[idx].Label;
                var isCurrent = s == active;
                badge.Visibility = isCurrent ? Visibility.Visible : Visibility.Collapsed;
                if (isCurrent)
                {
                    ToolTipService.SetToolTip(card, $"{label} — {Loc.Get("Garden_CurrentStage")}");
                    AutomationProperties.SetName(card, $"{label} ({Loc.Get("Garden_CurrentStage")})");
                    AutomationProperties.SetHelpText(card, Loc.Get("Garden_CurrentStage"));
                }
                else
                {
                    ToolTipService.SetToolTip(card, label);
                    AutomationProperties.SetName(card, label);
                    AutomationProperties.SetHelpText(card, Loc.Get("Garden_Intro"));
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
        var crash = new HyperlinkButton { Style = DpStyles.Link, Padding = new Thickness(0) };
        ToolTipService.SetToolTip(crash, Loc.Get("About_CrashLink_Tip"));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(crash, Loc.Get("About_CrashLink_Tip"));
        crash.Click += (_, _) => ctx.Navigate("settings");
        var privacy = new HyperlinkButton { Style = DpStyles.Link, Content = Loc.Get("About_Privacy"), Padding = new Thickness(0), NavigateUri = new Uri("https://github.com/MindThaApp/desk-pal-privacy") };
        ToolTipService.SetToolTip(privacy, Loc.Get("About_Privacy_Tip"));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(privacy, Loc.Get("About_Privacy"));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(privacy, Loc.Get("About_Privacy_Tip"));
        var whatsNew = new HyperlinkButton { Style = DpStyles.Link, Content = Loc.Get("About_WhatsNew"), Padding = new Thickness(0) };
        ToolTipService.SetToolTip(whatsNew, Loc.Get("About_WhatsNew_Tip"));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(whatsNew, Loc.Get("About_WhatsNew"));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(whatsNew, Loc.Get("About_WhatsNew_Tip"));
        whatsNew.Click += (_, _) => TickGuard.Run("about-whats-new", () => WhatsNewWindow.Open(ctx.Navigate));
        var tour = new HyperlinkButton { Style = DpStyles.Link, Content = Loc.Get("Tour_Open"), Padding = new Thickness(0) };
        ToolTipService.SetToolTip(tour, Loc.Get("Tour_Open_Tip"));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(tour, Loc.Get("Tour_Open"));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(tour, Loc.Get("Tour_Open_Tip"));
        tour.Click += (_, _) => TickGuard.Run("about-tour", () => TourWindow.Open());
        var feedbackIcon = new FontIcon { Glyph = "\uED15", FontSize = 14 };
        AutomationProperties.SetAccessibilityView(feedbackIcon, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        var feedback = new Button
        {
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                Children = { feedbackIcon, new TextBlock { Text = Loc.Get("SendFeedback") } },
            },
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        ToolTipService.SetToolTip(feedback, Loc.Get("SendFeedbackTip"));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(feedback, Loc.Get("SendFeedback"));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(feedback, Loc.Get("SendFeedbackTip"));
        feedback.Click += (_, _) => TickGuard.Run("about-feedback", () => FeedbackLink.Open());
        var folder = new HyperlinkButton { Style = DpStyles.Link, Content = Loc.Get("About_DataFolder"), Padding = new Thickness(0) };
        ToolTipService.SetToolTip(folder, Loc.Get("About_DataFolder_Tip"));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(folder, Loc.Get("About_DataFolder"));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHelpText(folder, Loc.Get("About_DataFolder_Tip"));
        folder.Click += (_, _) => TickGuard.Run("about-data-folder", () => _ = OffscreenGate.OpenDataFolder());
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
