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
    private bool _loading;
    private readonly Func<nint>? _windowHandle;

    public SettingsPage(SettingsHub hub, Func<nint>? windowHandle = null)
    {
        _hub = hub;
        _windowHandle = windowHandle;
        _s = hub.Settings;
        InitializeComponent();
        Build();
        BuildSections();
        Loaded += (_, _) =>
        {
            _hub.Changed -= Sync;
            _hub.Changed += Sync;
            Appearance.Applied -= RestyleCards;
            Appearance.Applied += RestyleCards;
            FeedbackHistory.Changed -= RefreshFeedbackHistory;
            FeedbackHistory.Changed += RefreshFeedbackHistory;
            Sync();
            RestyleCards();
        };
        Unloaded += (_, _) =>
        {
            _hub.Changed -= Sync;
            Appearance.Applied -= RestyleCards;
            FeedbackHistory.Changed -= RefreshFeedbackHistory;
        };
    }

    private void Sync()
    {
        _loading = true;
        try { foreach (var s in _syncs) s(); }
        finally { _loading = false; }
    }

    private void Build()
    {
        Root.Children.Add(new TextBlock { Text = Loc.Get("Settings_Title"), Style = (Style)Application.Current.Resources["TitleTextBlockStyle"] });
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

        var resetAll = new Button { Content = Loc.Get("Settings_ResetAll"), Margin = new Thickness(0, 4, 0, 0) };
        AutomationProperties.SetName(resetAll, Loc.Get("Settings_ResetAllAccessible"));
        ToolTipService.SetToolTip(resetAll, Loc.Get("Settings_ResetAllTip"));
        AutomationProperties.SetHelpText(resetAll, Loc.Get("Settings_ResetAllTip"));
        resetAll.Click += (_, _) =>
        {
            _s.ResetRemindersToRecommended();
            _hub.Commit(true);
        };
        Root.Children.Add(resetAll);

        Root.Children.Add(Header(Loc.Get("Settings_Section_WorkingHours")));
        AddWorkingHours();

        Root.Children.Add(Header(Loc.Get("Settings_Section_Appearance")));
        AddAppearance();
        AddChoice(Loc.Get("Settings_NudgeStyle"), Loc.Get("Settings_NudgeStyleSub"), [Loc.Get("Settings_Style_Card"), Loc.Get("Settings_Style_Toast")],
            () => _s.UseNudgeCard ? 0 : 1, i => { _s.UseNudgeCard = i == 0; _hub.Commit(false); });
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
        AddSwitch(Loc.Get("Settings_ShareEvents"), Loc.Get("Settings_ShareEventsSub"),
            () => _s.ShareEventsWithAutomationPortal, b => { _s.ShareEventsWithAutomationPortal = b; _hub.Commit(false); });
        AddSwitch(Loc.Get("Settings_AllowControl"), Loc.Get("Settings_AllowControlSub"),
            () => _s.AllowExternalControl, b => { _s.AllowExternalControl = b; _hub.Commit(false); });
        AddAutomationPortalCard();

        Root.Children.Add(Header(Loc.Get("Settings_Section_Privacy")));
        AddSwitch(Loc.Get("Settings_CrashReports"), Loc.Get("Settings_CrashReportsSub"),
            () => _s.CrashReports == CrashReportingMode.Always,
            b => { _s.CrashReports = b ? CrashReportingMode.Always : CrashReportingMode.Never; _hub.Commit(false); });

        Root.Children.Add(Header(Loc.Get("Feedback_SettingsSection")));
        AddFeedbackLearningCard();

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
    private readonly TextBlock _noMatch = new() { TextWrapping = TextWrapping.Wrap };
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
        clearSearch.Click += (_, _) => TickGuard.Run("settings-clear-search", () =>
        {
            Search.Text = "";
            ApplyFilter("");
            Search.Focus(FocusState.Programmatic);
        });
        _noMatchPanel.Children.Add(_noMatch);
        _noMatchPanel.Children.Add(clearSearch);
        Root.Children.Add(_noMatchPanel);

        foreach (var sec in _sections) Sections.Items.Add(sec.Name);
        Sections.ItemClick += (_, e) =>
        {
            var index = Sections.Items.IndexOf(e.ClickedItem);
            if (index >= 0) TickGuard.Run("settings-section", () => ScrollTo(_sections[index].Header));
        };
        Search.PlaceholderText = Loc.Get("Settings_Search");
        ToolTipService.SetToolTip(Search, Loc.Get("Settings_SearchTip"));
        AutomationProperties.SetName(Search, Loc.Get("Settings_Search"));
        AutomationProperties.SetHelpText(Search, Loc.Get("Settings_SearchTip"));
        AutomationProperties.SetAcceleratorKey(Search, "Ctrl+F");
        AutomationProperties.SetName(Sections, Loc.Get("Settings_SectionsAccessible"));
        Search.TextChanged += (_, _) => ApplyFilter(Search.Text);
        Search.QuerySubmitted += (_, _) => ApplyFilter(Search.Text);
        var find = new Microsoft.UI.Xaml.Input.KeyboardAccelerator { Key = Windows.System.VirtualKey.F, Modifiers = Windows.System.VirtualKeyModifiers.Control };
        find.Invoked += (_, e) => { e.Handled = true; Search.Focus(FocusState.Keyboard); };
        KeyboardAccelerators.Add(find);
        SizeChanged += (_, _) => SidePane.Width = Math.Min(210 + 14 * Math.Max(0, Appearance.TextStep), Math.Max(150, ActualWidth * 0.3));
    }

    // Scrolls to the section with this heading text (used by the tour's "Show me").
    public void ScrollToSection(string heading)
    {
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
            case ComboBox cb:
                sb.Append(AutomationProperties.GetName(cb)).Append(' ');
                foreach (var item in cb.Items) Collect(item, sb);
                return;
            case RadioButtons rb:
                sb.Append(AutomationProperties.GetName(rb)).Append(' ');
                foreach (var item in rb.Items) Collect(item, sb);
                return;
            case ContentControl cc: Collect(cc.Content, sb); sb.Append(AutomationProperties.GetName(cc)).Append(' '); return;
        }
    }

    // Theme, accent, material, corners, density, text size and motion. Each change saves and applies live through the hub.
    private void AddAppearance()
    {
        var a = _s.Appearance;
        void Pick<T>(string key, T[] values, Func<T> get, Action<T> set, string[] names) where T : struct, Enum
        {
            AddChoice(Loc.Get(key), Loc.Get(key + "Sub"), names, () => Math.Max(0, Array.IndexOf(values, get())),
                i => { set(values[i]); _hub.Commit(false); });
        }
        string[] Names(string prefix, params string[] ids) => ids.Select(id => Loc.Get(prefix + id)).ToArray();

        Pick("Appearance_Theme", [ThemeChoice.System, ThemeChoice.Light, ThemeChoice.Dark], () => a.Theme, v => a.Theme = v,
            Names("Appearance_Theme_", "System", "Light", "Dark"));
        Pick("Appearance_Accent", [AccentChoice.Windows, AccentChoice.Blue, AccentChoice.Teal, AccentChoice.Violet, AccentChoice.Rose, AccentChoice.Orange],
            () => a.Accent, v => a.Accent = v, Names("Appearance_Accent_", "Windows", "Blue", "Teal", "Violet", "Rose", "Orange"));
        Pick("Appearance_Material", [MaterialChoice.Mica, MaterialChoice.Acrylic, MaterialChoice.Solid], () => a.Material, v => a.Material = v,
            Names("Appearance_Material_", "Mica", "Acrylic", "Solid"));
        Pick("Appearance_Corners", [CornerChoice.Rounded, CornerChoice.Square, CornerChoice.ExtraRound], () => a.Corners, v => a.Corners = v,
            Names("Appearance_Corners_", "Rounded", "Square", "ExtraRound"));
        Pick("Appearance_Density", [DensityChoice.Standard, DensityChoice.Comfortable, DensityChoice.Compact], () => a.Density, v => a.Density = v,
            Names("Appearance_Density_", "Standard", "Comfortable", "Compact"));
        AddChoice(Loc.Get("Appearance_TextSize"), Loc.Get("Appearance_TextSizeSub"),
            Names("Appearance_TextSize_", "Smaller", "Default", "Large", "Larger", "Largest"),
            () => Math.Clamp(a.TextStep - AppearanceSettings.TextStepMin, 0, AppearanceSettings.TextStepMax - AppearanceSettings.TextStepMin),
            i => { a.TextStep = i + AppearanceSettings.TextStepMin; _hub.Commit(false); });
        Pick("Appearance_Motion", [MotionChoice.FollowWindows, MotionChoice.Reduced, MotionChoice.Off], () => a.Motion, v => a.Motion = v,
            Names("Appearance_Motion_", "FollowWindows", "Reduced", "Off"));

        // Only the Appearance values go back to their defaults; nothing else in the settings file is touched.
        var reset = new Button { Content = Loc.Get("Appearance_Reset"), Margin = new Thickness(0, 4, 0, 0) };
        AutomationProperties.SetName(reset, Loc.Get("Appearance_ResetAccessible"));
        ToolTipService.SetToolTip(reset, Loc.Get("Appearance_ResetTip"));
        AutomationProperties.SetHelpText(reset, Loc.Get("Appearance_ResetTip"));
        reset.Click += (_, _) =>
        {
            a.Reset();
            _hub.Commit(false);
        };
        _syncs.Add(() => reset.IsEnabled = !a.IsDefault);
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
            // The control column grows with the text step so combo text never clips.
            if (b.Child is Grid { ColumnDefinitions.Count: 2 } g)
                g.ColumnDefinitions[1].Width = new GridLength(ControlColumnWidth + 36 * Math.Max(0, Appearance.TextStep));
        }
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
        var open = new Button { Content = Loc.Get("Pro_SeeMore"), HorizontalAlignment = HorizontalAlignment.Right };
        open.Click += (_, _) => TickGuard.Run("settings-open-pro", Pro.ShowOffer);
        _syncs.Add(() => status.Text = ProPage.StatusText(Pro.State));
        Root.Children.Add(Card(title, open));
    }

    private string CurrentLanguage() => string.IsNullOrEmpty(_s.Language) ? Loc.ResolveWindowsLanguage() : _s.Language;

    private void AddLanguage()
    {
        var picker = new LanguagePicker(CurrentLanguage());
        picker.Chosen += language => _ = ConfirmSwitchAsync(picker, language);
        _syncs.Add(() => picker.Select(CurrentLanguage()));
        Root.Children.Add(new Border { Style = (Style)Resources["CardBorder"], Padding = new Thickness(8), Child = picker });
    }

    private async Task ConfirmSwitchAsync(LanguagePicker picker, LanguageInfo language)
    {
        var switchNow = false;
        try
        {
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = Loc.Format("Language_SwitchTitle", language.NativeName),
                Content = new TextBlock { Text = Loc.Get("Language_SwitchBody"), TextWrapping = TextWrapping.Wrap },
                PrimaryButtonText = Loc.Get("Language_SwitchButton"),
                CloseButtonText = Loc.Get("Language_CancelButton"),
                DefaultButton = ContentDialogButton.Primary,
            };
            switchNow = await dialog.ShowAsync() == ContentDialogResult.Primary;
        }
        catch (Exception ex) { Logger.Log("language dialog failed: " + ex.Message); }
        if (switchNow && _hub.ChangeLanguage is { } change) change(language.Tag, true);
        else picker.Select(CurrentLanguage());
    }

    private Button IconButton(string glyph, string label, string tip)
    {
        var b = new Button
        {
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                Children = { new FontIcon { Glyph = glyph, FontSize = 14 }, new TextBlock { Text = label } },
            },
        };
        ToolTipService.SetToolTip(b, tip);
        AutomationProperties.SetName(b, label);
        AutomationProperties.SetHelpText(b, tip);
        return b;
    }

    // Export writes a new file only; import parses and checks the whole file first, then goes through the hub's save.
    private void AddBackup()
    {
        var export = IconButton("\uEDE1", Loc.Get("Settings_Export"), Loc.Get("Settings_ExportTip"));
        var import = IconButton("\uE896", Loc.Get("Settings_Import"), Loc.Get("Settings_ImportTip"));
        var note = new InfoBar { IsOpen = false, IsClosable = true, Margin = new Thickness(0, 4, 0, 0) };
        void Say(InfoBarSeverity severity, string text) { note.Severity = severity; note.Message = text; note.IsOpen = true; }
        var busy = false;
        async Task Run(Func<Action<InfoBarSeverity, string>, Task> work, string what, InfoBarSeverity failSeverity, string failKey)
        {
            if (busy) return;
            busy = true;
            export.IsEnabled = import.IsEnabled = false;
            try { await work(Say); }
            catch (Exception ex) { Logger.Log($"settings {what} failed: " + ex.Message); Say(failSeverity, Loc.Get(failKey)); }
            finally { busy = false; export.IsEnabled = import.IsEnabled = true; }
        }
        export.Click += async (_, _) => await Run(ExportAsync, "export", InfoBarSeverity.Error, "Settings_ExportFailed");
        import.Click += async (_, _) => await Run(ImportAsync, "import", InfoBarSeverity.Warning, "Settings_ImportFailed");
        Root.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { export, import } });
        Root.Children.Add(note);
    }

    private async Task ExportAsync(Action<InfoBarSeverity, string> say)
    {
        var picker = new Windows.Storage.Pickers.FileSavePicker { SuggestedFileName = "DeskPal-settings" };
        picker.FileTypeChoices.Add(Loc.Get("Settings_FileType"), [".json"]);
        WinRT.Interop.InitializeWithWindow.Initialize(picker, _windowHandle!());
        var file = await picker.PickSaveFileAsync();
        if (file is null) return;
        // Places without a file system path (some cloud or library locations) cannot be written here.
        if (string.IsNullOrEmpty(file.Path)) { say(InfoBarSeverity.Error, Loc.Get("Settings_ExportFailed")); return; }
        var json = SettingsTransfer.Export(_s);
        var path = await Task.Run(() => SettingsTransfer.WriteExportFile(file.Path, json));
        say(InfoBarSeverity.Success, Loc.Format("Settings_ExportDone", Path.GetFileName(path)));
    }

    private async Task ImportAsync(Action<InfoBarSeverity, string> say)
    {
        var picker = new Windows.Storage.Pickers.FileOpenPicker();
        picker.FileTypeFilter.Add(".json");
        WinRT.Interop.InitializeWithWindow.Initialize(picker, _windowHandle!());
        var file = await picker.PickSingleFileAsync();
        if (file is null) return;
        if (string.IsNullOrEmpty(file.Path)) { say(InfoBarSeverity.Warning, Loc.Get("Settings_ImportFailed")); return; }
        var path = file.Path;
        var json = await Task.Run(async () =>
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            return await SettingsTransfer.ReadLimitedAsync(fs);
        });
        if (json is null || !SettingsTransfer.TryImport(json, _s, out var candidate, Pro.IsUnlocked))
        {
            say(InfoBarSeverity.Warning, Loc.Get("Settings_ImportBad"));
            return;
        }
        if (JsonFileStore.IsWriteProtected(AppData.SettingsPath)) { say(InfoBarSeverity.Warning, Loc.Get("Settings_ImportNotSaved")); return; }

        // The previous preferences go to a new app-owned file first; without it the import does not go ahead.
        var before = SettingsTransfer.Snapshot(_s);
        try { await Task.Run(() => SettingsTransfer.WriteBackup(AppData.SettingsPath, before, DateTime.Now)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Logger.Log("settings backup before import failed: " + ex.Message);
            say(InfoBarSeverity.Warning, Loc.Get("Settings_ImportNotSaved"));
            return;
        }

        var outcome = SettingsTransfer.Apply(_s, candidate, () => _hub.Commit(true), out var error, () => _hub.LastSaveSucceeded);
        if (error is not null) Logger.Log("settings import apply failed: " + error.Message);
        Sync();
        switch (outcome)
        {
            case ImportOutcome.Applied:
                say(InfoBarSeverity.Success, Loc.Get("Settings_ImportDoneKept"));
                await Task.Run(() => SettingsTransfer.PruneBackups(AppData.SettingsPath));
                break;
            case ImportOutcome.RollbackFailed: say(InfoBarSeverity.Warning, Loc.Get("Settings_ImportRollbackFailed")); break;
            case ImportOutcome.NotSaved: say(InfoBarSeverity.Warning, Loc.Get("Settings_ImportNotSaved")); break;
            default: say(InfoBarSeverity.Warning, Loc.Get("Settings_ImportFailed")); break;
        }
    }

    private Action? _refreshFeedbackHistory;

    private void RefreshFeedbackHistory() => DispatcherQueue.TryEnqueue(() => _refreshFeedbackHistory?.Invoke());

    private void AddFeedbackLearningCard()
    {
        var send = IconButton("\uED15", Loc.Get("SendFeedback"), Loc.Get("SendFeedbackTip"));
        send.Click += (_, _) => TickGuard.Run("settings-send-feedback", () =>
            FeedbackDialog.Show(XamlRoot, _hub, _windowHandle?.Invoke() ?? 0, "settings"));

        var clear = IconButton("\uE74D", Loc.Get("Feedback_ClearHistory"), Loc.Get("Feedback_ClearHistory_Tip"));
        clear.Click += (_, _) => TickGuard.Run("settings-clear-feedback", () => FeedbackHistory.Clear());

        var actions = new Grid { ColumnSpacing = 8 };
        actions.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        actions.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(send, 0);
        Grid.SetColumn(clear, 1);
        actions.Children.Add(send);
        actions.Children.Add(clear);

        var historyHeader = new TextBlock
        {
            Text = Loc.Get("Feedback_HistoryHeader"),
            FontWeight = FontWeights.SemiBold,
        };
        var list = new StackPanel { Spacing = 6 };

        var content = new StackPanel { Spacing = 10 };
        content.Children.Add(actions);
        content.Children.Add(historyHeader);
        content.Children.Add(list);
        Root.Children.Add(new Border { Style = (Style)Resources["CardBorder"], Child = content });

        void Render()
        {
            list.Children.Clear();
            var entries = FeedbackHistory.Load();
            clear.IsEnabled = entries.Count > 0;
            if (entries.Count == 0)
            {
                list.Children.Add(Secondary(Loc.Get("Feedback_HistoryEmpty")));
                return;
            }

            foreach (var entry in entries.Take(10))
            {
                var typeLabel = entry.Type switch
                {
                    FeedbackType.Problem => Loc.Get("Feedback_Type_Problem"),
                    FeedbackType.Praise => Loc.Get("Feedback_Type_Praise"),
                    _ => Loc.Get("Feedback_Type_Idea"),
                };
                var statusLabel = Loc.Get(entry.SentToDeveloper ? "Feedback_StatusSent" : "Feedback_StatusLocal");
                var meta = Secondary(Loc.Format("Feedback_HistoryMeta",
                    typeLabel,
                    entry.TimestampUtc.ToLocalTime().ToString("g", System.Globalization.CultureInfo.CurrentCulture),
                    statusLabel));
                var body = new TextBlock
                {
                    Text = entry.Message,
                    TextWrapping = TextWrapping.Wrap,
                };
                var row = new StackPanel { Spacing = 2 };
                row.Children.Add(meta);
                row.Children.Add(body);
                list.Children.Add(row);
            }
        }

        _refreshFeedbackHistory = Render;
        _syncs.Add(Render);
    }

    private void AddTourCard()
    {
        var button = new Button
        {
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                Children = { new FontIcon { Glyph = "\uE82F", FontSize = 14 }, new TextBlock { Text = Loc.Get("Tour_Open") } },
            },
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        ToolTipService.SetToolTip(button, Loc.Get("Tour_Open_Tip"));
        AutomationProperties.SetHelpText(button, Loc.Get("Tour_Open_Tip"));
        button.Click += (_, _) => TickGuard.Run("settings-tour", () => TourWindow.Open());
        Root.Children.Add(Card(TitleBlock(Loc.Get("Tour_Open"), Loc.Get("Settings_TourSub")), button));
    }

    private void AddAutomationPortalCard()
    {
        var content = new StackPanel { Spacing = 8 };
        content.Children.Add(TitleBlock(Loc.Get("Settings_AppsAllowed"), Loc.Get("Settings_AppsAllowedSub")));
        var list = new StackPanel { Spacing = 4 };
        content.Children.Add(list);
        var skipped = Secondary("");
        content.Children.Add(skipped);
        // Package and registry detection can be slow: the row stays hidden until the background check has the answer.
        var link = new HyperlinkButton { Padding = new Thickness(0), Visibility = Visibility.Collapsed };
        link.Click += (_, _) => TickGuard.Run("open-automation-portal", AutomationPortalLink.OpenOrGet);
        content.Children.Add(link);
        Root.Children.Add(new Border { Style = (Style)Resources["CardBorder"], Child = content });

        var dq = DispatcherQueue;
        _ = Task.Run(() =>
        {
            var installed = AutomationPortalLink.IsInstalled();
            dq.TryEnqueue(() =>
            {
                link.Content = Loc.Get(installed ? "Settings_OpenPortal" : "Settings_GetPortal");
                link.Visibility = Visibility.Visible;
            });
        });

        _syncs.Add(() =>
        {
            list.Children.Clear();
            if (_s.ApprovedControlApps.Count == 0) list.Children.Add(Secondary(Loc.Get("Settings_None")));
            foreach (var app in _s.ApprovedControlApps.ToList())
            {
                var row = new Grid { ColumnSpacing = 12 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var name = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                name.Children.Add(new TextBlock { Text = DeskPal.Core.Integration.CallerInfo.DisplayNameFor(app) });
                var path = Secondary(app);
                path.TextWrapping = TextWrapping.NoWrap;
                path.TextTrimming = TextTrimming.CharacterEllipsis;
                name.Children.Add(path);
                var remove = new Button { Content = Loc.Get("Settings_Remove") };
                AutomationProperties.SetName(remove, Loc.Format("Settings_RemoveAccessible", DeskPal.Core.Integration.CallerInfo.DisplayNameFor(app)));
                remove.Click += (_, _) =>
                {
                    _s.ApprovedControlApps.RemoveAll(a => string.Equals(a, app, StringComparison.OrdinalIgnoreCase));
                    _hub.Commit(false);
                };
                Grid.SetColumn(remove, 1);
                row.Children.Add(name);
                row.Children.Add(remove);
                list.Children.Add(row);
            }
            var n = _hub.Link?.EventsSkippedToday ?? 0;
            skipped.Text = n == 1 ? Loc.Get("Settings_SkippedOne")
                : Loc.Format("Settings_SkippedMany", n);
            skipped.Visibility = _s.ShareEventsWithAutomationPortal || n > 0 ? Visibility.Visible : Visibility.Collapsed;
        });
    }

    private static TextBlock Header(string text) => new()
    {
        Text = text,
        Margin = new Thickness(0, 14, 0, 2),
        FontWeight = FontWeights.SemiBold,
        FontSize = 16,
    };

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

    private const double ControlColumnWidth = 340;

    private Border Card(UIElement left, UIElement right)
    {
        var grid = new Grid { ColumnSpacing = 16 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        // Same control column width on every card, so the controls line up; the label column takes the rest and wraps.
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(ControlColumnWidth) });
        grid.Children.Add(left);
        Grid.SetColumn((FrameworkElement)right, 1);
        grid.Children.Add(right);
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
        var combo = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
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

        var reset = new HyperlinkButton { Content = Loc.Get("Settings_Reset"), Padding = new Thickness(0), FontSize = 12, Visibility = Visibility.Collapsed };
        AutomationProperties.SetName(reset, Loc.Format("Settings_ResetAccessible", name));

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
            if (_loading) return;
            setOn(toggle.IsOn);
            _hub.Commit(true);
        };
        combo.SelectionChanged += (_, _) =>
        {
            if (_loading || combo.SelectedIndex < 0) return;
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
            set((int)Math.Clamp(e.NewValue, box.Minimum, box.Maximum));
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
        var combo = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetName(combo, Loc.Get("Settings_WaterGoal"));
        foreach (var g in goals) combo.Items.Add(Loc.Format("Settings_WaterGoalMl", g) + (g == DeskPalSettings.RecommendedWaterGoalMl ? Loc.Get("Settings_RecommendedTag") : ""));
        combo.SelectionChanged += (_, _) =>
        {
            if (_loading || combo.SelectedIndex < 0) return;
            _s.WaterGoalMl = goals[combo.SelectedIndex];
            _hub.Commit(false);
        };
        _syncs.Add(() => combo.SelectedIndex = Math.Max(0, Array.IndexOf(goals, _s.WaterGoalMl)));
        Root.Children.Add(Card(TitleBlock(Loc.Get("Settings_WaterGoal"), Loc.Get("Settings_WaterGoalSub")), combo));
    }

    private void AddChoice(string name, string sub, string[] options, Func<int> get, Action<int> set)
    {
        var radios = new RadioButtons { MaxColumns = Math.Min(options.Length, 3) };
        AutomationProperties.SetName(radios, name);
        foreach (var o in options) radios.Items.Add(o);
        radios.SelectionChanged += (_, _) =>
        {
            if (_loading || radios.SelectedIndex < 0) return;
            set(radios.SelectedIndex);
        };
        _syncs.Add(() => radios.SelectedIndex = get());
        // Options can be long in some languages, so they sit under the label at full width instead of squeezing it.
        var content = new StackPanel { Spacing = 10 };
        content.Children.Add(TitleBlock(name, sub));
        content.Children.Add(radios);
        Root.Children.Add(new Border { Style = (Style)Resources["CardBorder"], Child = content });
    }

    private void AddSwitch(string name, string sub, Func<bool> get, Action<bool> set)
    {
        var toggle = new ToggleSwitch { OnContent = Loc.Get("Common_On"), OffContent = Loc.Get("Common_Off"), MinWidth = 0 };
        AutomationProperties.SetName(toggle, name);
        toggle.Toggled += (_, _) =>
        {
            if (!_loading) set(toggle.IsOn);
        };
        _syncs.Add(() => toggle.IsOn = get());
        toggle.HorizontalAlignment = HorizontalAlignment.Right;
        Root.Children.Add(Card(TitleBlock(name, sub), toggle));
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

        var days = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        var buttons = new List<ToggleButton>();
        foreach (var d in Week)
        {
            var b = new ToggleButton { Content = System.Globalization.CultureInfo.CurrentUICulture.DateTimeFormat.GetAbbreviatedDayName(d), MinWidth = 48 };
            AutomationProperties.SetName(b, System.Globalization.CultureInfo.CurrentUICulture.DateTimeFormat.GetDayName(d));
            b.Click += (_, _) =>
            {
                if (_loading) return;
                _s.WorkingHours.Days = Week.Where((_, i) => buttons[i].IsChecked == true).ToArray();
                _hub.Commit(true);
            };
            buttons.Add(b);
            days.Children.Add(b);
        }

        void TimeChanged()
        {
            if (_loading) return;
            var s = TimeOnly.FromTimeSpan(start.Time);
            var e = TimeOnly.FromTimeSpan(end.Time);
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
        var reset = new Button { Content = Loc.Get("Settings_ResetHours"), Margin = new Thickness(0, 4, 0, 0) };
        AutomationProperties.SetName(reset, Loc.Get("Settings_ResetHoursAccessible"));
        ToolTipService.SetToolTip(reset, Loc.Get("Settings_ResetHoursTip"));
        reset.Click += (_, _) =>
        {
            _s.WorkingHours = new WorkingHours();
            _hub.Commit(true);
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
