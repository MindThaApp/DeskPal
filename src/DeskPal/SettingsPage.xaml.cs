using DeskPal.Core;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace DeskPal;

// Host it anywhere: new SettingsPage(hub). It refreshes itself when the hub reports a change from elsewhere (for example the tray menu).
public sealed partial class SettingsPage : Page
{
    private static readonly DayOfWeek[] Week =
        [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday];

    private readonly SettingsHub _hub;
    private readonly DeskPalSettings _s;
    private readonly List<Action> _syncs = [];
    private readonly List<(Grid Grid, FrameworkElement Right, bool AlignToggle)> _cardGrids = [];
    private readonly List<ComboBox> _combos = [];
    private readonly List<(RadioButtons Radios, int Columns)> _choiceGroups = [];
    private readonly List<StackPanel> _horizontalWrapPanels = [];
    private readonly List<(Grid Grid, List<ToggleButton> Buttons)> _dayGrids = [];
    private bool _loading;
    private string? _pendingSection;
    private readonly Func<nint>? _windowHandle;

    public SettingsPage(SettingsHub hub, Func<nint>? windowHandle = null)
    {
        _hub = hub;
        _windowHandle = windowHandle;
        _s = hub.Settings;
        InitializeComponent();
        Build();
        BuildSections();
        _syncs.Add(RefreshRevertBar);
        RevertButton.Click += (_, _) => TickGuard.Run("settings-revert", OnRevertClicked);
        NoticeBar.ConfigureCopyDetailsButton(RevertCopyButton, "SettingsRevertCopyDetailsButton",
            () => ErrorDetails.Format(Loc.Get("Settings_Title"), Loc.Get("Settings_Revert_Failed"), _revertError, CrashReporting.ReleaseText),
            "settings-revert-copy");
        UndoToastButton.Click += (_, _) => TickGuard.Run("settings-undo-removal", UndoLatestRemoval);
        NoticeBar.ConfigureCopyDetailsButton(UndoToastCopyButton, "SettingsUndoToastCopyDetailsButton",
            () => ErrorDetails.Format(Loc.Get("Settings_Section_Portal"), _toastNote ?? "", _toastNoteDetail, CrashReporting.ReleaseText),
            "settings-remove-copy");
        var undo = new Microsoft.UI.Xaml.Input.KeyboardAccelerator { Key = Windows.System.VirtualKey.Z, Modifiers = Windows.System.VirtualKeyModifiers.Control };
        undo.Invoked += (_, e) => { if (_hub.Removals.Latest is null) return; e.Handled = true; TickGuard.Run("settings-undo-removal", UndoLatestRemoval); };
        KeyboardAccelerators.Add(undo);
        Loaded += (_, _) =>
        {
            BeginVisit();
            _hub.Changed -= Sync;
            _hub.Changed += Sync;
            Appearance.Applied -= RestyleCards;
            Appearance.Applied += RestyleCards;
            Sync();
            RestyleCards();
            UpdateResponsiveLayout();
            if (_pendingSection is { } sec)
            {
                _pendingSection = null;
                ScrollToSection(sec);
            }
        };
        Unloaded += (_, _) =>
        {
            _hub.Changed -= Sync;
            Appearance.Applied -= RestyleCards;
            EndVisit();
        };
    }

    // ---- one visit to Settings: the Revert bar and the Undo toast ----

    private SettingsSession? _session;
    private bool _exiting;
    private bool _visiting;
    private readonly Microsoft.UI.Xaml.DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private string? _toastNote;
    private string? _toastNoteDetail;
    private DateTimeOffset _toastNoteUntil;
    private bool _revertFailed;
    private string? _revertError;

    // Opens the visit: the Revert baseline (kept on disk too, so Revert still works after a restart), the Revert bar and the toast.
    private void BeginVisit()
    {
        _exiting = false;
        _visiting = true;
        BeginSession();
        _revertFailed = false;
        _revertError = null;
        _hub.Removals.Changed -= OnRemovalsChanged;
        _hub.Removals.Changed += OnRemovalsChanged;
        _toastTimer.Tick -= OnToastTick;
        _toastTimer.Tick += OnToastTick;
        RefreshRevertBar();
        RefreshToast();
    }

    // A settings file from a newer Desk Pal is never written: no baseline file is written either. While the file cannot be read the
    // live settings are defaults, and Revert must not lead back to those: the baseline is taken once the file is open.
    private void BeginSession()
    {
        if (!_visiting || _session?.IsActive == true || _hub.File.IsNewerVersion || _hub.File.IsUnreadable) return;
        _session ??= new SettingsSession(_s, Path.Combine(AppData.Dir, SettingsSession.FileName));
        _session.Begin();
    }

    // Leaving Settings (Back, another room, a panel): removals still waiting are committed now, and the changes stay.
    private void EndVisit()
    {
        _hub.Removals.Changed -= OnRemovalsChanged;
        _toastTimer.Tick -= OnToastTick;
        _toastTimer.Stop();
        _visiting = false;
        if (_exiting) return;
        _hub.Removals.Flush();
        _session?.End();
        _toastNote = null;
        UndoToast.Visibility = Visibility.Collapsed;
    }

    // Desk Pal is closing: removals still waiting are dropped, not committed (the items are still in the settings file), and the
    // Revert baseline stays on disk for the next visit.
    public void Exiting()
    {
        _exiting = true;
        _toastTimer.Stop();
        _hub.Removals.Abandon();
    }

    // The capture run's "Remove" click: the same call the row's Remove button makes, on the first allowed app.
    internal bool DebugRemoveFirstApp()
    {
        ScrollToSection(Loc.Get("Settings_Section_Portal"));
        var first = _hub.AllowedApps().FirstOrDefault();
        return first is not null && _hub.Removals.Remove(first, DateTimeOffset.Now) is not null;
    }

    private void RefreshRevertBar()
    {
        var state = SettingsRevertState.Evaluate(new SettingsRevertInput(
            SessionActive: _session?.IsActive == true,
            Changed: _session?.IsChanged == true,
            Resumed: _session?.Resumed == true,
            NewerFile: _hub.File.IsNewerVersion,
            SaveBlocked: _hub.SaveBlocked,
            CrashReportsStayOff: _session?.CrashReportsStayOff == true));
        RevertLine.Text = _revertFailed && state.RevertEnabled ? Loc.Get("Settings_Revert_Failed") : Loc.Get(state.StatusKey);
        RevertLabel.Text = Loc.Get(SettingsRevertState.ButtonKey);
        var showRevertCopy = _revertFailed && state.RevertEnabled;
        RevertCopyButton.Visibility = showRevertCopy ? Visibility.Visible : Visibility.Collapsed;
        RevertButton.Visibility = state.RevertVisible ? Visibility.Visible : Visibility.Collapsed;
        RevertButton.IsEnabled = state.RevertEnabled;
        RevertButton.Style = state.RevertIsPrimary ? DpStyles.Primary : null;
        var tip = Loc.Get(state.RevertTipKey);
        ToolTipService.SetToolTip(RevertButton, tip);
        AutomationProperties.SetName(RevertButton, Loc.Get(SettingsRevertState.ButtonKey));
        AutomationProperties.SetHelpText(RevertButton, tip);
        Appearance.TrackSecondary(RevertLine);
    }

    private void OnRevertClicked()
    {
        if (_session is null) return;
        var outcome = _session.Revert(() => _hub.Commit(true), out var error, () => _hub.LastSaveSucceeded);
        _revertFailed = outcome != ImportOutcome.Applied;
        _revertError = error is not null ? $"{error.GetType().Name}: {error.Message}" : _revertFailed ? outcome.ToString() : null;
        RefreshRevertBar();
    }

    private void OnRemovalsChanged() => DispatcherQueue.TryEnqueue(() => TickGuard.Run("settings-removals", () =>
    {
        Sync();
        RefreshToast();
    }));

    private void OnToastTick(object? sender, object e) => TickGuard.Run("settings-toast", () =>
    {
        foreach (var (removal, outcome) in _hub.Removals.Tick(DateTimeOffset.Now))
        {
            if (outcome is RemoveUndoOutcome.KeptNotSaved or RemoveUndoOutcome.KeptChanged)
            {
                _toastNote = Loc.Format("Remove_Toast_NotSaved", DeskPal.Core.Integration.CallerInfo.DisplayNameFor(removal.Key));
                _toastNoteDetail = $"{outcome}: {AppData.SettingsPath}";
                _toastNoteUntil = DateTimeOffset.Now.AddSeconds(6);
            }
        }
        RefreshToast();
    });

    // One line for the newest pending removal and Undo; "and N more" when several wait. Runs out by itself (the model commits).
    private void RefreshToast()
    {
        var pending = _hub.Removals.Pending;
        if (_toastNote is not null && DateTimeOffset.Now >= _toastNoteUntil)
        {
            _toastNote = null;
            _toastNoteDetail = null;
        }
        var state = RemoveToastState.Evaluate(pending.Count);
        if (state.Kind == RemoveToastKind.None && _toastNote is null)
        {
            UndoToast.Visibility = Visibility.Collapsed;
            UndoToastCopyButton.Visibility = Visibility.Collapsed;
            _toastTimer.Stop();
            return;
        }
        if (state.Kind != RemoveToastKind.None && pending[^1] is { } latest)
        {
            var name = DeskPal.Core.Integration.CallerInfo.DisplayNameFor(latest.Key);
            UndoToastText.Text = state.Kind == RemoveToastKind.Pending ? Loc.Format(state.StatusKey, name) : Loc.Format(state.StatusKey, name, state.Count - 1);
            UndoToastButton.Content = Loc.Get("Remove_Undo");
            UndoToastButton.Visibility = Visibility.Visible;
            UndoToastCopyButton.Visibility = Visibility.Collapsed;
            ToolTipService.SetToolTip(UndoToastButton, Loc.Get("Remove_Undo_Tip"));
            AutomationProperties.SetName(UndoToastButton, Loc.Get("Remove_Undo"));
            AutomationProperties.SetHelpText(UndoToastButton, Loc.Get("Remove_Undo_Tip"));
            Keys.Annotate(UndoToastButton, Loc.Get("Remove_Undo_Tip"), "Ctrl+Z");
        }
        else
        {
            UndoToastText.Text = _toastNote ?? "";
            UndoToastButton.Visibility = Visibility.Collapsed;
            UndoToastCopyButton.Visibility = Visibility.Visible;
        }
        AutomationProperties.SetName(UndoToast, UndoToastText.Text);
        UndoToast.Visibility = Visibility.Visible;
        if (!_toastTimer.IsEnabled) _toastTimer.Start();
    }

