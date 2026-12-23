using System.Runtime.InteropServices;
using DeskPal.Core;
using Microsoft.UI;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI.ViewManagement;

namespace DeskPal;

// Applies Settings > Appearance to the app chrome. Pet art is content and is never touched here.
// Windows register once (after their content exists); Apply() re-reads the settings and updates every live window.
internal static class Appearance
{
    // What a window may do with Material: Chrome follows Mica / Acrylic / Solid; Surface (pop-ups, cards) keeps its own
    // translucent look and only changes for Solid.
    internal enum Role { Chrome, Surface }

    private sealed class Entry(Window window, FrameworkElement root, Role role)
    {
        public readonly WeakReference<Window> Window = new(window);
        public readonly WeakReference<FrameworkElement> Root = new(root);
        public readonly Role Role = role;
        public readonly SystemBackdrop? OriginalBackdrop = window.SystemBackdrop;
        public readonly Brush? OriginalBackground = root is Control c ? c.Background : root is Panel p ? p.Background : null;
        public readonly Style? OriginalStyle = root.Style;
        public bool BackdropSuspended;
    }

    private static readonly List<Entry> Entries = [];
    private static readonly List<WeakReference<TextBlock>> Secondary = [];
    private static DeskPalSettings? _settings;
    private static AppearanceSettings? _applied;
    private static bool? _appliedDark;
    private static bool? _appliedHc;
    private static AccessibilitySettings? _accessibility;
    private static UISettings? _colourWatcher;
    private static bool _watching;
    private static bool _stopped;

    private static AppearanceSettings Current => _settings?.Appearance ?? new AppearanceSettings();

    // Fired after Apply so pages can restyle their own cards.
    public static event Action? Applied;

    public static void Attach(DeskPalSettings settings)
    {
        _settings = settings;
        Motion.UserMode = settings.Appearance.Motion;
        DefineBrushes(settings.Appearance);
        WatchSystemColours();
    }

    // Windows High Contrast, the system theme and the accent can change while the app runs. The brushes and every open
    // window are re-applied at once, not only when a setting in the app changes.
    // ColorValuesChanged comes first and on its own: it also fires when High Contrast is switched, and it works in an
    // unpackaged run, where Windows refuses the HighContrastChanged subscription (COMException 0x80070490).
    private static void WatchSystemColours()
    {
        if (_watching) return;
        var queue = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
        if (queue is null) return;
        _watching = true;
        void Reapply() => queue.TryEnqueue(() => { if (!_stopped) TickGuard.Run("appearance-system-change", () => Apply(force: true)); });
        SystemWatch.SubscribeEach(Logger.Log,
            ("colour values", () =>
            {
                var ui = new UISettings();
                ui.ColorValuesChanged += (_, _) => Reapply();
                _colourWatcher = ui;
            }),
            ("high contrast", () =>
            {
                var access = new AccessibilitySettings();
                access.HighContrastChanged += (_, _) => Reapply();
                _accessibility = access;
            }));
    }

    // Called first thing when the app quits: work queued for later (text scaling, system colour changes) must not
    // touch windows whose XAML is already torn down (that throws RPC_E_WRONG_THREAD 0x8001010E).
    public static void Stop() => _stopped = true;

    public static void Register(Window window, FrameworkElement root, Role role)
    {
        if (Loc.IsRightToLeft) root.FlowDirection = FlowDirection.RightToLeft;
        lock (Entries) Entries.Add(new Entry(window, root, role));
        // Pages swap in and templates realise later, so new text and controls are scaled as layout settles.
        root.LayoutUpdated += (_, _) => QueueScale(root);
        Apply(force: true);
    }

