using DeskPal.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media.Animation;
using Portal.Shell.Flyouts;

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
public sealed partial class QuickPanelWindow : LightDismissWindow
{
    private readonly TrayContext _ctx;
    private readonly TrayPanelHost _host;
    private readonly (ProgressRing Ring, TextBlock Count, TextBlock Name)[] _stats;
    private Storyboard? _editBarStoryboard;

    public QuickPanelWindow(TrayContext ctx)
    {
        _ctx = ctx;
        InitializeComponent();
        Appearance.Register(this, Root, Appearance.Role.Surface);
        Keys.Wire(Root, null, () => { if (_tiles.Values.FirstOrDefault() is { } first) Keys.Invoke(first); });
        Root.KeyDown += OnRootKeyDown;
        InitEditBar();
        _stats = [BuildStat(StretchStat, Loc.Get("Quick_Stat_Stretches")), BuildStat(EyeStat, Loc.Get("Quick_Stat_EyeBreaks")), BuildStat(WalkStat, Loc.Get("Quick_Stat_Walks"))];
        BuildWater();
        var controller = InitializeFlyout(Root);
        _host = new TrayPanelHost(this, Root, 320, controller);
        _host.EscapeIntercept = () => { if (!_edit) return false; SetEdit(false); return true; };
        _host.KeepOnFocusLoss = () => _edit;
        _host.CancelAnimations = CancelPanelAnimations;
        _settleTimer.Tick += (_, _) => { _settleTimer.Stop(); TickGuard.Run("quick-settle", _host.Relayout); };
        _host.Placed += p => TickGuard.Run("quick-bloop-place", () => BloopStage.Move(this, p));
        _host.Hidden += () => TickGuard.Run("quick-bloop-leave", () => BloopStage.Release(this));
        _host.Hidden += () => { _edit = false; UpdateEditButton(); };
        Closed += (_, _) => BloopStage.CloseAll();
        SoundButton.Visibility = SoundsSetting is null ? Visibility.Collapsed : Visibility.Visible;
        ToolTipService.SetToolTip(OpenLink, Loc.Get("Quick_OpenLink_Tip"));
        AutomationProperties.SetHelpText(OpenLink, Loc.Get("Quick_OpenLink_Tip"));
    }

    // Bloop sits in its own clear window beside the card (shared with the nudge card), so the card holds only text
    // and buttons.
    private static BloopBuddyWindow? Bloop => BloopStage.Window;

    // The interaction sounds switch lives in the shared settings; the toggle shows only when that setting exists.
    private static readonly System.Reflection.PropertyInfo? SoundsSetting =
        typeof(DeskPalSettings).GetProperty("InteractionSounds") is { PropertyType: var t } prop && t == typeof(bool) ? prop : null;