    private void UndoLatestRemoval()
    {
        if (_hub.Removals.Undo() == RemoveUndoOutcome.Restored) { Sync(); RefreshToast(); }
    }

    private void Sync()
    {
        BeginSession();
        _loading = true;
        try { foreach (var s in _syncs) s(); }
        finally { _loading = false; }
    }

    private void Build()
    {
        var title = new TextBlock { Text = Loc.Get("Settings_Title"), Style = (Style)Application.Current.Resources["TitleTextBlockStyle"], TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetHeadingLevel(title, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level1);
        Root.Children.Add(title);
        AddSaveBlockedBanner();
        Root.Children.Add(Header(Loc.Get("Settings_Section_Reminders")));

        AddReminder(Loc.Get("Settings_Movement_Name"), Loc.Get("Settings_Movement_What"),
            Loc.Get("Settings_Movement_Reason"),
            () => _s.MovementEnabled, b => _s.MovementEnabled = b,
            DeskPalSettings.MovementChoices, v => Loc.Format("Settings_Minutes", v), DeskPalSettings.RecommendedMovementMinutes,
            () => _s.MovementMinutes, v => _s.StretchMinutes = v,
            () => _s.MovementEnabled && _s.MovementMinutes == DeskPalSettings.RecommendedMovementMinutes,
            custom: true);

        AddReminder(Loc.Get("Settings_Eyes_Name"), Loc.Get("Settings_Eyes_What"),
            Loc.Get("Settings_Eyes_Reason"),
            () => _s.EyesEnabled, b => _s.EyesEnabled = b,
            DeskPalSettings.EyesChoices, v => Loc.Format("Settings_Minutes", v), DeskPalSettings.RecommendedEyesMinutes,
            () => _s.EyesMinutes, v => _s.EyesMinutes = v,
            () => _s.EyesEnabled && _s.EyesMinutes == DeskPalSettings.RecommendedEyesMinutes);

        AddReminder(Loc.Get("Settings_Water_Name"), Loc.Get("Settings_Water_What"),
            Loc.Get("Settings_Water_Reason"),
            () => _s.Water != WaterMode.Off, b => _s.Water = b ? WaterMode.WithBreaks : WaterMode.Off,
            [0, 1], v => Loc.Get(v == 0 ? "Settings_WaterWithBreaks" : "Settings_WaterHourly"), 0,
            () => _s.Water == WaterMode.Hourly ? 1 : 0, v => _s.Water = v == 1 ? WaterMode.Hourly : WaterMode.WithBreaks,
            () => _s.Water == WaterMode.WithBreaks);
        AddWaterGoal();

        AddReminder(Loc.Get("Settings_Walk_Name"), Loc.Get("Settings_Walk_What"),
            Loc.Get("Settings_Walk_Reason"),
            () => _s.WalkAfterStretches > 0, b => _s.WalkAfterStretches = b ? DeskPalSettings.RecommendedWalkAfter : 0,
            DeskPalSettings.WalkChoices, v => Loc.Format("Settings_AfterStretches", v), DeskPalSettings.RecommendedWalkAfter,
            () => _s.WalkAfterStretches == 0 ? DeskPalSettings.RecommendedWalkAfter : _s.WalkAfterStretches, v => _s.WalkAfterStretches = v,
            () => _s.WalkAfterStretches == DeskPalSettings.RecommendedWalkAfter);

        AddReminder(Loc.Get("Settings_SitStand_Name"), Loc.Get("Settings_SitStand_What"),
            Loc.Get("Settings_SitStand_Reason"),
            () => _s.SitStandEnabled, b => _s.SitStandEnabled = b,
            DeskPalSettings.SitStandChoices, v => Loc.Format("Settings_EveryMinutes", v), DeskPalSettings.RecommendedSitStandMinutes,
            () => _s.SitStandMinutes, v => _s.SitStandMinutes = v,
            () => !_s.SitStandEnabled && _s.SitStandMinutes == DeskPalSettings.RecommendedSitStandMinutes,
            recommendedLabel: Loc.Get("Settings_OffByDefault"));

        var resetAll = new Button { Content = new TextBlock { Text = Loc.Get("Settings_ResetAll"), TextWrapping = TextWrapping.Wrap }, Margin = new Thickness(0, 4, 0, 0) };
        AutomationProperties.SetName(resetAll, Loc.Get("Settings_ResetAllAccessible"));
        ToolTipService.SetToolTip(resetAll, Loc.Get("Settings_ResetAllTip"));
        AutomationProperties.SetHelpText(resetAll, Loc.Get("Settings_ResetAllTip"));
        resetAll.Click += (_, _) =>
        {
            _s.ResetRemindersToRecommended();
            _hub.Commit(true, DeskPalSettings.ReminderSettings);
        };
        Root.Children.Add(resetAll);

        Root.Children.Add(Header(Loc.Get("Settings_Section_WorkingHours")));
        AddWorkingHours();

        Root.Children.Add(Header(Loc.Get("Settings_Section_Appearance")));
        AddAppearance();
        AddNudgeStyle();
        var hideChoices = DeskPalSettings.HideNudgeChoices;
        AddChoice(Loc.Get("Settings_HideAfter"), Loc.Get("Settings_HideAfterSub"),
            hideChoices.Select(v => Loc.Format("Settings_Seconds", v) + (v == DeskPalSettings.RecommendedHideNudgeSeconds ? Loc.Get("Settings_RecommendedTag") : "")).ToArray(),
            () => Math.Max(0, Array.IndexOf(hideChoices, _s.HideNudgeSeconds)),
            i => { _s.HideNudgeSeconds = hideChoices[i]; _hub.Commit(false); });
        AddChoice(Loc.Get("Settings_AvatarStyle"), Loc.Get("Settings_AvatarStyleSub"), [Loc.Get("Bloop_Style_Flat"), Loc.Get("Bloop_Style_Soft3d"), Loc.Get("Bloop_Style_3d")],
            () => _s.AvatarStyle == "3d" ? 2 : _s.AvatarStyle == "soft3d" ? 1 : 0,
            i => { _s.AvatarStyle = i == 2 ? "3d" : i == 1 ? "soft3d" : "flat"; _hub.Commit(false); });
        AddSwitch(Loc.Get("Settings_AnimateTray"), Loc.Get("Settings_AnimateTraySub"),
            () => _s.AnimateTray, b => { _s.AnimateTray = b; _hub.Commit(false); });
        AddSwitch(Loc.Get("Settings_BloopSounds"), Loc.Get("Settings_BloopSoundsSub"),
            () => _hub.InteractionSounds, b => _hub.InteractionSounds = b);

        Root.Children.Add(Header(Loc.Get("Settings_Section_Language")));
        AddLanguage();

        Root.Children.Add(Header(Loc.Get("Settings_Section_Portal")));
        var shareEventsToggle = AddSwitch(Loc.Get("Settings_ShareEvents"), Loc.Get("Settings_ShareEventsSub"),
            () => _s.ShareEventsWithAutomationPortal, b => { _s.ShareEventsWithAutomationPortal = b; _hub.Commit(false); });
        var allowControlToggle = AddSwitch(Loc.Get("Settings_AllowControl"), Loc.Get("Settings_AllowControlSub"),
            () => _s.AllowExternalControl, b => { _s.AllowExternalControl = b; _hub.Commit(false); });
        AddAutomationPortalCard(shareEventsToggle, allowControlToggle);

        Root.Children.Add(Header(Loc.Get("Settings_Section_Privacy")));
        AddSwitch(Loc.Get("Settings_CrashReports"), Loc.Get("Settings_CrashReportsSub"),
            () => _s.CrashReports == CrashReportingMode.Always,
            b => _hub.ChooseCrashReports(on: b),
            () => _hub.File.CrashReportsLine(_s) is { } line ? Loc.Format(line.Key, line.Args) : null, "SettingsCrashReportsStatus");

        Root.Children.Add(Header(Loc.Get("Pro_Title")));
        AddProCard();

        if (_windowHandle is not null)
        {
            Root.Children.Add(Header(Loc.Get("Settings_Section_Backup")));
            AddBackup();
        }

        Root.Children.Add(Header(Loc.Get("Settings_Section_Help")));
        AddTourCard();
    }

    // Left section list, search and the "nothing found" line. Sections start at each header in Root; the first child is the page title.
    private sealed record Section(string Name, TextBlock Header, List<UIElement> Members);

    private readonly List<Section> _sections = [];
    private readonly TextBlock _noMatch = new() { TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
    private readonly StackPanel _noMatchPanel = new() { Spacing = 8, Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed };

    private void BuildSections()
    {
        Section? current = null;
        for (var i = 1; i < Root.Children.Count; i++)
        {
            var child = Root.Children[i];
            if (child is TextBlock header)
            {
                current = new Section(header.Text, header, []);
                _sections.Add(current);
            }
            else current?.Members.Add(child);
        }
        _noMatch.Text = Loc.Get("Settings_NoMatch");
        _noMatch.Style = (Style)Application.Current.Resources["SecondaryTextStyle"];
        var clearSearch = new Button { Content = Loc.Get("Common_ClearSearch"), HorizontalAlignment = HorizontalAlignment.Left };
        ToolTipService.SetToolTip(clearSearch, Loc.Get("Common_ClearSearch_Tip"));
        AutomationProperties.SetName(clearSearch, Loc.Get("Common_ClearSearch"));
        AutomationProperties.SetHelpText(clearSearch, Loc.Get("Common_ClearSearch_Tip"));
        AutomationProperties.SetAutomationId(clearSearch, "SettingsClearSearchButton");
        clearSearch.Click += (_, _) => TickGuard.Run("settings-clear-search", () =>
        {
            Search.Text = "";
            ApplyFilter("");
            Search.Focus(FocusState.Programmatic);
        });
        _noMatchPanel.Children.Add(_noMatch);
        _noMatchPanel.Children.Add(clearSearch);
        Root.Children.Add(_noMatchPanel);

        foreach (var sec in _sections)
        {
            Sections.Items.Add(sec.Name);
            SectionPicker.Items.Add(sec.Name);
        }
        SectionPicker.ItemTemplate = CreateWrappingComboTemplate();
        SectionPicker.SelectedIndex = 0;
        AutomationProperties.SetName(SectionPicker, Loc.Get("Settings_SectionsAccessible"));
        SectionPicker.SelectionChanged += (_, _) =>
        {
            var index = SectionPicker.SelectedIndex;
            if (index >= 0 && index < _sections.Count)
                TickGuard.Run("settings-section-picker", () => JumpToSection(index));
        };
        Sections.ItemClick += (_, e) =>
        {
            var index = Sections.Items.IndexOf(e.ClickedItem);
            if (index >= 0) TickGuard.Run("settings-section", () => JumpToSection(index));
        };
        Search.PlaceholderText = Loc.Get("Settings_Search");
        ToolTipService.SetToolTip(Search, Loc.Get("Settings_SearchTip"));
        AutomationProperties.SetName(Search, Loc.Get("Settings_Search"));
        AutomationProperties.SetHelpText(Search, Loc.Get("Settings_SearchTip"));
        AutomationProperties.SetAcceleratorKey(Search, "Ctrl+F");
        AutomationProperties.SetAutomationId(Search, "SettingsSearchBox");
        AutomationProperties.SetName(Sections, Loc.Get("Settings_SectionsAccessible"));
        Search.TextChanged += (_, _) => ApplyFilter(Search.Text);
        Search.QuerySubmitted += (_, _) => ApplyFilter(Search.Text);
        var find = new Microsoft.UI.Xaml.Input.KeyboardAccelerator { Key = Windows.System.VirtualKey.F, Modifiers = Windows.System.VirtualKeyModifiers.Control };
        find.Invoked += (_, e) => { e.Handled = true; Search.Focus(FocusState.Keyboard); };
        KeyboardAccelerators.Add(find);
        SizeChanged += (_, _) => UpdateResponsiveLayout();
    }

    private void JumpToSection(int index)
    {
        if (!string.IsNullOrWhiteSpace(Search.Text) && _sections[index].Header.Visibility == Visibility.Collapsed)
        {
            Search.Text = "";
            ApplyFilter("");
        }
        ScrollTo(_sections[index].Header);
    }

    private void UpdateResponsiveLayout()
    {
        var width = ActualWidth;
        if (width <= 0) return;

        var narrow = width < 680;
        if (narrow)
        {
            SideColumn.Width = new GridLength(1, GridUnitType.Star);
            MainColumn.Width = new GridLength(0);
            Grid.SetRow(SidePane, 1);
            Grid.SetRowSpan(SidePane, 1);
            Grid.SetColumn(SidePane, 0);
            Grid.SetColumnSpan(SidePane, 2);
            SidePane.Width = double.NaN;
            SidePane.HorizontalAlignment = HorizontalAlignment.Stretch;
            SidePane.Padding = new Thickness(16, 12, 16, 6);
            Sections.Visibility = Visibility.Collapsed;
            SectionPicker.Visibility = Visibility.Visible;
            Grid.SetRow(Scroller, 2);
            Grid.SetRowSpan(Scroller, 1);
            Grid.SetColumn(Scroller, 0);
            Grid.SetColumnSpan(Scroller, 2);
            Root.Padding = new Thickness(16, 8, 16, 24);
        }
        else
        {
            SideColumn.Width = GridLength.Auto;
            MainColumn.Width = new GridLength(1, GridUnitType.Star);
            Grid.SetRow(SidePane, 1);
            Grid.SetRowSpan(SidePane, 2);
            Grid.SetColumn(SidePane, 0);
            Grid.SetColumnSpan(SidePane, 1);
            SidePane.HorizontalAlignment = HorizontalAlignment.Left;
            SidePane.Width = Math.Min(210 + 14 * Math.Max(0, Appearance.TextStep), Math.Max(150, width * 0.28));
            SidePane.Padding = new Thickness(16, 20, 0, 16);
            Sections.Visibility = Visibility.Visible;
            SectionPicker.Visibility = Visibility.Collapsed;
            Grid.SetRow(Scroller, 1);
            Grid.SetRowSpan(Scroller, 2);
            Grid.SetColumn(Scroller, 1);
            Grid.SetColumnSpan(Scroller, 1);
            Root.Padding = new Thickness(28, 20, 28, 28);
        }

        var rootInner = Root.ActualWidth > 0 ? Root.ActualWidth : Math.Min(720, width - (narrow ? 0 : SidePane.Width));
        var cardContentWidth = Math.Max(0, rootInner - Root.Padding.Left - Root.Padding.Right - Appearance.CardPadding.Left - Appearance.CardPadding.Right - 2);
        var cardLayout = SettingsCardLayout.Evaluate(cardContentWidth, DesiredComboWidth(), Appearance.TextStep, narrow);
        var stack = cardLayout.Stack;
        var controlWidth = cardLayout.ControlColumnWidth;
        foreach (var (grid, right, alignToggle) in _cardGrids)
        {
            grid.ColumnDefinitions[1].Width = stack ? new GridLength(0) : new GridLength(controlWidth);
            Grid.SetColumn(right, stack ? 0 : 1);
            Grid.SetRow(right, stack ? 1 : 0);
            grid.RowSpacing = stack ? 8 : 0;
            if (alignToggle)
                right.HorizontalAlignment = stack ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        }

        foreach (var (radios, cols) in _choiceGroups)
            radios.MaxColumns = narrow ? 1 : Math.Min(cols, 3);

        var stackRows = width < 520;
        foreach (var panel in _horizontalWrapPanels)
            panel.Orientation = stackRows ? Orientation.Vertical : Orientation.Horizontal;

        var twoRowDays = width < 560;
        foreach (var (daysGrid, dayButtons) in _dayGrids)
        {
            for (var c = 4; c < 7; c++)
                daysGrid.ColumnDefinitions[c].Width = twoRowDays ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
            for (var i = 0; i < dayButtons.Count; i++)
            {
                Grid.SetColumn(dayButtons[i], twoRowDays ? i % 4 : i);
                Grid.SetRow(dayButtons[i], twoRowDays ? i / 4 : 0);
            }
        }
    }

    // Scrolls to the section with this heading text (used by the tour's "Show me").
    public void ScrollToSection(string heading)
    {
        if (!IsLoaded) { _pendingSection = heading; return; }
        var sec = _sections.FirstOrDefault(x => x.Name == heading);
        if (sec is not null) DispatcherQueue.TryEnqueue(() => TickGuard.Run("settings-section", () => ScrollTo(sec.Header)));
    }

    private void ScrollTo(FrameworkElement target)
    {
        Root.UpdateLayout();
        var y = target.TransformToVisual(Root).TransformPoint(new Windows.Foundation.Point(0, 0)).Y;
        Scroller.ChangeView(null, Math.Max(0, y - 8), null);
    }

    // Shows only the cards that mention the query; a section whose name matches shows all its cards.
    private void ApplyFilter(string query)
    {
        query = query.Trim();
        var any = false;
        foreach (var sec in _sections)
        {
            var nameHit = query.Length == 0 || Contains(sec.Name, query);
            var shown = 0;
            foreach (var m in sec.Members)
            {
                var hit = nameHit || Contains(TextOf(m), query);
                m.Visibility = hit ? Visibility.Visible : Visibility.Collapsed;
                if (hit) shown++;
            }
            sec.Header.Visibility = shown > 0 ? Visibility.Visible : Visibility.Collapsed;
            any |= shown > 0;
        }
        _noMatchPanel.Visibility = CommandPalette.IsEmptySearch(any ? 1 : 0, query) ? Visibility.Visible : Visibility.Collapsed;
        if (query.Length == 0) Scroller.ChangeView(null, 0, null);
    }

    private static bool Contains(string text, string query) =>
        System.Globalization.CultureInfo.CurrentUICulture.CompareInfo.IndexOf(text, query,
            System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace) >= 0;

    // The words a card shows, read from its elements (labels, button text, option names, accessible names).
    private static string TextOf(object? o)
    {
        var sb = new System.Text.StringBuilder();
        Collect(o, sb);
        return sb.ToString();
    }

    private static void Collect(object? o, System.Text.StringBuilder sb)
    {
        switch (o)
        {
            case string str: sb.Append(str).Append(' '); return;
            case TextBlock t: sb.Append(t.Text).Append(' '); return;
            case Border b: Collect(b.Child, sb); return;
            case Panel p: foreach (var c in p.Children) Collect(c, sb); return;
            case ToggleSwitch ts:
                sb.Append(AutomationProperties.GetName(ts)).Append(' ');
                Collect(ts.Header, sb);
                Collect(ts.OnContent, sb);
                Collect(ts.OffContent, sb);
                return;
            case NumberBox nb:
                sb.Append(AutomationProperties.GetName(nb)).Append(' ').Append(nb.PlaceholderText).Append(' ');
                Collect(nb.Header, sb);
                return;
            case TimePicker tp:
                sb.Append(AutomationProperties.GetName(tp)).Append(' ');
                Collect(tp.Header, sb);
                return;
            case ComboBox cb:
                sb.Append(AutomationProperties.GetName(cb)).Append(' ');
                foreach (var item in cb.Items) Collect(item, sb);
                return;
            case RadioButtons rb:
                sb.Append(AutomationProperties.GetName(rb)).Append(' ');
                foreach (var item in rb.Items) Collect(item, sb);
                return;
            case ItemsControl ic:
                sb.Append(AutomationProperties.GetName(ic)).Append(' ');
                foreach (var item in ic.Items) Collect(item, sb);
                return;
            case ContentControl cc: Collect(cc.Content, sb); sb.Append(AutomationProperties.GetName(cc)).Append(' '); return;
            case DependencyObject d:
                sb.Append(AutomationProperties.GetName(d)).Append(' ').Append(AutomationProperties.GetHelpText(d)).Append(' ');
                return;
        }
    }

    // Theme, accent, material, corners, density, text size and motion. Each change saves and applies live through the hub.
    private void AddAppearance()
    {
        // Always read through the settings: a Revert or an import replaces the Appearance object, so nothing keeps a reference to it.
        void Pick<T>(string key, T[] values, Func<T> get, Action<T> set, string[] names) where T : struct, Enum
        {
            AddChoice(Loc.Get(key), Loc.Get(key + "Sub"), names, () => Math.Max(0, Array.IndexOf(values, get())),
                i => { set(values[i]); _hub.Commit(false); });
        }
        string[] Names(string prefix, params string[] ids) => ids.Select(id => Loc.Get(prefix + id)).ToArray();

        Pick("Appearance_Theme", [ThemeChoice.System, ThemeChoice.Light, ThemeChoice.Dark], () => _s.Appearance.Theme, v => _s.Appearance.Theme = v,
            Names("Appearance_Theme_", "System", "Light", "Dark"));
        Pick("Appearance_Accent", [AccentChoice.MidnightInk, AccentChoice.Windows, AccentChoice.Blue, AccentChoice.Teal, AccentChoice.Violet, AccentChoice.Rose, AccentChoice.Orange],
            () => _s.Appearance.Accent, v => _s.Appearance.Accent = v, Names("Appearance_Accent_", "MidnightInk", "Windows", "Blue", "Teal", "Violet", "Rose", "Orange"));
        Pick("Appearance_Material", [MaterialChoice.Mica, MaterialChoice.Acrylic, MaterialChoice.Solid], () => _s.Appearance.Material, v => _s.Appearance.Material = v,
            Names("Appearance_Material_", "Mica", "Acrylic", "Solid"));
        Pick("Appearance_Corners", [CornerChoice.Rounded, CornerChoice.Square, CornerChoice.ExtraRound], () => _s.Appearance.Corners, v => _s.Appearance.Corners = v,
            Names("Appearance_Corners_", "Rounded", "Square", "ExtraRound"));
        Pick("Appearance_Density", [DensityChoice.Standard, DensityChoice.Comfortable, DensityChoice.Compact], () => _s.Appearance.Density, v => _s.Appearance.Density = v,
            Names("Appearance_Density_", "Standard", "Comfortable", "Compact"));
        AddChoice(Loc.Get("Appearance_TextSize"), Loc.Get("Appearance_TextSizeSub"),
            Names("Appearance_TextSize_", "Smaller", "Default", "Large", "Larger", "Largest"),
            () => Math.Clamp(_s.Appearance.TextStep - AppearanceSettings.TextStepMin, 0, AppearanceSettings.TextStepMax - AppearanceSettings.TextStepMin),
            i => { _s.Appearance.TextStep = i + AppearanceSettings.TextStepMin; _hub.Commit(false); });
        Pick("Appearance_Motion", [MotionChoice.FollowWindows, MotionChoice.Reduced, MotionChoice.Off], () => _s.Appearance.Motion, v => _s.Appearance.Motion = v,
            Names("Appearance_Motion_", "FollowWindows", "Reduced", "Off"));

        // Only the Appearance values go back to their defaults; nothing else in the settings file is touched.
        var reset = new Button { Content = new TextBlock { Text = Loc.Get("Appearance_Reset"), TextWrapping = TextWrapping.Wrap }, Margin = new Thickness(0, 4, 0, 0) };
        AutomationProperties.SetName(reset, Loc.Get("Appearance_ResetAccessible"));
        ToolTipService.SetToolTip(reset, Loc.Get("Appearance_ResetTip"));
        AutomationProperties.SetHelpText(reset, Loc.Get("Appearance_ResetTip"));
        reset.Click += (_, _) =>
        {
            _s.Appearance.Reset();
            _hub.Commit(false, nameof(DeskPalSettings.Appearance));
        };
        _syncs.Add(() => reset.IsEnabled = !_s.Appearance.IsDefault);
        Root.Children.Add(reset);
    }

    // Cards follow corners and density live; their text follows the text size through Appearance.
    private void RestyleCards()
    {
        Root.Spacing = Appearance.RowSpacing;
        foreach (var child in Root.Children)
        {
            if (child is not Border b) continue;
            b.CornerRadius = Appearance.CardRadius;
            b.Padding = Appearance.CardPadding;
        }
        UpdateResponsiveLayout();
    }

    // Status only, with a way to the Pro page; it follows the hub, which is told about every Pro change.
    private void AddProCard()
    {
        var status = Secondary("");
        var title = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        title.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children = { new TextBlock { Text = Loc.Get("Pro_SettingsName"), FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap }, new ProBadge { HideWhenUnlocked = false } },
        });
        title.Children.Add(status);
        var open = new Button { Content = new TextBlock { Text = Loc.Get("Pro_SeeMore"), TextWrapping = TextWrapping.Wrap }, HorizontalAlignment = HorizontalAlignment.Right };
        ToolTipService.SetToolTip(open, Loc.Get("Pro_SeeMore_Tip"));
        AutomationProperties.SetName(open, Loc.Get("Pro_SeeMore"));
        AutomationProperties.SetHelpText(open, Loc.Get("Pro_SeeMore_Tip"));
        AutomationProperties.SetAutomationId(open, "SettingsProOpenButton");
        open.Click += (_, _) => TickGuard.Run("settings-open-pro", Pro.ShowOffer);
        _syncs.Add(() => status.Text = ProPage.StatusText(Pro.State));
        Root.Children.Add(Card(title, open, alignToggle: true));
    }