    // Hidden flyouts and overlays clear their SystemBackdrop during teardown; mark them suspended so a background
    // Appearance.Apply() does not re-attach a backdrop onto a hidden HWND, and restore on Show.
    public static void SetBackdropSuspended(Window window, bool suspended)
    {
        Entry? target = null;
        lock (Entries)
        {
            Entries.RemoveAll(e => !e.Window.TryGetTarget(out _) || !e.Root.TryGetTarget(out _));
            foreach (var e in Entries)
            {
                if (e.Window.TryGetTarget(out var w) && ReferenceEquals(w, window))
                {
                    e.BackdropSuspended = suspended;
                    target = e;
                    break;
                }
            }
        }
        if (target is null) return;
        if (suspended)
        {
            if (target.Root.TryGetTarget(out var root)) TrySetBackdrop(window, null, root);
        }
        else if (target.Root.TryGetTarget(out var root))
        {
            var a = Current;
            var hc = HighContrast();
            ApplyWindow(target, window, root, a, hc, refresh: false);
        }
    }

    public static void TrackSecondary(TextBlock t)
    {
        lock (Secondary) Secondary.Add(new WeakReference<TextBlock>(t));
        t.FontSize = 12;
    }

    // Text size: every text block and control in a chrome window is scaled from the size it was built with, so headings,
    // buttons and nav items all follow the step. Leaf controls are not descended into (their template text inherits).
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<DependencyObject, StrongBox> BaseSizes = new();
    private sealed class StrongBox(double v) { public readonly double Value = v; }
    private static readonly HashSet<FrameworkElement> ScaleQueued = [];

