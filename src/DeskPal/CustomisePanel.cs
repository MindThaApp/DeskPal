using DeskPal.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

namespace DeskPal;

// The Customise section of the Bloop room (a Pro feature): Bloop's colour, a hat and Sprout's pot. The preview is the room's
// stage (StagePreview): the room places it, and every tap shows in it at once.
// Everyone can tap every option to see it in the preview. With Pro unlocked a tap saves the choice and every Bloop
// and Sprout follows. Without it the preview changes only, and "Keep this look" saves the choice for later and opens
// the Pro page; the saved look shows once Pro is unlocked and is never cleared when it lapses.
internal sealed partial class CustomisePanel : UserControl
{
    private static readonly BloopColour[] Colours = Enum.GetValues<BloopColour>();
    private static readonly BloopHat[] Hats = Enum.GetValues<BloopHat>();
    private static readonly PotStyle[] Pots = Enum.GetValues<PotStyle>();

    private readonly MainContext _ctx;
    private readonly Image _bloop = new() { Width = 220, Height = 220 };
    private readonly Image _sprout = new() { Width = 132, Height = 132, VerticalAlignment = VerticalAlignment.Bottom };
    private readonly List<(BloopColour Value, ToggleButton Button)> _colourButtons = [];
    private readonly List<(BloopHat Value, ToggleButton Button, Image Picture)> _hatButtons = [];
    private readonly List<(PotStyle Value, ToggleButton Button)> _potButtons = [];
    private readonly TextBlock _note = PageKit.Body("", 0.8);
    private readonly Button _keep = new() { Content = Loc.Get("Custom_Keep") };
    private readonly Button _seePro = new() { Content = Loc.Get("Pro_SeeMore") };
    private CharacterLook _preview = CharacterLook.Default;
    private long _loadVersion;
    private string _hatTileKey = "";