    private string CurrentLanguage() => string.IsNullOrEmpty(_s.Language) ? Loc.ResolveWindowsLanguage() : _s.Language;

    private Action? _openLanguageSheet;
    private Action? _closeLanguageSheet;

    // The language card shows the language in use by its own name; "Change language" opens the sheet: every shipped language by its
    // own name, the user's first. Picking one shows the one line that says what happens (Desk Pal restarts, with 30 seconds to go
    // back) and Apply; nothing happens until Apply. LanguageSheetState decides every line and button.
    private void AddLanguage()
    {
        var picker = new LanguagePicker(CurrentLanguage());
        string? chosenTag = null;
        var userTag = Loc.WindowsLanguages().FirstOrDefault();

        LanguageSheetState Evaluate() => LanguageSheetState.Evaluate(new LanguageSheetInput(CurrentLanguage(), chosenTag, userTag, _hub.File.IsNewerVersion));

        // ---- the card ----
        var flag = new Image { Width = 32, Height = 24, Stretch = Microsoft.UI.Xaml.Media.Stretch.UniformToFill, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetAccessibilityView(flag, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        var nativeName = new TextBlock { FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
        AutomationProperties.SetAutomationId(nativeName, "SettingsLanguageCurrent");
        var englishName = Secondary("");
        englishName.IsTextSelectionEnabled = true;
        var how = Secondary(Loc.Get("Language_Sheet_Current"));
        AutomationProperties.SetAutomationId(how, "SettingsLanguageStatus");
        how.IsTextSelectionEnabled = true;
        var names = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center, Children = { nativeName, englishName, how } };
        var head = new Grid { ColumnSpacing = 12 };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.Children.Add(flag);
        Grid.SetColumn(names, 1);
        head.Children.Add(names);

        var change = IconButton("\uE774", Loc.Get("Language_Sheet_Open"), Loc.Get("Language_Sheet_Open_Tip"));
        AutomationProperties.SetAutomationId(change, "SettingsLanguageChangeButton");
        change.HorizontalAlignment = HorizontalAlignment.Right;

        // ---- the sheet ----
        var sheetTitle = new TextBlock { Text = Loc.Get("Language_Sheet_Title"), FontSize = 16, FontWeight = FontWeights.SemiBold };
        AutomationProperties.SetHeadingLevel(sheetTitle, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level2);
        var line = new TextBlock { TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
        AutomationProperties.SetAutomationId(line, "SettingsLanguageSheetLine");
        AutomationProperties.SetLiveSetting(line, Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Polite);
        var apply = new Button { Content = new TextBlock { Text = Loc.Get("Language_ApplyButton"), TextWrapping = TextWrapping.Wrap }, Style = DpStyles.Primary };
        AutomationProperties.SetName(apply, Loc.Get("Language_ApplyButton"));
        AutomationProperties.SetAutomationId(apply, "SettingsLanguageApplyButton");
        var close = IconButton("\uE711", Loc.Get("Panel_Close"), Loc.Get("Panel_Close_Tip"));
        AutomationProperties.SetAutomationId(close, "SettingsLanguageCloseButton");
        close.HorizontalAlignment = HorizontalAlignment.Right;
        var sheetHead = new Grid { ColumnSpacing = 12 };
        sheetHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        sheetHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        sheetHead.Children.Add(sheetTitle);
        Grid.SetColumn(close, 1);
        sheetHead.Children.Add(close);
        var sheet = new StackPanel { Spacing = 10, Children = { sheetHead, picker, line, apply } };
        // The sheet is part of the page (not a pop-up window): a card over a dimmed page, closed by Close, Esc or a click outside.
        var card = new Border
        {
            Style = (Style)Application.Current.Resources["DpSheetCardStyle"], Padding = new Thickness(18), MaxWidth = 440, Margin = new Thickness(24),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Child = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = sheet },
        };
        AutomationProperties.SetAutomationId(card, "SettingsLanguageSheet");
        AutomationProperties.SetName(card, Loc.Get("Language_Sheet_Title"));
        card.FlowDirection = Loc.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        var scrim = new Border { Style = (Style)Application.Current.Resources["DpScrimStyle"] };
        AutomationProperties.SetAccessibilityView(scrim, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        SheetHost.Children.Add(scrim);
        SheetHost.Children.Add(card);
        void CloseSheet()
        {
            if (SheetHost.Visibility == Visibility.Collapsed) return;
            SheetHost.Visibility = Visibility.Collapsed;
            chosenTag = null;
            Render();
            change.Focus(FocusState.Programmatic);
        }
        void OpenSheet()
        {
            chosenTag = null;
            Render();
            SheetHost.Visibility = Visibility.Visible;
            picker.Focus(FocusState.Programmatic);
        }
        _openLanguageSheet = OpenSheet;
        _closeLanguageSheet = CloseSheet;
        change.Click += (_, _) => TickGuard.Run("settings-language-open", OpenSheet);
        close.Click += (_, _) => TickGuard.Run("settings-language-close", CloseSheet);
        scrim.Tapped += (_, _) => TickGuard.Run("settings-language-dismiss", CloseSheet);

        void Render()
        {
            var state = Evaluate();
            nativeName.Text = state.Current.NativeName;
            englishName.Text = state.Current.EnglishName == state.Current.NativeName ? "" : state.Current.EnglishName;
            englishName.Visibility = englishName.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            var flagCode = LanguageList.FlagCode(state.Current, userTag, Loc.WindowsRegion());
            var flagPath = Path.Combine(AppContext.BaseDirectory, "Assets", "Flags", flagCode + ".png");
            if (File.Exists(flagPath)) flag.Source = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri(flagPath)) { DecodePixelWidth = 80 };
            line.Text = state.Chosen is { } c ? Loc.Format(state.StatusKey, c.NativeName) : Loc.Get(state.StatusKey);
            apply.Visibility = state.ApplyVisible ? Visibility.Visible : Visibility.Collapsed;
            apply.IsEnabled = state.ApplyEnabled;
            var tip = state.ApplyEnabled ? Loc.Get("Language_SwitchBody") : Loc.Get(state.ApplyDisabledReasonKey ?? "Language_SwitchBody");
            ToolTipService.SetToolTip(apply, tip);
            AutomationProperties.SetHelpText(apply, tip);
            picker.Select(state.Chosen?.Tag ?? state.Current.Tag);
            AutomationProperties.SetName(change, Loc.Get("Language_Sheet_Open") + ": " + state.Current.NativeName);
        }

        picker.Chosen += language => TickGuard.Run("settings-language-choose", () => { chosenTag = language.Tag; Render(); });
        picker.CurrentSelected += () => TickGuard.Run("settings-language-revert", () => { chosenTag = null; Render(); });
        apply.Click += (_, _) => TickGuard.Run("settings-language-apply", () =>
        {
            if (Evaluate() is not { ApplyEnabled: true, Chosen: { } language }) return;
            if (_hub.ChangeLanguage is { } switchTo) switchTo(language.Tag, true);
        });
        _syncs.Add(Render);

        var cardGrid = new Grid { ColumnSpacing = 16 };
        cardGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        cardGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        cardGrid.Children.Add(head);
        Grid.SetColumn(change, 1);
        cardGrid.Children.Add(change);
        Root.Children.Add(new Border { Style = (Style)Resources["CardBorder"], Child = cardGrid });
        Render();
    }

    // Opens the language sheet (the capture run uses it); false when Settings is not on screen yet.
    public bool OpenLanguageSheet()
    {
        if (_openLanguageSheet is null || !IsLoaded) return false;
        _openLanguageSheet();
        return true;
    }

    // Esc closes the sheet first; the shell's Esc (back out of Settings) only gets it when no sheet is open.
    internal bool CloseLanguageSheetIfOpen()
    {
        if (SheetHost.Visibility != Visibility.Visible) return false;
        _closeLanguageSheet?.Invoke();
        return true;
    }

    private Button IconButton(string glyph, string label, string tip)
    {
        var icon = new FontIcon { Glyph = glyph, FontSize = 14 };
        AutomationProperties.SetAccessibilityView(icon, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        var b = new Button
        {
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                Children = { icon, new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap } },
            },
        };
        ToolTipService.SetToolTip(b, tip);
        AutomationProperties.SetName(b, label);
        AutomationProperties.SetHelpText(b, tip);
        return b;
    }

    private void AddSaveBlockedBanner()
    {
        var bar = new InfoBar
        {
            Title = Loc.Get("SaveBlocked_Title"),
            Severity = InfoBarSeverity.Warning,
            IsClosable = true,
            IsOpen = false,
            Visibility = Visibility.Collapsed,
            Margin = new Thickness(0, 4, 0, 4),
        };
        NoticeBar.SetContent(
            bar,
            Loc.Get("SaveBlocked_Body"),
            showCopyDetails: true,
            copyAutomationId: "SettingsSaveCopyDetailsButton",
            getDetails: () => ErrorDetails.Format(Loc.Get("SaveBlocked_Title"), Loc.Get("SaveBlocked_Body"), AppData.SettingsPath, CrashReporting.ReleaseText));
        AutomationProperties.SetAutomationId(bar, "SettingsSaveBlockedBar");
        AutomationProperties.SetLiveSetting(bar, Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Polite);
        var retry = new Button { Content = Loc.Get("Common_Retry") };
        ToolTipService.SetToolTip(retry, Loc.Get("Common_Retry_Tip"));
        AutomationProperties.SetName(retry, Loc.Get("Common_Retry"));
        AutomationProperties.SetHelpText(retry, Loc.Get("Common_Retry_Tip"));
        AutomationProperties.SetAutomationId(retry, "SettingsSaveRetryButton");
        retry.Click += (_, _) => TickGuard.Run("settings-save-retry", () => _hub.RetrySave());
        bar.ActionButton = retry;
        var dismissed = false;
        bar.Closed += (_, _) => { dismissed = true; bar.Visibility = Visibility.Collapsed; };
        _syncs.Add(() =>
        {
            if (!_hub.SaveBlocked) dismissed = false;
            var show = _hub.SaveBlocked && !dismissed;
            bar.IsOpen = show;
            bar.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        });
        Root.Children.Add(bar);
    }

    // Export writes a new file only; import parses and checks the whole file first, then goes through the hub's save.
    private void AddBackup()
    {
        var export = IconButton("\uEDE1", Loc.Get("Settings_Export"), Loc.Get("Settings_ExportTip"));
        var import = IconButton("\uE896", Loc.Get("Settings_Import"), Loc.Get("Settings_ImportTip"));
        AutomationProperties.SetAutomationId(export, "SettingsExportButton");
        AutomationProperties.SetAutomationId(import, "SettingsImportButton");
        var note = new InfoBar { IsOpen = false, IsClosable = true, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 4, 0, 0) };
        AutomationProperties.SetAutomationId(note, "SettingsBackupInfoBar");
        AutomationProperties.SetLiveSetting(note, Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Polite);
        note.Closed += (_, _) => NoticeBar.Clear(note);
        var backupCommand = new VisualFirstCommand();
        void Say(InfoBarSeverity severity, string text, string? actionLabel = null, string? actionTip = null, Action? onAction = null, string? detail = null) =>
            NoticeBar.Show(
                note,
                severity,
                text,
                actionLabel,
                actionTip,
                onAction,
                actionAutomationId: "SettingsBackupActionButton",
                copyDetails: severity is InfoBarSeverity.Error or InfoBarSeverity.Warning,
                copyAutomationId: "SettingsBackupCopyDetailsButton",
                getDetails: () => ErrorDetails.Format(Loc.Get("Settings_Section_Backup"), text, detail, CrashReporting.ReleaseText));
        Task Run(Func<Action<InfoBarSeverity, string, string?, string?, Action?, string?>, Task> work, string what, InfoBarSeverity failSeverity, string failKey, Func<Task> retryAction)
            => backupCommand.RunAsync(
                applyVisual: () => { export.IsEnabled = import.IsEnabled = false; },
                yieldFrame: static async () => await Task.Yield(),
                work: async _ => { await work(Say); return true; },
                onSuccess: () => { export.IsEnabled = import.IsEnabled = true; },
                rollback: ex =>
                {
                    if (ex is not null) Logger.Log($"settings {what} failed: " + ex.Message);
                    export.IsEnabled = import.IsEnabled = true;
                    Say(failSeverity, Loc.Get(failKey), Loc.Get("Common_Retry"), Loc.Get("Common_Retry_Tip"), () => _ = retryAction(), ex is null ? null : $"{ex.GetType().Name}: {ex.Message}");
                });
        Task StartExport() => Run(ExportAsync, "export", InfoBarSeverity.Error, "Settings_ExportFailed", StartExport);
        Task StartImport() => Run((say) => ImportAsync(say, StartImport), "import", InfoBarSeverity.Warning, "Settings_ImportFailed", StartImport);
        export.Click += async (_, _) => await StartExport();
        import.Click += async (_, _) => await StartImport();
        var backupRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { export, import } };
        _horizontalWrapPanels.Add(backupRow);
        Root.Children.Add(backupRow);
        Root.Children.Add(note);
    }

    private async Task ExportAsync(Action<InfoBarSeverity, string, string?, string?, Action?, string?> say)
    {
        var picker = new Windows.Storage.Pickers.FileSavePicker { SuggestedFileName = "DeskPal-settings" };
        picker.FileTypeChoices.Add(Loc.Get("Settings_FileType"), [".json"]);
        WinRT.Interop.InitializeWithWindow.Initialize(picker, _windowHandle!());
        var file = await picker.PickSaveFileAsync();
        if (file is null) return;
        // Places without a file system path (some cloud or library locations) cannot be written here.
        if (string.IsNullOrEmpty(file.Path))
        {
            say(InfoBarSeverity.Error, Loc.Get("Settings_ExportFailed"), Loc.Get("Common_Retry"), Loc.Get("Common_Retry_Tip"), () => _ = ExportAsync(say), "Empty save path");
            return;
        }
        var json = SettingsTransfer.Export(_s);
        var path = await Task.Run(() => SettingsTransfer.WriteExportFile(file.Path, json));
        say(InfoBarSeverity.Success, Loc.Format("Settings_ExportDone", Path.GetFileName(path)), null, null, null, null);
    }

    private async Task ImportAsync(Action<InfoBarSeverity, string, string?, string?, Action?, string?> say, Func<Task> retryImport)
    {
        var picker = new Windows.Storage.Pickers.FileOpenPicker();
        picker.FileTypeFilter.Add(".json");
        WinRT.Interop.InitializeWithWindow.Initialize(picker, _windowHandle!());
        var file = await picker.PickSingleFileAsync();
        if (file is null) return;
        if (string.IsNullOrEmpty(file.Path))
        {
            say(InfoBarSeverity.Warning, Loc.Get("Settings_ImportFailed"), Loc.Get("Common_Retry"), Loc.Get("Common_Retry_Tip"), () => _ = retryImport(), "Empty open path");
            return;
        }
        var path = file.Path;
        var json = await Task.Run(async () =>
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            return await SettingsTransfer.ReadLimitedAsync(fs);
        });
        if (json is null || !SettingsTransfer.TryImport(json, _s, out var candidate, Pro.IsUnlocked))
        {
            say(InfoBarSeverity.Warning, Loc.Get("Settings_ImportBad"), Loc.Get("Common_Retry"), Loc.Get("Common_Retry_Tip"), () => _ = retryImport(), Path.GetFileName(path));
            return;
        }
        if (_hub.File.IsNewerVersion && _hub.File.StatusLine() is { } newer)
        {
            // The settings file is from a newer Desk Pal: nothing is saved over it, so an import cannot be kept either.
            var newerDetail = _hub.File.Details() is { } d ? Loc.Format(d.Key, d.Args) : null;
            say(InfoBarSeverity.Warning, Loc.Format(newer.Key, newer.Args), null, null, null, newerDetail);
            return;
        }
        if (JsonFileStore.IsWriteProtected(AppData.SettingsPath))
        {
            say(InfoBarSeverity.Warning, Loc.Get("Settings_ImportNotSaved"), Loc.Get("About_DataFolder"), Loc.Get("About_DataFolder_Tip"),
                () => TickGuard.Run("settings-import-folder", () => _ = OffscreenGate.OpenDataFolder()), AppData.SettingsPath);
            return;
        }

        // The previous preferences go to a new app-owned file first; without it the import does not go ahead.
        var before = SettingsTransfer.Snapshot(_s);
        try { await Task.Run(() => SettingsTransfer.WriteBackup(AppData.SettingsPath, before, DateTime.Now)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Logger.Log("settings backup before import failed: " + ex.Message);
            say(InfoBarSeverity.Warning, Loc.Get("Settings_ImportNotSaved"), Loc.Get("About_DataFolder"), Loc.Get("About_DataFolder_Tip"),
                () => TickGuard.Run("settings-import-folder", () => _ = OffscreenGate.OpenDataFolder()), $"{ex.GetType().Name}: {ex.Message}");
            return;
        }

        var outcome = SettingsTransfer.Apply(_s, candidate, () => _hub.Commit(true), out var error, () => _hub.LastSaveSucceeded);
        if (error is not null) Logger.Log("settings import apply failed: " + error.Message);
        Sync();
        var errorDetail = error is not null ? $"{error.GetType().Name}: {error.Message}" : AppData.SettingsPath;
        switch (outcome)
        {
            case ImportOutcome.Applied:
                say(InfoBarSeverity.Success, Loc.Get("Settings_ImportDoneKept"), null, null, null, null);
                await Task.Run(() => SettingsTransfer.PruneBackups(AppData.SettingsPath));
                break;
            case ImportOutcome.RollbackFailed:
                say(InfoBarSeverity.Warning, Loc.Get("Settings_ImportRollbackFailed"), Loc.Get("Common_Restart"), Loc.Get("Common_Restart_Tip"),
                    () => TickGuard.Run("settings-rollback-restart", () => _hub.RestartApp?.Invoke()), errorDetail);
                break;
            case ImportOutcome.NotSaved:
                say(InfoBarSeverity.Warning, Loc.Get("Settings_ImportNotSaved"), Loc.Get("About_DataFolder"), Loc.Get("About_DataFolder_Tip"),
                    () => TickGuard.Run("settings-import-folder", () => _ = OffscreenGate.OpenDataFolder()), errorDetail);
                break;
            default:
                say(InfoBarSeverity.Warning, Loc.Get("Settings_ImportFailed"), Loc.Get("Common_Retry"), Loc.Get("Common_Retry_Tip"), () => _ = retryImport(), errorDetail);
                break;
        }
    }

    private void AddTourCard()
    {
        var icon = new FontIcon { Glyph = "\uE82F", FontSize = 14 };
        AutomationProperties.SetAccessibilityView(icon, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        var button = new Button
        {
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                Children = { icon, new TextBlock { Text = Loc.Get("Tour_Open"), TextWrapping = TextWrapping.Wrap } },
            },
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        ToolTipService.SetToolTip(button, Loc.Get("Tour_Open_Tip"));
        AutomationProperties.SetName(button, Loc.Get("Tour_Open"));
        AutomationProperties.SetHelpText(button, Loc.Get("Tour_Open_Tip"));
        AutomationProperties.SetAutomationId(button, "SettingsTourButton");
        button.Click += (_, _) => TickGuard.Run("settings-tour", () => TourWindow.Open());
        Root.Children.Add(Card(TitleBlock(Loc.Get("Tour_Open"), Loc.Get("Settings_TourSub")), button, alignToggle: true));
    }

    private void AddAutomationPortalCard(ToggleSwitch shareEventsToggle, ToggleSwitch allowControlToggle)
    {
        var content = new StackPanel { Spacing = 8 };

        // A grid, not a horizontal stack, so a long status line wraps instead of running off the card.
        var statusRow = new Grid { ColumnSpacing = 8 };
        statusRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        statusRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var busy = new ProgressRing { Width = 16, Height = 16, IsActive = true, Visibility = Visibility.Visible, VerticalAlignment = VerticalAlignment.Top };
        var status = Secondary("");
        status.IsTextSelectionEnabled = true;
        AutomationProperties.SetAutomationId(status, "SettingsAutomationStatusText");
        AutomationProperties.SetLiveSetting(status, Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Polite);
        Grid.SetColumn(status, 1);
        statusRow.Children.Add(busy);
        statusRow.Children.Add(status);
        content.Children.Add(statusRow);

        var portalAction = new Button
        {
            Style = DpStyles.Primary,
            Visibility = Visibility.Collapsed,
        };
        AutomationProperties.SetAutomationId(portalAction, "SettingsAutomationPortalLink");
        portalAction.Click += (_, _) => TickGuard.Run("open-automation-portal", AutomationPortalLink.OpenOrGet);
        content.Children.Add(portalAction);

        var approvedSection = new StackPanel { Spacing = 8 };
        approvedSection.Children.Add(TitleBlock(Loc.Get("Settings_AppsAllowed"), Loc.Get("Settings_AppsAllowedSub")));
        var list = new StackPanel { Spacing = 4 };
        approvedSection.Children.Add(list);
        var overLimit = new TextBlock { TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
        AutomationProperties.SetAutomationId(overLimit, "SettingsAppsLimitStatus");
        AutomationProperties.SetLiveSetting(overLimit, Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Polite);
        approvedSection.Children.Add(overLimit);
        content.Children.Add(approvedSection);

        var skipped = Secondary("");
        content.Children.Add(skipped);
        Root.Children.Add(new Border { Style = (Style)Resources["CardBorder"], Child = content });

        var isChecking = true;
        var isInstalled = false;

        static void ApplyToggle(ToggleSwitch toggle, AutomationPortalControlState cs, string defaultTip)
        {
            toggle.Visibility = cs.Visible ? Visibility.Visible : Visibility.Collapsed;
            toggle.IsEnabled = cs.Enabled;
            var tip = !cs.Enabled && cs.DisabledReasonKey is not null
                ? Loc.Get(cs.DisabledReasonKey)
                : defaultTip;
            ToolTipService.SetToolTip(toggle, tip);
            AutomationProperties.SetHelpText(toggle, tip);
        }

        void ApplyState()
        {
            var n = _hub.Link?.EventsSkippedToday ?? 0;
            var state = AutomationPortalPanelState.Evaluate(new AutomationPortalPanelInput(
                IsChecking: isChecking,
                IsInstalled: isInstalled,
                ShareEvents: _s.ShareEventsWithAutomationPortal,
                AllowControl: _s.AllowExternalControl,
                ApprovedAppCount: _hub.AllowedApps().Count,
                EventsSkippedToday: n) { SettingsUnreadable = _hub.File.IsUnreadable });

            status.Text = state.StatusFormatArg is int arg
                ? Loc.Format(state.StatusKey, arg)
                : Loc.Get(state.StatusKey);
            busy.IsActive = state.ShowBusy;
            busy.Visibility = state.ShowBusy ? Visibility.Visible : Visibility.Collapsed;
            statusRow.ColumnSpacing = state.ShowBusy ? 8 : 0;

            ApplyToggle(shareEventsToggle, state.ShareEventsToggle, Loc.Get("Settings_ShareEventsSub"));
            ApplyToggle(allowControlToggle, state.AllowControlToggle, Loc.Get("Settings_AllowControlSub"));

            portalAction.Visibility = state.PortalActionButton.Visible ? Visibility.Visible : Visibility.Collapsed;
            portalAction.IsEnabled = state.PortalActionButton.Enabled;
            if (state.PrimaryAction != AutomationPortalPrimaryAction.None)
            {
                var open = state.PrimaryAction == AutomationPortalPrimaryAction.OpenPortal;
                var label = Loc.Get(open ? "Settings_OpenPortal" : "Settings_GetPortal");
                var tip = Loc.Get(open ? "Settings_OpenPortal_Tip" : "Settings_GetPortal_Tip");
                portalAction.Content = label;
                ToolTipService.SetToolTip(portalAction, tip);
                AutomationProperties.SetName(portalAction, label);
                AutomationProperties.SetHelpText(portalAction, tip);
            }

            approvedSection.Visibility = state.ShowApprovedApps ? Visibility.Visible : Visibility.Collapsed;
            list.Children.Clear();
            var allowed = _hub.AllowedApps();
            if (allowed.Count == 0) list.Children.Add(Secondary(Loc.Get("Settings_None")));
            foreach (var app in allowed)
            {
                var row = new Grid { ColumnSpacing = 12 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var name = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                name.Children.Add(new TextBlock { Text = DeskPal.Core.Integration.CallerInfo.DisplayNameFor(app), TextWrapping = TextWrapping.Wrap });
                var path = Secondary(app);
                path.TextWrapping = TextWrapping.NoWrap;
                path.TextTrimming = TextTrimming.CharacterEllipsis;
                name.Children.Add(path);
                var remove = new Button { Content = Loc.Get("Settings_Remove") };
                ToolTipService.SetToolTip(remove, Loc.Get("Settings_RemoveApp_Tip"));
                AutomationProperties.SetName(remove, Loc.Format("Settings_RemoveAccessible", DeskPal.Core.Integration.CallerInfo.DisplayNameFor(app)));
                AutomationProperties.SetHelpText(remove, Loc.Get("Settings_RemoveApp_Tip"));
                // Out of use at once, deleted from the settings only when the Undo toast runs out or Settings is left.
                remove.Click += (_, _) => TickGuard.Run("settings-remove-app", () => _hub.Removals.Remove(app, DateTimeOffset.Now));
                Grid.SetColumn(remove, 1);
                row.Children.Add(name);
                row.Children.Add(remove);
                list.Children.Add(row);
            }

            var over = _hub.AppsOverLimit();
            overLimit.Text = over.Count == 0 ? "" : Loc.Format("Settings_AppsLimit", DeskPalSettings.MaxApprovedApps,
                string.Join(", ", over.Select(DeskPal.Core.Integration.CallerInfo.DisplayNameFor)));
            overLimit.Visibility = over.Count == 0 ? Visibility.Collapsed : Visibility.Visible;

            skipped.Text = n == 1 ? Loc.Get("Settings_SkippedOne")
                : Loc.Format("Settings_SkippedMany", n);
            skipped.Visibility = state.ShowSkippedSummary ? Visibility.Visible : Visibility.Collapsed;
        }

        var dq = DispatcherQueue;
        _ = Task.Run(() =>
        {
            bool detected;
            try { detected = AutomationPortalLink.IsInstalled(); }
            catch { detected = false; }
            dq.TryEnqueue(() =>
            {
                isChecking = false;
                isInstalled = detected;
                ApplyState();
            });
        });

        _syncs.Add(ApplyState);
    }

    private static TextBlock Header(string text)
    {
        var t = new TextBlock
        {
            Text = text,
            Margin = new Thickness(0, 14, 0, 2),
            FontWeight = FontWeights.SemiBold,
            FontSize = 16,
            TextWrapping = TextWrapping.Wrap,
        };
        AutomationProperties.SetHeadingLevel(t, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level2);
        return t;
    }

    private static TextBlock Secondary(string text)
    {
        var t = new TextBlock
        {
            Text = text,
            TextWrapping = TextWrapping.Wrap,
            Style = (Style)Application.Current.Resources["SecondaryTextStyle"],
        };
        Appearance.TrackSecondary(t);
        return t;
    }

    private DataTemplate CreateWrappingComboTemplate() => (DataTemplate)Resources["DpWrappingComboTemplate"];

    private double DesiredComboWidth()
    {
        if (_combos.Count == 0) return SettingsCardLayout.BaseControlWidth;
        var probe = new TextBlock();
        var max = 0.0;
        foreach (var combo in _combos)
        {
            probe.FontSize = combo.FontSize > 0 ? combo.FontSize : Appearance.BaseSize;
            foreach (var item in combo.Items)
            {
                if (item is not string s || s.Length == 0) continue;
                probe.Text = s;
                probe.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
                max = Math.Max(max, probe.DesiredSize.Width + 56);
            }
        }
        return max;
    }

    private Border Card(UIElement left, FrameworkElement right, bool alignToggle = false)
    {
        var grid = new Grid { ColumnSpacing = 16 };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        // Same control column width on every card, so the controls line up; the label column takes the rest and wraps.
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(SettingsCardLayout.BaseControlWidth) });
        grid.Children.Add(left);
        Grid.SetColumn(right, 1);
        grid.Children.Add(right);
        _cardGrids.Add((grid, right, alignToggle));
        return new Border { Style = (Style)Resources["CardBorder"], Child = grid };
    }

    private static StackPanel TitleBlock(string title, string sub)
    {
        var p = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        p.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        p.Children.Add(Secondary(sub));
        return p;
    }

    private void AddReminder(string name, string what, string reason,
        Func<bool> isOn, Action<bool> setOn,
        int[] values, Func<int, string> label, int recommended,
        Func<int> get, Action<int> set, Func<bool> isDefault,
        bool custom = false, string? recommendedLabel = null)
    {
        var customOpen = false;
        string Label(int v) => label(v) + (v == recommended && recommendedLabel is null ? Loc.Get("Settings_RecommendedTag") : "");

        var toggle = new ToggleSwitch { OnContent = Loc.Get("Common_On"), OffContent = Loc.Get("Common_Off"), MinWidth = 0 };
        AutomationProperties.SetName(toggle, Loc.Format("Settings_ReminderOnOff", name));
        var combo = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, ItemTemplate = CreateWrappingComboTemplate() };
        _combos.Add(combo);
        AutomationProperties.SetName(combo, Loc.Format("Settings_Frequency", name));
        foreach (var v in values) combo.Items.Add(Label(v));
        if (custom) combo.Items.Add(Loc.Get("Settings_Custom"));
        var box = new NumberBox
        {
            Minimum = DeskPalSettings.MovementMin,
            Maximum = DeskPalSettings.MovementMax,
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact,
            Header = Loc.Get("Settings_CustomMinutesHeader"),
            Visibility = Visibility.Collapsed,
        };
        AutomationProperties.SetName(box, Loc.Format("Settings_CustomMinutesAccessible", name));

        var reset = new HyperlinkButton { Style = DpStyles.Link, Content = Loc.Get("Settings_Reset"), Padding = new Thickness(0), FontSize = 12, Visibility = Visibility.Collapsed };
        AutomationProperties.SetName(reset, Loc.Format("Settings_ResetAccessible", name));
        AutomationProperties.SetHelpText(reset, Loc.Format("Settings_ResetAccessible", name));
        ToolTipService.SetToolTip(reset, Loc.Format("Settings_ResetAccessible", name));

        var left = TitleBlock(Loc.Format("Settings_NameDash", name, what), reason);
        if (recommendedLabel is not null) left.Children.Add(Secondary(Loc.Format("Settings_RecommendedLine", recommendedLabel.ToLower(System.Globalization.CultureInfo.CurrentUICulture))));
        left.Children.Add(reset);
        var right = new StackPanel { Spacing = 6, HorizontalAlignment = HorizontalAlignment.Stretch };
        toggle.HorizontalAlignment = HorizontalAlignment.Right;
        right.Children.Add(toggle);
        right.Children.Add(combo);
        right.Children.Add(box);
        Root.Children.Add(Card(left, right));

        toggle.Toggled += (_, _) =>
        {
            if (_loading || toggle.IsOn == isOn()) return;
            setOn(toggle.IsOn);
            _hub.Commit(true);
        };
        // Only a change from what is shown saves; a late or repeated report of the same selection does not.
        int ShownIndex()
        {
            var index = Array.IndexOf(values, get());
            return custom && (index < 0 || customOpen) ? values.Length : index;
        }
        combo.SelectionChanged += (_, _) =>
        {
            if (!SettingsChoiceSave.ShouldSave(combo.SelectedIndex, ShownIndex(), true, _loading)) return;
            if (combo.SelectedIndex < values.Length)
            {
                customOpen = false;
                set(values[combo.SelectedIndex]);
            }
            else customOpen = true;
            _hub.Commit(true);
        };
        box.ValueChanged += (_, e) =>
        {
            if (_loading || double.IsNaN(e.NewValue)) return;
            var v = (int)Math.Clamp(e.NewValue, box.Minimum, box.Maximum);
            if (v == get()) return;
            set(v);
            _hub.Commit(true);
        };
        reset.Click += (_, _) =>
        {
            customOpen = false;
            setOn(true);
            set(recommended);
            if (recommendedLabel is not null) setOn(false);
            _hub.Commit(true);
        };

        _syncs.Add(() =>
        {
            var on = isOn();
            toggle.IsOn = on;
            combo.IsEnabled = on;
            var v = get();
            var index = Array.IndexOf(values, v);
            var showCustom = custom && (index < 0 || customOpen);
            combo.SelectedIndex = showCustom ? values.Length : index;
            box.Visibility = showCustom ? Visibility.Visible : Visibility.Collapsed;
            box.IsEnabled = on;
            box.Value = v;
            reset.Visibility = isDefault() ? Visibility.Collapsed : Visibility.Visible;
        });
    }

    // Daily goal in ml for the tray panel water ring; it sits right after the water reminder.
    private void AddWaterGoal()
    {
        var goals = DeskPalSettings.WaterGoalChoices;
        var combo = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, ItemTemplate = CreateWrappingComboTemplate() };
        _combos.Add(combo);
        AutomationProperties.SetName(combo, Loc.Get("Settings_WaterGoal"));
        foreach (var g in goals) combo.Items.Add(Loc.Format("Settings_WaterGoalMl", g) + (g == DeskPalSettings.RecommendedWaterGoalMl ? Loc.Get("Settings_RecommendedTag") : ""));
        combo.SelectionChanged += (_, _) =>
        {
            if (!SettingsChoiceSave.ShouldSave(combo.SelectedIndex, Math.Max(0, Array.IndexOf(goals, _s.WaterGoalMl)), true, _loading)) return;
            _s.WaterGoalMl = goals[combo.SelectedIndex];
            _hub.Commit(false);
        };
        _syncs.Add(() => combo.SelectedIndex = Math.Max(0, Array.IndexOf(goals, _s.WaterGoalMl)));
        Root.Children.Add(Card(TitleBlock(Loc.Get("Settings_WaterGoal"), Loc.Get("Settings_WaterGoalSub")), combo));
    }

    // Card or Windows notification. Without Windows notifications reminders always use the card: the choice is turned off
    // and one selectable line names the cause, with Copy details when there is a code.
    private void AddNudgeStyle()
    {
        var radios = AddChoice(Loc.Get("Settings_NudgeStyle"), Loc.Get("Settings_NudgeStyleSub"), [Loc.Get("Settings_Style_Card"), Loc.Get("Settings_Style_Toast")],
            () => _s.UseNudgeCard ? 0 : 1, i => { _s.UseNudgeCard = i == 0; _hub.Commit(false); }, out var content,
            () => NotificationAvailability.StyleChoiceEnabled(App.Notifications));
        var line = new TextBlock { TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
        AutomationProperties.SetAutomationId(line, "SettingsNotificationsStatus");
        AutomationProperties.SetLiveSetting(line, Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Polite);
        var copy = NoticeBar.CreateCopyDetailsButton("SettingsNotificationsCopyDetailsButton",
            () => ErrorDetails.Format(line.Text, line.Text, NotificationAvailability.Details(App.Notifications)));
        copy.HorizontalAlignment = HorizontalAlignment.Left;
        content.Children.Add(line);
        content.Children.Add(copy);
        _syncs.Add(() =>
        {
            var state = App.Notifications;
            var enabled = NotificationAvailability.StyleChoiceEnabled(state);
            line.Text = NotificationAvailability.StatusLine(state) is { } s ? Loc.Format(s.Key, s.Args) : "";
            line.Visibility = line.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            copy.Visibility = NotificationAvailability.Details(state) is not null ? Visibility.Visible : Visibility.Collapsed;
            radios.IsEnabled = enabled;
            if (!enabled) radios.SelectedIndex = 0; // what actually happens: the card
            ToolTipService.SetToolTip(radios, enabled ? null : line.Text);
            AutomationProperties.SetHelpText(radios, enabled ? "" : line.Text);
        });
    }

    private void AddChoice(string name, string sub, string[] options, Func<int> get, Action<int> set) =>
        AddChoice(name, sub, options, get, set, out _);

    // available: false while the choice is turned off; a selection shown then is never saved.
    private RadioButtons AddChoice(string name, string sub, string[] options, Func<int> get, Action<int> set, out StackPanel content, Func<bool>? available = null)
    {
        var radios = new RadioButtons { MaxColumns = Math.Min(options.Length, 3) };
        AutomationProperties.SetName(radios, name);
        foreach (var o in options) radios.Items.Add(new TextBlock { Text = o, TextWrapping = TextWrapping.Wrap });
        _choiceGroups.Add((radios, options.Length));
        // RadioButtons reports its first selection late, after the load guard is lifted: only a real change saves.
        radios.SelectionChanged += (_, _) =>
        {
            if (!SettingsChoiceSave.ShouldSave(radios.SelectedIndex, get(), available?.Invoke() ?? true, _loading)) return;
            set(radios.SelectedIndex);
        };
        _syncs.Add(() => radios.SelectedIndex = get());
        // Options can be long in some languages, so they sit under the label at full width instead of squeezing it.
        content = new StackPanel { Spacing = 10 };
        content.Children.Add(TitleBlock(name, sub));
        content.Children.Add(radios);
        Root.Children.Add(new Border { Style = (Style)Resources["CardBorder"], Child = content });
        return radios;
    }

    // status: one line under the text for a state that needs a reason; null while there is none.
    private ToggleSwitch AddSwitch(string name, string sub, Func<bool> get, Action<bool> set, Func<string?>? status = null, string? statusId = null)
    {
        var toggle = new ToggleSwitch { OnContent = Loc.Get("Common_On"), OffContent = Loc.Get("Common_Off"), MinWidth = 0 };
        AutomationProperties.SetName(toggle, name);
        toggle.Toggled += (_, _) =>
        {
            if (!_loading && toggle.IsOn != get()) set(toggle.IsOn);
        };
        _syncs.Add(() => toggle.IsOn = get());
        toggle.HorizontalAlignment = HorizontalAlignment.Right;
        var text = TitleBlock(name, sub);
        if (status is not null)
        {
            var line = new TextBlock { TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true, Margin = new Thickness(0, 4, 0, 0) };
            AutomationProperties.SetAutomationId(line, statusId ?? "");
            AutomationProperties.SetLiveSetting(line, Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Polite);
            _syncs.Add(() =>
            {
                line.Text = status() ?? "";
                line.Visibility = line.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            });
            text.Children.Add(line);
        }
        Root.Children.Add(Card(text, toggle, alignToggle: true));
        return toggle;
    }

    private void AddWorkingHours()
    {
        var start = new TimePicker { Header = Loc.Get("Settings_Start"), ClockIdentifier = "24HourClock", MinuteIncrement = 5 };
        var end = new TimePicker { Header = Loc.Get("Settings_End"), ClockIdentifier = "24HourClock", MinuteIncrement = 5 };
        AutomationProperties.SetName(start, Loc.Get("Settings_DayStart"));
        AutomationProperties.SetName(end, Loc.Get("Settings_DayEnd"));
        var times = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        times.Children.Add(start);
        times.Children.Add(end);
        _horizontalWrapPanels.Add(times);

        var days = new Grid { ColumnSpacing = 4, RowSpacing = 4 };
        for (var c = 0; c < Week.Length; c++) days.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        days.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        days.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var buttons = new List<ToggleButton>();
        for (var idx = 0; idx < Week.Length; idx++)
        {
            var d = Week[idx];
            var b = new ToggleButton
            {
                Content = System.Globalization.CultureInfo.CurrentUICulture.DateTimeFormat.GetAbbreviatedDayName(d),
                MinWidth = 0,
                Padding = new Thickness(4, 6, 4, 6),
                HorizontalAlignment = HorizontalAlignment.Stretch,
            };
            AutomationProperties.SetName(b, System.Globalization.CultureInfo.CurrentUICulture.DateTimeFormat.GetDayName(d));
            b.Click += (_, _) =>
            {
                if (_loading) return;
                _s.WorkingHours.Days = Week.Where((_, i) => buttons[i].IsChecked == true).ToArray();
                _hub.Commit(true);
            };
            Grid.SetColumn(b, idx);
            buttons.Add(b);
            days.Children.Add(b);
        }
        _dayGrids.Add((days, buttons));

        void TimeChanged()
        {
            if (_loading) return;
            var s = TimeOnly.FromTimeSpan(start.Time);
            var e = TimeOnly.FromTimeSpan(end.Time);
            if (s == _s.WorkingHours.Start && e == _s.WorkingHours.End) return;
            if (e > s)
            {
                _s.WorkingHours.Start = s;
                _s.WorkingHours.End = e;
                _hub.Commit(true);
            }
            else Sync();
        }
        start.TimeChanged += (_, _) => TimeChanged();
        end.TimeChanged += (_, _) => TimeChanged();

        _syncs.Add(() =>
        {
            start.Time = _s.WorkingHours.Start.ToTimeSpan();
            end.Time = _s.WorkingHours.End.ToTimeSpan();
            for (var i = 0; i < Week.Length; i++) buttons[i].IsChecked = Array.IndexOf(_s.WorkingHours.Days, Week[i]) >= 0;
        });

        var content = new StackPanel { Spacing = 10 };
        content.Children.Add(TitleBlock(Loc.Get("Settings_Section_WorkingHours"), Loc.Get("Settings_WorkingHoursSub")));
        content.Children.Add(times);
        content.Children.Add(days);
        Root.Children.Add(new Border { Style = (Style)Resources["CardBorder"], Child = content });

        // Only the working days and hours go back to their defaults; nothing else in the settings is touched.
        var reset = new Button { Content = new TextBlock { Text = Loc.Get("Settings_ResetHours"), TextWrapping = TextWrapping.Wrap }, Margin = new Thickness(0, 4, 0, 0) };
        AutomationProperties.SetName(reset, Loc.Get("Settings_ResetHoursAccessible"));
        ToolTipService.SetToolTip(reset, Loc.Get("Settings_ResetHoursTip"));
        AutomationProperties.SetHelpText(reset, Loc.Get("Settings_ResetHoursTip"));
        reset.Click += (_, _) =>
        {
            _s.WorkingHours = new WorkingHours();
            _hub.Commit(true, nameof(DeskPalSettings.WorkingHours));
        };
        _syncs.Add(() =>
        {
            var d = new WorkingHours();
            reset.IsEnabled = _s.WorkingHours.Start != d.Start || _s.WorkingHours.End != d.End
                || !_s.WorkingHours.Days.OrderBy(x => x).SequenceEqual(d.Days.OrderBy(x => x));
        });
        Root.Children.Add(reset);
    }
}