    private static void QueueScale(FrameworkElement root)
    {
        if (!ScaleQueued.Add(root)) return;
        root.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            ScaleQueued.Remove(root);
            if (_stopped) return;
            try { ScaleTree(root, Current.TextStep); } catch (Exception ex) { Logger.Log("text scale failed: " + ErrorDetails.Describe(ex)); }
        });
    }

    private static bool IsLeaf(DependencyObject d) =>
        d is Button or ToggleSwitch or ComboBox or NumberBox or CheckBox or RadioButton or TextBox or NavigationViewItem or ProgressRing
            or Microsoft.UI.Xaml.Controls.Primitives.ToggleButton;

    // Text the user can select and copy (status lines, errors, tiles, version and commit, dialogs). The exceptions are
    // text that belongs to something you click: buttons, links, navigation labels, list and menu items.
    // SelectionExceptions below is the whole list; a test keeps it in step with the code.
    internal static readonly string[] SelectionExceptions = ["ButtonBase (Button, HyperlinkButton, ToggleButton)", "SelectorItem (list, combo and tab items)", "NavigationViewItem", "MenuFlyoutItemBase"];

    private static bool IsPointerTarget(DependencyObject d) =>
        d is Microsoft.UI.Xaml.Controls.Primitives.ButtonBase or Microsoft.UI.Xaml.Controls.Primitives.SelectorItem
            or NavigationViewItem or MenuFlyoutItemBase;

    // Selectable text is a Tab stop; headings, labels and countdowns stay selectable with the mouse but are skipped by Tab.
    internal static bool IsHeadingOrLabel(TextBlock t)
    {
        if (t.FontWeight.Weight >= 600) return true;
        var res = Application.Current?.Resources;
        foreach (var key in new[] { "TitleTextBlockStyle", "SubtitleTextBlockStyle", "BodyStrongTextBlockStyle" })
            if (t.Style is { } s && res is not null && res.TryGetValue(key, out var v) && ReferenceEquals(v, s)) return true;
        return t.TextWrapping == TextWrapping.NoWrap && (t.Text?.Length ?? 0) <= 24;
    }

    private static void ScaleTree(DependencyObject d, int step, bool selectable = true)
    {
        if (d is TextBlock || IsLeaf(d))
        {
            var box = BaseSizes.GetValue(d, _ => new StrongBox(d is TextBlock tb ? tb.FontSize : ((Control)d).FontSize));
            var target = Math.Max(8, box.Value + step);
            if (d is TextBlock t)
            {
                if (Math.Abs(t.FontSize - target) > 0.01) t.FontSize = target;
                if (selectable && !t.IsTextSelectionEnabled)
                {
                    t.IsTextSelectionEnabled = true;
                    if (IsHeadingOrLabel(t)) t.IsTabStop = false;
                }
            }
            else if (d is Control c && Math.Abs(c.FontSize - target) > 0.01) c.FontSize = target;
        }
        if (d is not TextBlock && !IsLeaf(d) || d is NavigationViewItem)
        {
            var below = selectable && !IsPointerTarget(d);
            var n = VisualTreeHelper.GetChildrenCount(d);
            for (var i = 0; i < n; i++) ScaleTree(VisualTreeHelper.GetChild(d, i), step, below);
        }
    }

    public static int TextStep => Current.TextStep;
    public static double BaseSize => 14 + Current.TextStep;
    // The user's text size as a factor of the default (1.0 at the default step), for sizes that must grow with the text.
    public static double TextScale => (14 + Current.TextStep) / 14.0;
    public static double SmallSize => 12 + Current.TextStep;

    public static CornerRadius CardRadius => Current.Corners switch
    {
        CornerChoice.Square => new CornerRadius(0),
        CornerChoice.ExtraRound => new CornerRadius(12),
        _ => new CornerRadius(8),
    };

    private static CornerRadius ControlRadius => Current.Corners switch
    {
        CornerChoice.Square => new CornerRadius(0),
        CornerChoice.ExtraRound => new CornerRadius(8),
        _ => new CornerRadius(4),
    };

    public static Thickness CardPadding => Current.Density switch
    {
        DensityChoice.Comfortable => new Thickness(20, 16, 20, 16),
        DensityChoice.Compact => new Thickness(12, 6, 12, 6),
        _ => new Thickness(16, 12, 16, 12),
    };

    public static double RowSpacing => Current.Density switch
    {
        DensityChoice.Comfortable => 12,
        DensityChoice.Compact => 4,
        _ => 8,
    };

    internal static bool HighContrast()
    {
        try { return new AccessibilitySettings().HighContrast; } catch { return false; }
    }

    private static bool SystemIsDark()
    {
        try
        {
            var c = new UISettings().GetColorValue(UIColorType.Background);
            return c.R + c.G + c.B < 384;
        }
        catch { return false; }
    }

    private static readonly UISettings AccentUi = new();

    // The accent colour in effect: the chosen preset, else the Windows accent. Used to tint the tray icon.
    public static (byte R, byte G, byte B) AccentRgb()
    {
        try
        {
            var a = Current.Accent;
            if (a != AccentChoice.Windows && Palette.TryGetValue(a, out var p))
            {
                var c = Hex(p.Dark);
                return (c.R, c.G, c.B);
            }
            var w = AccentUi.GetColorValue(UIColorType.Accent);
            return (w.R, w.G, w.B);
        }
        catch { return (0x47, 0x9E, 0xF5); }
    }

    private static bool EffectiveDark(AppearanceSettings a) =>
        a.Theme == ThemeChoice.Dark || (a.Theme == ThemeChoice.System && SystemIsDark());

    public static void Apply() => Apply(force: false);

    private static void Apply(bool force)
    {
        try
        {
            var a = Current;
            var hc = HighContrast();
            var dark = EffectiveDark(a);
            var themeNeedsRefresh = force || _applied is null || _applied.Accent != a.Accent || _applied.Corners != a.Corners
                || _appliedDark != dark || _appliedHc != hc;

            Motion.UserMode = a.Motion;
            if (themeNeedsRefresh) ApplyResources(a, hc, dark);

            List<Entry> live;
            lock (Entries)
            {
                Entries.RemoveAll(e => !e.Window.TryGetTarget(out _) || !e.Root.TryGetTarget(out _));
                live = [.. Entries];
            }
            foreach (var e in live)
            {
                if (!e.Window.TryGetTarget(out var w) || !e.Root.TryGetTarget(out var root)) continue;
                ApplyWindow(e, w, root, a, hc, themeNeedsRefresh);
            }

            lock (Secondary)
            {
                Secondary.RemoveAll(r => !r.TryGetTarget(out _));
            }

            _applied = new AppearanceSettings
            {
                Theme = a.Theme, Accent = a.Accent, Material = a.Material, Corners = a.Corners,
                Density = a.Density, TextStep = a.TextStep, Motion = a.Motion,
            };
            _appliedDark = dark;
            _appliedHc = hc;
            foreach (var e in live) if (e.Root.TryGetTarget(out var r) && r.IsLoaded) QueueScale(r);
            Applied?.Invoke();
        }
        catch (Exception ex) { Logger.Log("appearance apply failed: " + ex.Message); }
    }

    private static void ApplyWindow(Entry e, Window w, FrameworkElement root, AppearanceSettings a, bool hc, bool refresh)
    {
        var wanted = DpPalette.RequestedTheme(a.Theme, hc) switch
        {
            RequestedThemeKind.Light => ElementTheme.Light,
            RequestedThemeKind.Dark => ElementTheme.Dark,
            _ => ElementTheme.Default,
        };
        if (refresh && root.RequestedTheme == wanted && root.IsLoaded)
        {
            // Theme-bound brushes and radii only re-read their resources when the theme changes, so nudge it and put it back.
            root.RequestedTheme = root.ActualTheme == ElementTheme.Dark ? ElementTheme.Light : ElementTheme.Dark;
        }
        root.RequestedTheme = wanted;

        var solid = hc || a.Material == MaterialChoice.Solid || (e.Role == Role.Chrome && !SupportsModernBackdrop);
        if (e.BackdropSuspended)
        {
            TrySetBackdrop(w, null, root);
        }
        else if (solid)
        {
            TrySetBackdrop(w, null, root);
            ApplySolidBackground(root);
        }
        else if (e.Role == Role.Chrome)
        {
            RestoreBackground(root, e);
            var wantAcrylic = a.Material == MaterialChoice.Acrylic;
            if (wantAcrylic && DesktopAcrylicController.IsSupported())
            {
                if (w.SystemBackdrop is not DesktopAcrylicBackdrop && !TrySetBackdrop(w, new DesktopAcrylicBackdrop(), root))
                {
                    ApplySolidBackground(root);
                }
            }
            else if (!wantAcrylic && MicaController.IsSupported())
            {
                if (w.SystemBackdrop is not MicaBackdrop && !TrySetBackdrop(w, new MicaBackdrop(), root))
                {
                    ApplySolidBackground(root);
                }
            }
            else
            {
                TrySetBackdrop(w, null, root);
                ApplySolidBackground(root);
            }
        }
        else
        {
            RestoreBackground(root, e);
            if (w.SystemBackdrop is null && e.OriginalBackdrop is not null)
            {
                TrySetBackdrop(w, e.OriginalBackdrop, root);
            }
        }

        ApplyTitleBar(w, hc, EffectiveDark(a));
    }

    private static bool SupportsModernBackdrop => Environment.OSVersion.Version.Build >= 22000;

    private static bool TrySetBackdrop(Window w, SystemBackdrop? backdrop, FrameworkElement root)
    {
        try
        {
            w.SystemBackdrop = backdrop;
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or COMException or InvalidOperationException)
        {
            Logger.Log("backdrop switch fell back to solid: " + ex.Message);
            try { w.SystemBackdrop = null; } catch { /* window already closed */ }
            return false;
        }
    }

    // The system title bar follows the effective theme (it otherwise stays light). High contrast keeps system colours.
    private static void ApplyTitleBar(Window w, bool hc, bool dark)
    {
        try
        {
            var tb = w.AppWindow.TitleBar;
            if (!Microsoft.UI.Windowing.AppWindowTitleBar.IsCustomizationSupported()) return;
            if (hc)
            {
                tb.BackgroundColor = tb.ForegroundColor = tb.InactiveBackgroundColor = tb.InactiveForegroundColor = null;
                tb.ButtonBackgroundColor = tb.ButtonForegroundColor = tb.ButtonHoverBackgroundColor = tb.ButtonHoverForegroundColor = null;
                tb.ButtonPressedBackgroundColor = tb.ButtonPressedForegroundColor = null;
                tb.ButtonInactiveBackgroundColor = tb.ButtonInactiveForegroundColor = null;
                return;
            }
            var bg = dark ? Hex("202020") : Hex("F3F3F3");
            var fg = dark ? Hex("FFFFFF") : Hex("000000");
            var dim = dark ? Hex("9D9D9D") : Hex("7A7A7A");
            var hover = dark ? Hex("333333") : Hex("E0E0E0");
            var press = dark ? Hex("444444") : Hex("CCCCCC");
            tb.BackgroundColor = bg; tb.ForegroundColor = fg;
            tb.InactiveBackgroundColor = bg; tb.InactiveForegroundColor = dim;
            // A window that draws its own title bar (the main window) keeps its caption buttons see-through over its backdrop.
            var buttonBg = w.ExtendsContentIntoTitleBar ? Microsoft.UI.Colors.Transparent : bg;
            tb.ButtonBackgroundColor = buttonBg; tb.ButtonForegroundColor = fg;
            tb.ButtonInactiveBackgroundColor = buttonBg; tb.ButtonInactiveForegroundColor = dim;
            tb.ButtonHoverBackgroundColor = hover; tb.ButtonHoverForegroundColor = fg;
            tb.ButtonPressedBackgroundColor = press; tb.ButtonPressedForegroundColor = fg;
        }
        catch (Exception ex) { Logger.Log("title bar theme failed: " + ex.Message); }
    }

    private static void SetBackground(FrameworkElement root, Brush? brush)
    {
        if (root is Control c) c.Background = brush;
        else if (root is Panel p) p.Background = brush;
    }

    private static void ApplySolidBackground(FrameworkElement root)
    {
        var styleKey = root switch
        {
            Grid => "SolidGridBackgroundStyle",
            StackPanel => "SolidStackPanelBackgroundStyle",
            Page => "SolidPageBackgroundStyle",
            _ => null,
        };
        if (styleKey is not null && Application.Current.Resources.TryGetValue(styleKey, out var s) && s is Style style)
        {
            root.ClearValue(root is Control ? Control.BackgroundProperty : Panel.BackgroundProperty);
            root.Style = style;
            return;
        }
        SetBackground(root, ThemeBrush.Resolve(root, "SolidBackgroundFillColorBaseBrush"));
    }

    private static void RestoreBackground(FrameworkElement root, Entry e)
    {
        if (root.Style != e.OriginalStyle) root.Style = e.OriginalStyle;
        SetBackground(root, e.OriginalBackground);
    }

    private static readonly Dictionary<AccentChoice, (string Light, string Dark)> Palette = new()
    {
        [AccentChoice.MidnightInk] = ("012837", "A3EAF5"),
        [AccentChoice.Blue] = ("0F6CBD", "479EF5"),
        [AccentChoice.Teal] = ("0B7A75", "3CC4BC"),
        [AccentChoice.Violet] = ("6B4FBB", "A58BF0"),
        [AccentChoice.Rose] = ("B4325A", "F07A9C"),
        [AccentChoice.Orange] = ("B5530F", "F2A15B"),
    };

    private static readonly string[] AccentKeys =
    [
        "SystemAccentColor", "SystemAccentColorLight1", "SystemAccentColorLight2", "SystemAccentColorLight3",
        "SystemAccentColorDark1", "SystemAccentColorDark2", "SystemAccentColorDark3",
        "AccentFillColorDefaultBrush", "AccentFillColorSecondaryBrush", "AccentFillColorTertiaryBrush",
        "AccentTextFillColorPrimaryBrush", "AccentTextFillColorSecondaryBrush", "AccentTextFillColorTertiaryBrush",
    ];

    private static Windows.UI.Color Hex(string rgb, byte alpha = 255) =>
        Windows.UI.Color.FromArgb(alpha, Convert.ToByte(rgb[..2], 16), Convert.ToByte(rgb[2..4], 16), Convert.ToByte(rgb[4..6], 16));

    private static void ApplyResources(AppearanceSettings a, bool hc, bool dark)
    {
        var res = Application.Current.Resources;
        // Windows accent (and the high-contrast palette) is the framework's own, so the overrides are simply removed.
        foreach (var k in AccentKeys) res.Remove(k);
        if (a.Accent != AccentChoice.Windows && !hc && Palette.TryGetValue(a.Accent, out var p))
        {
            // The light theme uses the darker shade so white text on accent fills keeps 4.5:1; the dark theme uses the lighter one.
            var fill = Hex(dark ? p.Dark : p.Light);
            res["SystemAccentColor"] = fill;
            res["SystemAccentColorLight1"] = res["SystemAccentColorLight2"] = res["SystemAccentColorLight3"] = Hex(p.Dark);
            res["SystemAccentColorDark1"] = res["SystemAccentColorDark2"] = res["SystemAccentColorDark3"] = Hex(p.Light);
            res["AccentFillColorDefaultBrush"] = new SolidColorBrush(fill);
            res["AccentFillColorSecondaryBrush"] = new SolidColorBrush(Hex(dark ? p.Dark : p.Light, 230));
            res["AccentFillColorTertiaryBrush"] = new SolidColorBrush(Hex(dark ? p.Dark : p.Light, 204));
            res["AccentTextFillColorPrimaryBrush"] = new SolidColorBrush(Hex(dark ? p.Dark : p.Light));
            res["AccentTextFillColorSecondaryBrush"] = new SolidColorBrush(Hex(dark ? p.Dark : p.Light));
            res["AccentTextFillColorTertiaryBrush"] = new SolidColorBrush(Hex(dark ? p.Dark : p.Light, 204));
        }
        res["ControlCornerRadius"] = ControlRadius;
        res["OverlayCornerRadius"] = CardRadius;
        DefineBrushes(a);
    }

    // ---- Identity and family brushes ----
    // Light, Dark and HighContrast branches of the application's theme dictionaries; elements read them with ThemeResource,
    // so each window gets the branch of its own theme. In high contrast the primary is Highlight / HighlightText, links are
    // Hotlight and the family glyphs are WindowText (SystemColorHighlightColor, SystemColorHotlightColor and the rest are
    // read from the system, then read again when Windows changes the contrast theme).
    private static void DefineBrushes(AppearanceSettings a)
    {
        var dictionaries = Application.Current.Resources.ThemeDictionaries;
        foreach (var (key, theme) in new[] { ("Light", DpTheme.Light), ("Dark", DpTheme.Dark), ("HighContrast", DpTheme.HighContrast) })
        {
            if (!dictionaries.TryGetValue(key, out var existing) || existing is not ResourceDictionary dictionary)
            {
                dictionary = new ResourceDictionary();
                dictionaries[key] = dictionary;
            }
            var map = Colours(a, theme);
            foreach (var (name, value) in map) dictionary[name] = new SolidColorBrush(Resolve(value));
            OverrideFrameworkAccent(dictionary, a, theme);
            // The framework's link template reads these three; they follow the identity link colour.
            var link = new SolidColorBrush(Resolve(map[DpPalette.IdentityLink]));
            var linkHover = new SolidColorBrush(Resolve(map[DpPalette.IdentityLinkHover]));
            dictionary["HyperlinkButtonForeground"] = link;
            dictionary["HyperlinkButtonForegroundPointerOver"] = linkHover;
            dictionary["HyperlinkButtonForegroundPressed"] = linkHover;
            dictionary["DpProBackgroundBrush"] = theme == DpTheme.HighContrast
                ? new SolidColorBrush(SystemColour("SystemColorHighlightColor"))
                : ProMark.Gradient();
            dictionary["DpProForegroundBrush"] = theme == DpTheme.HighContrast
                ? new SolidColorBrush(SystemColour("SystemColorHighlightTextColor"))
                : new SolidColorBrush(Microsoft.UI.Colors.White);
        }
    }

    // The framework's own Light and Dark theme dictionaries define the accent colours and brushes per theme, and a theme
    // dictionary is read before a plain application resource, so the chosen accent has to be set inside each theme's
    // dictionary too. Otherwise switches, selected tiles and the navigation indicator keep the Windows blue in dark mode.
    private static void OverrideFrameworkAccent(ResourceDictionary dictionary, AppearanceSettings a, DpTheme theme)
    {
        foreach (var k in AccentKeys) dictionary.Remove(k);
        if (theme == DpTheme.HighContrast || a.Accent == AccentChoice.Windows || !Palette.TryGetValue(a.Accent, out var p)) return;
        var dark = theme == DpTheme.Dark;
        var fill = Hex(dark ? p.Dark : p.Light);
        dictionary["SystemAccentColor"] = fill;
        dictionary["SystemAccentColorLight1"] = dictionary["SystemAccentColorLight2"] = dictionary["SystemAccentColorLight3"] = Hex(p.Dark);
        dictionary["SystemAccentColorDark1"] = dictionary["SystemAccentColorDark2"] = dictionary["SystemAccentColorDark3"] = Hex(p.Light);
        dictionary["AccentFillColorDefaultBrush"] = new SolidColorBrush(fill);
        dictionary["AccentFillColorSecondaryBrush"] = new SolidColorBrush(Hex(dark ? p.Dark : p.Light, 230));
        dictionary["AccentFillColorTertiaryBrush"] = new SolidColorBrush(Hex(dark ? p.Dark : p.Light, 204));
        dictionary["AccentTextFillColorPrimaryBrush"] = new SolidColorBrush(Hex(dark ? p.Dark : p.Light));
        dictionary["AccentTextFillColorSecondaryBrush"] = new SolidColorBrush(Hex(dark ? p.Dark : p.Light));
        dictionary["AccentTextFillColorTertiaryBrush"] = new SolidColorBrush(Hex(dark ? p.Dark : p.Light, 204));
    }

    private static IReadOnlyDictionary<string, string> Colours(AppearanceSettings a, DpTheme theme)
    {
        if (theme == DpTheme.HighContrast || a.Accent == AccentChoice.MidnightInk) return DpPalette.For(theme);
        if (Palette.TryGetValue(a.Accent, out var p)) return DpPalette.ForPreset(theme, "#" + p.Light, "#" + p.Dark);
        // The Windows accent: the shades the framework itself uses for accent fills (Dark1 in light, Light2 in dark).
        try
        {
            var ui = new UISettings();
            var light = ui.GetColorValue(UIColorType.AccentDark1);
            var darker = ui.GetColorValue(UIColorType.AccentLight2);
            return DpPalette.ForPreset(theme, $"#{light.R:X2}{light.G:X2}{light.B:X2}", $"#{darker.R:X2}{darker.G:X2}{darker.B:X2}");
        }
        catch { return DpPalette.For(theme); }
    }

    private static Windows.UI.Color Resolve(string value)
    {
        if (value.StartsWith(DpPalette.SysPrefix, StringComparison.Ordinal)) return SystemColour(value[DpPalette.SysPrefix.Length..]);
        var hex = value.TrimStart('#');
        return hex.Length == 8
            ? Windows.UI.Color.FromArgb(Convert.ToByte(hex[..2], 16), Convert.ToByte(hex[2..4], 16), Convert.ToByte(hex[4..6], 16), Convert.ToByte(hex[6..8], 16))
            : Hex(hex);
    }

    [DllImport("user32.dll")] private static extern uint GetSysColor(int index);

    // The Windows contrast theme's own colours (COLOR_HIGHLIGHT, COLOR_HIGHLIGHTTEXT, COLOR_HOTLIGHT, ...).
    internal static Windows.UI.Color SystemColour(string name)
    {
        var index = name switch
        {
            "SystemColorHighlightColor" => 13,
            "SystemColorHighlightTextColor" => 14,
            "SystemColorHotlightColor" => 26,
            "SystemColorButtonTextColor" => 18,
            "SystemColorWindowColor" => 5,
            "SystemColorButtonFaceColor" => 15,
            "SystemColorGrayTextColor" => 17,
            _ => 8, // SystemColorWindowTextColor
        };
        var c = GetSysColor(index);
        return Windows.UI.Color.FromArgb(255, (byte)(c & 0xFF), (byte)((c >> 8) & 0xFF), (byte)((c >> 16) & 0xFF));
    }
}