    public CustomisePanel(MainContext ctx)
    {
        _ctx = ctx;
        AutomationProperties.SetName(_bloop, Loc.Get("Custom_PreviewName"));
        AutomationProperties.SetAccessibilityView(_sprout, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        AutomationProperties.SetAutomationId(_note, "CustomiseStatusText");

        var colourRow = new List<UIElement>();
        foreach (var c in Colours)
        {
            var button = Tile(Loc.Get("Custom_Colour_" + c), Swatch(Brush(ColourShift.ForBloop(c), 0x7F, 0xB3, 0xE8)));
            var value = c;
            button.Click += (_, _) => Choose(_preview with { Colour = value }, s => s.Set(value));
            _colourButtons.Add((c, button));
            colourRow.Add(button);
        }

        var hatRow = new List<UIElement>();
        foreach (var h in Hats)
        {
            var picture = new Image { Width = 56, Height = 56 };
            var button = Tile(Loc.Get("Custom_Hat_" + h), picture);
            var value = h;
            button.Click += (_, _) => Choose(_preview with { Hat = value }, s => s.Set(value));
            _hatButtons.Add((h, button, picture));
            hatRow.Add(button);
        }

        var potRow = new List<UIElement>();
        foreach (var p in Pots)
        {
            var button = Tile(Loc.Get("Custom_Pot_" + p), Swatch(Brush(ColourShift.ForPot(p), 0xC9, 0x7B, 0x4A)));
            var value = p;
            button.Click += (_, _) => Choose(_preview with { Pot = value }, s => s.Set(value));
            _potButtons.Add((p, button));
            potRow.Add(button);
        }

        _keep.Click += (_, _) =>
        {
            // Saved now so it is there the moment Pro is unlocked; with Pro locked the default look still shows.
            var keep = _preview;
            Looks.Save(s => { s.Set(keep.Colour); s.Set(keep.Hat); s.Set(keep.Pot); });
            Pro.ShowOffer();
        };
        ToolTipService.SetToolTip(_keep, Loc.Get("Custom_Keep_Tip"));
        AutomationProperties.SetName(_keep, Loc.Get("Custom_Keep"));
        AutomationProperties.SetHelpText(_keep, Loc.Get("Custom_Keep_Tip"));
        AutomationProperties.SetAutomationId(_keep, "CustomiseKeepButton");

        _seePro.Click += (_, _) => Pro.ShowOffer();
        ToolTipService.SetToolTip(_seePro, Loc.Get("Pro_SeeMore_Tip"));
        AutomationProperties.SetName(_seePro, Loc.Get("Pro_SeeMore"));
        AutomationProperties.SetHelpText(_seePro, Loc.Get("Pro_SeeMore_Tip"));
        AutomationProperties.SetAutomationId(_seePro, "CustomiseSeeProButton");

        StagePreview = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Bottom, Children = { _bloop, _sprout } };

        var header = new Grid { ColumnSpacing = 8 };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var heading = PageKit.Heading(Loc.Get("Custom_Title"));
        var badge = new ProBadge();
        Grid.SetColumn(badge, 1);
        header.Children.Add(heading);
        header.Children.Add(badge);

        Content = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                header,
                PageKit.Body(Loc.Get("Custom_Intro"), 0.8),
                PageKit.Heading(Loc.Get("Custom_Colour")), Wrap(colourRow),
                PageKit.Heading(Loc.Get("Custom_Hat")), Wrap(hatRow),
                PageKit.Heading(Loc.Get("Custom_Pot")), Wrap(potRow),
                _note,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _keep, _seePro } },
            },
        };

        Loaded += (_, _) =>
        {
            Pro.Changed -= OnProChanged;
            Pro.Changed += OnProChanged;
            _ctx.Hub.Changed -= OnSettingsChanged;
            _ctx.Hub.Changed += OnSettingsChanged;
            _preview = Looks.Saved;
            Refresh();
        };
        Unloaded += (_, _) =>
        {
            Pro.Changed -= OnProChanged;
            _ctx.Hub.Changed -= OnSettingsChanged;
        };
    }

    // Bloop and Sprout as they will look: the room puts this on its stage. Sized by the room (SetPreviewSize).
    public FrameworkElement StagePreview { get; }

    public void SetPreviewSize(double bloop)
    {
        _bloop.Width = _bloop.Height = bloop;
        _sprout.Width = _sprout.Height = Math.Round(bloop * 0.6);
    }

    private string PictureStyle => _ctx.Hub.Settings.AvatarStyle is "soft3d" or "3d" ? "soft3d" : "flat";
    private string _shownStyle = "";

    private void OnProChanged() => TickGuard.Run("customise-pro", Refresh);

    private void OnSettingsChanged() => TickGuard.Run("customise-settings", () =>
    {
        if (PictureStyle != _shownStyle) Refresh();
    });

    private void Choose(CharacterLook next, Action<LookSettings> save)
    {
        _preview = next;
        var state = CustomisePanelState.Evaluate(new CustomisePanelInput(Pro.IsUnlocked, Looks.Saved, _preview));
        if (state.SavesImmediately) Looks.Save(save);
        Refresh();
    }

    private void Refresh()
    {
        foreach (var (v, b) in _colourButtons) b.IsChecked = v == _preview.Colour;
        foreach (var (v, b, _) in _hatButtons) b.IsChecked = v == _preview.Hat;
        foreach (var (v, b) in _potButtons) b.IsChecked = v == _preview.Pot;

        var state = CustomisePanelState.Evaluate(new CustomisePanelInput(Pro.IsUnlocked, Looks.Saved, _preview));
        // Locked: every tile still previews, and its tooltip says why a tap does not save.
        foreach (var button in _colourButtons.Select(t => t.Button).Concat(_hatButtons.Select(t => t.Button)).Concat(_potButtons.Select(t => t.Button)))
        {
            var label = AutomationProperties.GetName(button);
            var tip = state.SavesImmediately ? label : label + ". " + Loc.Get("Custom_Tile_PreviewOnly");
            ToolTipService.SetToolTip(button, tip);
            AutomationProperties.SetHelpText(button, state.SavesImmediately ? label : Loc.Get("Custom_Tile_PreviewOnly"));
        }
        _note.Text = Loc.Get(state.StatusKey);
        _note.Visibility = state.ShowStatusLine ? Visibility.Visible : Visibility.Collapsed;
        ApplyButton(_keep, state.KeepButton, "Custom_Keep_Tip");
        ApplyButton(_seePro, state.SeeProButton, "Pro_SeeMore_Tip");
        _ = LoadPicturesAsync();
    }

    private static void ApplyButton(Button button, CustomisePanelControlState state, string activeTipKey)
    {
        button.Visibility = state.Visible ? Visibility.Visible : Visibility.Collapsed;
        button.IsEnabled = state.Enabled;
        button.Style = state.IsPrimary ? DpStyles.Primary : null;
        var tip = Loc.Get(!state.Enabled && state.DisabledReasonKey is not null ? state.DisabledReasonKey : activeTipKey);
        ToolTipService.SetToolTip(button, tip);
        AutomationProperties.SetHelpText(button, tip);
    }

    private async Task LoadPicturesAsync()
    {
        var version = ++_loadVersion;
        var style = PictureStyle;
        var look = _preview;
        var bloop = await NudgeCardWindow.LoadAvatarAsync(style, "bloop-idle", 340, look);
        var sprout = await NudgeCardWindow.LoadAvatarAsync(style, "sprout-mood-happy", 208, look);
        if (version != _loadVersion) return;
        _bloop.Source = bloop;
        _sprout.Source = sprout;
        _shownStyle = style;

        // The hat tiles show Bloop in the colour being previewed.
        var tileKey = style + "/" + look.Colour;
        if (tileKey == _hatTileKey) return;
        _hatTileKey = tileKey;
        foreach (var (hat, _, picture) in _hatButtons)
        {
            var source = await NudgeCardWindow.LoadAvatarAsync(style, "bloop-idle", 112, look with { Hat = hat, Pot = PotStyle.Terracotta });
            if (_hatTileKey != tileKey) return;
            picture.Source = source;
        }
    }

    // The tiles wrap onto as many rows as the column needs: nothing hides behind a sideways scroll bar.
    private static ItemsRepeater Wrap(List<UIElement> tiles) => new()
    {
        ItemsSource = tiles,
        Layout = new UniformGridLayout { MinItemWidth = BloopRoomLayout.TileWidth(Appearance.TextScale), MinRowSpacing = 8, MinColumnSpacing = 8, ItemsStretch = UniformGridLayoutItemsStretch.Fill },
    };

    private static ToggleButton Tile(string label, UIElement picture)
    {
        var button = new ToggleButton
        {
            Padding = new Thickness(8),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Content = new StackPanel
            {
                Spacing = 4,
                HorizontalAlignment = HorizontalAlignment.Center,
                Children =
                {
                    picture,
                    new TextBlock { Text = label, FontSize = 12, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center },
                },
            },
        };
        AutomationProperties.SetName(button, label);
        ToolTipService.SetToolTip(button, label);
        return button;
    }

    private static Ellipse Swatch(Brush fill) => new()
    {
        Width = 36,
        Height = 36,
        Margin = new Thickness(0, 10, 0, 10),
        Fill = fill,
        Stroke = new SolidColorBrush(Windows.UI.Color.FromArgb(0x40, 0, 0, 0)),
        StrokeThickness = 1,
        HorizontalAlignment = HorizontalAlignment.Center,
    };

    private static SolidColorBrush Brush(ColourShift? shift, byte r, byte g, byte b)
    {
        if (shift is not null) (r, g, b) = shift.Apply(r, g, b);
        return new SolidColorBrush(Windows.UI.Color.FromArgb(255, r, g, b));
    }
}