    private readonly Microsoft.UI.Xaml.DispatcherTimer _settleTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };

    public bool IsOpen => _host.IsOpen;

    public new bool JustDeactivated => _host.JustDeactivated;

    public TrayClickAction HandleTrayClick() => _host.HandleTrayClick();

    public void ShowPanel(TrayAnchor anchor)
    {
        Refresh();
        _host.Show(anchor);
        // Text scaling lands a moment after the first measure; re-measure once it has so the card fits its content.
        _settleTimer.Stop();
        _settleTimer.Start();
        (_tiles.Values.FirstOrDefault() as Control ?? OpenLink).Focus(FocusState.Programmatic);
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

    public void HidePanel() { _edit = false; _host.Hide(); }

    public void QuitPanel()
    {
        _edit = false;
        _settleTimer.Stop();
        _undoTimer.Stop();
        FlyoutWindowTeardown.CloseOpenPopups(Content?.XamlRoot);
        _host.Quit();
    }

    private void CancelPanelAnimations()
    {
        _settleTimer.Stop();
        _editBarStoryboard?.Stop();
        _editBarStoryboard = null;
        EditBar.Opacity = 1;
    }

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
        AutomationProperties.SetHelpText(SoundButton, name);
        ToolTipService.SetToolTip(SoundButton, Loc.Get(on ? "Home_SoundsOn" : "Home_SoundsOff"));
    }

    public void Refresh()
    {
        var tiles = _ctx.Hub.Settings.TrayTiles;
        _host.WidthDip = Math.Max(320, 32 + tiles.Columns * TileMinWidth + (tiles.Columns - 1) * 10) + 50 * Math.Max(0, Appearance.TextStep);
        var s = _ctx.Scheduler;
        var now = TimeProvider.System.GetLocalNow();
        _day = HomeInfo.Day(s, _ctx.Hub.Settings, now);
        StatusText.Text = HomeInfo.StatusLine(_day, now);
        ToolTipService.SetToolTip(StatusText, _day.MoreHolds > 0 ? HomeInfo.MoreHoldsTooltip(_day) : null);
        SubText.Text = HomeInfo.Greeting(DateTime.Now.Hour);
        ToolTipService.SetToolTip(SubText, SubText.Text);
        UpdateStatusAction();
        var goals = DailyGoals.For(_ctx.Hub.Settings);
        SetStat(_stats[0], s.StretchesToday, goals.Stretches);
        SetStat(_stats[1], s.EyeBreaksToday, goals.EyeBreaks);
        SetStat(_stats[2], s.WalksToday, goals.Walks);
        var waterOn = _ctx.Hub.Settings.Water != WaterMode.Off;
        WaterStat.Visibility = waterOn ? Visibility.Visible : Visibility.Collapsed;
        WaterColumn.Width = waterOn ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        if (waterOn) ShowWater(s.WaterMlToday);
        RefreshTiles();
        UpdateSound();
        _host.Relayout();
    }

    private static (ProgressRing, TextBlock, TextBlock) BuildStat(StackPanel host, string name)
    {
        var ring = new ProgressRing { Width = 46, Height = 46, IsIndeterminate = false, Minimum = 0, Maximum = 1, Value = 0, IsActive = true,
            Style = (Style)Application.Current.Resources["ProgressRingTrackStyle"] };
        var count = new TextBlock { FontSize = 12, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        Typography.SetNumeralAlignment(count, FontNumeralAlignment.Tabular);
        var label = new TextBlock
        {
            Text = name,
            FontSize = 12,
            Style = DpStyles.Secondary,
            HorizontalAlignment = HorizontalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
        };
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
        AutomationProperties.SetHelpText(_waterButton, Loc.Format("Quick_WaterAdd_Tip", WaterTracking.GlassMl));
        WaterStat.Children.Insert(0, _waterButton);
        _waterUndo = new HyperlinkButton { Style = DpStyles.Link, Content = Loc.Get("Quick_WaterUndo"), Padding = new Thickness(0), FontSize = 12, Visibility = Visibility.Collapsed, HorizontalAlignment = HorizontalAlignment.Center };
        ToolTipService.SetToolTip(_waterUndo, Loc.Get("Quick_WaterUndo_Tip"));
        AutomationProperties.SetName(_waterUndo, Loc.Get("Quick_WaterUndo"));
        AutomationProperties.SetHelpText(_waterUndo, Loc.Get("Quick_WaterUndo_Tip"));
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

    private void OnOpen(object sender, RoutedEventArgs e) => TickGuard.Run("quick-open", () =>
    {
        HidePanel();
        _ctx.OpenMain(null);
    });

    private DayState _day = DayState.Evaluate(new DayInput(null, [], false, true, true, null, 0, 0, 0));

    // The one action that fixes what the status line says: Resume, End focus, Open settings or Change hours.
    private void UpdateStatusAction()
    {
        string? tag = null;
        string? label = null;
        var tip = "";
        switch (_day.PrimaryAction)
        {
            case DayAction.Resume:
                (tag, label, tip) = ("resume", Loc.Get("Common_Resume"), Loc.Get("Quick_Tile_Pause_Tip"));
                break;
            case DayAction.EndFocus:
                (tag, label, tip) = ("endfocus", Loc.Get("Today_EndFocus"), Loc.Get("Today_EndFocus_Tip"));
                break;
            case DayAction.OpenSettings:
                (tag, label, tip) = ("settings", Loc.Get("Home_OpenSettings.Content"), Loc.Get("Home_OpenSettingsTip"));
                break;
            case DayAction.ChangeHours:
                (tag, label, tip) = ("hours", Loc.Get("Day_Action_ChangeHours"), Loc.Get("Home_OpenSettingsTip"));
                break;
        }
        StatusActionLink.Tag = tag;
        if (tag is null) { StatusActionLink.Visibility = Visibility.Collapsed; return; }
        StatusActionLink.Content = label;
        Tip(StatusActionLink, label!, tip);
        StatusActionLink.Visibility = Visibility.Visible;
    }

    private void OnStatusAction(object sender, RoutedEventArgs e) => TickGuard.Run("quick-status-action", () =>
    {
        switch (StatusActionLink.Tag as string)
        {
            case "resume":
                _ctx.Scheduler.Execute(new ResumeCommand());
                Refresh();
                break;
            case "endfocus":
                _ctx.Scheduler.Execute(new FocusOffCommand());
                Refresh();
                break;
            case "settings":
                HidePanel();
                _ctx.OpenMain("settings");
                break;
            case "hours":
                HidePanel();
                _ctx.OpenMain("settings#" + Loc.Get("Settings_Section_WorkingHours"));
                break;
        }
    });

    // ---- Tiles ----

    private const int TileMinWidth = 104;
    private const int TileGap = 10;

    private readonly Dictionary<string, Button> _tiles = [];
    private readonly Dictionary<string, TextBlock> _tileLabels = [];
    private readonly Dictionary<string, FontIcon> _tileIcons = [];
    private string _tileSignature = "";
    private bool _edit;
    private string? _selected;

    private TrayTileSettings Tiles => _ctx.Hub.Settings.TrayTiles;

    private bool TileAvailable(string id) => id switch
    {
        TrayTileSettings.Water => _ctx.Hub.Settings.Water != WaterMode.Off,
        // Pause has nothing to pause when every reminder is off or it is outside working hours.
        TrayTileSettings.Pause => _day.PauseResume.Visible,
        _ => true,
    };

    private string TileLabel(string id, bool paused) => id switch
    {
        TrayTileSettings.Stretch => Loc.Get("Quick_Tile_Stretch"),
        TrayTileSettings.Eye => Loc.Get("Quick_Tile_Eye"),
        TrayTileSettings.Pause => Loc.Get(paused ? _day.PauseResume.LabelKey ?? "Common_Resume" : "Common_Pause30"),
        _ => Loc.Get("Quick_Tile_Water"),
    };

    private static string TileTip(string id) => id switch
    {
        TrayTileSettings.Stretch => Loc.Get("Quick_Tile_Stretch_Tip"),
        TrayTileSettings.Eye => Loc.Get("Quick_Tile_Eye_Tip"),
        TrayTileSettings.Pause => Loc.Get("Quick_Tile_Pause_Tip"),
        _ => Loc.Get("Quick_Tile_Water_Tip"),
    };

    private static string TileGlyph(string id, bool paused) => id switch
    {
        TrayTileSettings.Stretch => "\uE945",
        TrayTileSettings.Eye => "\uE7B3",
        TrayTileSettings.Pause => paused ? "\uE768" : "\uE769",
        _ => "\uE710",
    };

    private void InitEditBar()
    {
        EarlierLabel.Text = Loc.Get("Quick_Edit_Earlier");
        LaterLabel.Text = Loc.Get("Quick_Edit_Later");
        EarlierIcon.Glyph = Loc.IsRightToLeft ? "\uE76C" : "\uE76B";
        LaterIcon.Glyph = Loc.IsRightToLeft ? "\uE76B" : "\uE76C";
        ColumnsLabel.Text = Loc.Get("Quick_Edit_Columns");
        RowsLabel.Text = Loc.Get("Quick_Edit_Rows");
        Tip(EarlierButton, Loc.Get("Quick_Edit_Earlier"), Loc.Get("Quick_Edit_Earlier_Tip"));
        AutomationProperties.SetAcceleratorKey(EarlierButton, "Ctrl+Left");
        Tip(LaterButton, Loc.Get("Quick_Edit_Later"), Loc.Get("Quick_Edit_Later_Tip"));
        AutomationProperties.SetAcceleratorKey(LaterButton, "Ctrl+Right");
        var fewerCols = Loc.Get("Quick_Edit_Fewer") + " " + Loc.Get("Quick_Edit_Columns");
        var moreCols = Loc.Get("Quick_Edit_More") + " " + Loc.Get("Quick_Edit_Columns");
        var fewerRows = Loc.Get("Quick_Edit_Fewer") + " " + Loc.Get("Quick_Edit_Rows");
        var moreRows = Loc.Get("Quick_Edit_More") + " " + Loc.Get("Quick_Edit_Rows");
        Tip(ColumnsFewer, fewerCols, fewerCols);
        Tip(ColumnsMore, moreCols, moreCols);
        Tip(RowsFewer, fewerRows, fewerRows);
        Tip(RowsMore, moreRows, moreRows);
        UpdateEditButton();
    }

    // Tooltip carries the explanation; the automation name and help text mirror it for screen readers.
    private static void Tip(DependencyObject target, string name, string help)
    {
        ToolTipService.SetToolTip(target, help);
        AutomationProperties.SetName(target, name);
        AutomationProperties.SetHelpText(target, help);
    }

    private void UpdateEditButton()
    {
        EditButton.Content = Loc.Get(_edit ? "Quick_EditDone" : "Quick_EditTiles");
        Tip(EditButton, Loc.Get(_edit ? "Quick_EditDone" : "Quick_EditTiles"), Loc.Get(_edit ? "Quick_EditDone_Tip" : "Quick_EditTiles_Tip"));
    }

    private void RefreshTiles()
    {
        var paused = _day.Resume.Visible || _day.EndFocus.Visible;
        var list = Tiles.Visible(TileAvailable, _edit);
        if (_selected is not null && !list.Contains(_selected)) _selected = null;
        if (_edit && _selected is null && list.Count > 0) _selected = list[0];
        var sig = $"{string.Join(',', list)}|{string.Join(',', Tiles.Hidden)}|{Tiles.Columns}|{Tiles.Rows}|{_edit}|{_selected}|{paused}|{_day.PauseResume.LabelKey}|{_day.StretchNow.Enabled}";
        if (sig != _tileSignature)
        {
            _tileSignature = sig;
            BuildTiles(list, paused);
        }
        UpdateEditBar(list);
    }

    private void BuildTiles(List<string> list, bool paused)
    {
        var hadFocus = _tiles.Values.FirstOrDefault(b => b.FocusState != FocusState.Unfocused) is { } f
            ? _tiles.First(kv => kv.Value == f).Key : null;
        TileGrid.Children.Clear();
        TileGrid.ColumnDefinitions.Clear();
        TileGrid.RowDefinitions.Clear();
        _tiles.Clear();
        _tileLabels.Clear();
        _tileIcons.Clear();
        var cols = Tiles.Columns;
        for (var c = 0; c < cols; c++) TileGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var rows = TrayTileSettings.RowsFor(list.Count, cols);
        var tileHeight = 98 + 8 * Math.Max(0, Appearance.TextStep);
        for (var r = 0; r < rows; r++) TileGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(tileHeight) });
        for (var i = 0; i < list.Count; i++)
        {
            var id = list[i];
            var hidden = Tiles.IsHidden(id);
            var icon = new FontIcon { Glyph = TileGlyph(id, paused), FontSize = 22, HorizontalAlignment = HorizontalAlignment.Center };
            if (hidden) icon.Style = DpStyles.SecondaryIcon;
            AutomationProperties.SetAccessibilityView(icon, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
            var label = new TextBlock { Text = TileLabel(id, paused), FontSize = 13, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap, MaxLines = 2, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            if (hidden) label.Style = DpStyles.Secondary;
            var selected = _edit && id == _selected;
            var tileStyleKey = selected ? "QuickTileSelectedStyle" : hidden ? "QuickTileHiddenStyle" : "QuickTileStyle";
            var tile = new Button
            {
                Content = new StackPanel { Spacing = 8, VerticalAlignment = VerticalAlignment.Center, Children = { icon, label } },
                Style = (Style)Application.Current.Resources[tileStyleKey],
                HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                Padding = new Thickness(10, 12, 10, 12),
                BorderThickness = new Thickness(selected ? 2 : 1),
                Tag = id,
                IsEnabled = id is not (TrayTileSettings.Stretch or TrayTileSettings.Eye) || _day.StretchNow.Enabled,
            };
            var name = TileLabel(id, paused);
            if (!tile.IsEnabled)
            {
                var why = Loc.Get(_day.StretchNow.DisabledReasonKey ?? DayState.BreakShowingReason);
                ToolTipService.SetToolTip(tile, why);
                AutomationProperties.SetHelpText(tile, why);
            }
            else if (i == 0 && !_edit) Keys.Annotate(tile, TileTip(id), "Enter");
            else
            {
                ToolTipService.SetToolTip(tile, TileTip(id));
                AutomationProperties.SetHelpText(tile, TileTip(id));
            }
            AutomationProperties.SetName(tile, hidden ? Loc.Format("Quick_Tile_HiddenAccessible", name) : selected ? Loc.Format("Quick_Tile_SelectedAccessible", name) : name);
            tile.Click += OnTileClick;
            Grid.SetColumn(tile, i % cols);
            Grid.SetRow(tile, i / cols);
            TileGrid.Children.Add(tile);
            _tiles[id] = tile;
            _tileLabels[id] = label;
            _tileIcons[id] = icon;
        }
        // The window shows whole rows only; a taller grid scrolls between them.
        var shown = Tiles.VisibleRows(list.Count);
        TileScroll.Height = shown * tileHeight + Math.Max(0, shown - 1) * TileGap;
        TileScroll.VerticalScrollBarVisibility = rows > shown ? ScrollBarVisibility.Visible : ScrollBarVisibility.Auto;
        if (hadFocus is not null && _tiles.TryGetValue(hadFocus, out var again)) again.Focus(FocusState.Programmatic);
    }

    private void UpdateEditBar(List<string> list)
    {
        var on = _edit;
        EditBar.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        if (!on) return;
        var sel = _selected;
        var hidden = sel is not null && Tiles.IsHidden(sel);
        HideShowLabel.Text = Loc.Get(hidden ? "Quick_Edit_Show" : "Quick_Edit_Hide");
        HideShowIcon.Glyph = hidden ? "\uE7B3" : "\uED1A";
        Tip(HideShowButton, Loc.Get(hidden ? "Quick_Edit_Show" : "Quick_Edit_Hide"), Loc.Get(hidden ? "Quick_Edit_Show_Tip" : "Quick_Edit_Hide_Tip"));
        var at = sel is null ? -1 : list.IndexOf(sel);
        EarlierButton.IsEnabled = at > 0;
        LaterButton.IsEnabled = at >= 0 && at < list.Count - 1;
        HideShowButton.IsEnabled = sel is not null;
        ColumnsValue.Text = Tiles.Columns.ToString();
        RowsValue.Text = Tiles.Rows.ToString();
        ColumnsFewer.IsEnabled = Tiles.Columns > TrayTileSettings.ColumnsMin;
        ColumnsMore.IsEnabled = Tiles.Columns < TrayTileSettings.ColumnsMax;
        RowsFewer.IsEnabled = Tiles.Rows > TrayTileSettings.RowsMin;
        RowsMore.IsEnabled = Tiles.Rows < TrayTileSettings.RowsMax;
        var stackSteppers = _host.WidthDip < 380;
        EditSizeGrid.ColumnDefinitions[1].Width = stackSteppers ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
        Grid.SetRow(RowsStepper, stackSteppers ? 1 : 0);
        Grid.SetColumn(RowsStepper, stackSteppers ? 0 : 1);
    }

    private void SaveTiles()
    {
        _ctx.Hub.Commit(false);
        Refresh();
    }

    private void SetEdit(bool on)
    {
        if (_edit == on) return;
        _edit = on;
        if (!on) _selected = null;
        UpdateEditButton();
        Refresh();
        FadeIn(EditBar);
        if (!on) (_tiles.Values.FirstOrDefault() as Control ?? OpenLink).Focus(FocusState.Programmatic);
        _host.Relayout();
    }

    // A short fade for the edit bar; instant when animations are off or reduced to nothing.
    private void FadeIn(UIElement e)
    {
        _editBarStoryboard?.Stop();
        _editBarStoryboard = null;
        if (e.Visibility != Visibility.Visible) { e.Opacity = 1; return; }
        _editBarStoryboard = Motion.Fade(e, 0, 1, 160, isOpen: true);
    }

    private void OnEditToggle(object sender, RoutedEventArgs e) => TickGuard.Run("quick-edit", () => SetEdit(!_edit));

    private void OnTilesRightTapped(object sender, RightTappedRoutedEventArgs e) => TickGuard.Run("quick-edit-rt", () =>
    {
        if (!_edit) { e.Handled = true; SetEdit(true); }
    });

    private void OnTileClick(object sender, RoutedEventArgs e) => TickGuard.Run("quick-tile", () =>
    {
        if (sender is not Button { Tag: string id }) return;
        if (_edit) { _selected = id; Refresh(); return; }
        switch (id)
        {
            case TrayTileSettings.Stretch:
                HidePanel();
                _ctx.Scheduler.Execute(new TestNudgeCommand());
                break;
            case TrayTileSettings.Eye:
                HidePanel();
                _ctx.ShowEyeCue();
                break;
            case TrayTileSettings.Pause:
                HidePanel();
                _ctx.Scheduler.Execute(_day.Resume.Visible ? new ResumeCommand() : _day.EndFocus.Visible ? new FocusOffCommand() : new PauseCommand(Minutes: 30));
                break;
            default:
                OnWaterAdd(sender, e);
                break;
        }
    });

    private void OnToggleTile(object sender, RoutedEventArgs e) => TickGuard.Run("quick-tile-toggle", () =>
    {
        if (_selected is { } id && Tiles.SetHidden(id, !Tiles.IsHidden(id))) SaveTiles();
    });

    private void OnMoveEarlier(object sender, RoutedEventArgs e) => TickGuard.Run("quick-tile-earlier", () => MoveSelected(-1));

    private void OnMoveLater(object sender, RoutedEventArgs e) => TickGuard.Run("quick-tile-later", () => MoveSelected(1));

    private void MoveSelected(int delta)
    {
        if (_selected is { } id && Tiles.Move(id, delta, Tiles.Visible(TileAvailable, true))) { SaveTiles(); FocusTile(id); }
    }

    private void FocusTile(string id)
    {
        if (_tiles.TryGetValue(id, out var b)) b.Focus(FocusState.Programmatic);
    }

    private void Resize(int columns, int rows)
    {
        if (!Tiles.Resize(columns, rows)) return;
        SaveTiles();
        _host.Relayout();
    }

    private void OnColumnsFewer(object sender, RoutedEventArgs e) => TickGuard.Run("quick-cols-", () => Resize(Tiles.Columns - 1, Tiles.Rows));

    private void OnColumnsMore(object sender, RoutedEventArgs e) => TickGuard.Run("quick-cols+", () => Resize(Tiles.Columns + 1, Tiles.Rows));

    private void OnRowsFewer(object sender, RoutedEventArgs e) => TickGuard.Run("quick-rows-", () => Resize(Tiles.Columns, Tiles.Rows - 1));

    private void OnRowsMore(object sender, RoutedEventArgs e) => TickGuard.Run("quick-rows+", () => Resize(Tiles.Columns, Tiles.Rows + 1));

    // Ctrl+arrows reorder the focused tile in edit mode; plain arrows are left to the focus navigation.
    private void OnRootKeyDown(object sender, KeyRoutedEventArgs e) => TickGuard.Run("quick-keys", () =>
    {
        if (!_edit || e.OriginalSource is not Button { Tag: string id }) return;
        if (!Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(Windows.System.VirtualKey.Control).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down)) return;
        var delta = e.Key switch
        {
            Windows.System.VirtualKey.Left or Windows.System.VirtualKey.Up => -1,
            Windows.System.VirtualKey.Right or Windows.System.VirtualKey.Down => 1,
            _ => 0,
        };
        if (delta == 0) return;
        e.Handled = true;
        _selected = id;
        MoveSelected(delta);
    });
}