using System.Drawing;
using System.Windows.Input;
using System.Security.Principal;
using DeskPal.Core;
using DeskPal.Core.Integration;
using H.NotifyIcon;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.AppNotifications;
using Microsoft.Windows.AppNotifications.Builder;
using Portal.Shell.Flyouts;

namespace DeskPal;

public partial class App : Application
{
    private const string ToastTag = "nudge";
    private static Mutex? _instanceMutex;

    private DispatcherQueue _dq = null!;
    private DeskPalSettings _settings = new();
    private SettingsFile _settingsFile = null!;
    private StateFile _stateFile = null!;
    private NudgeScheduler _scheduler = null!;
    private ICommandRouter _router = null!;
    private readonly IBusyStateProvider _busy = new ShellBusyStateProvider();
    private TaskbarIcon? _tray;
    private NudgeCardWindow? _card;
    private EyeCuePillWindow? _pill;
    private MainWindow? _main;
    private MainWindowUi _ui = new();
    private SettingsHub _hub = null!;
    private ProLicence? _pro;
    private bool _mainHooked;
    private SettingsWindow? _settingsWindow;
    private CallMonitor _calls = null!;
    private AutomationPortalLink? _link;
    private Icon? _baseIcon;
    private TrayIcons? _icons;
    private TrayAnimator? _anim;
    private TrayCreateCoordinator<TaskbarIcon>? _trayCreator;
    private DispatcherQueueTimer? _trayRetryTimer;
    private Action? _pendingTrayRetry;
    private int _walkNudges;
    private DispatcherQueueTimer? _debugTrayTimer;
    private DispatcherQueueTimer? _debugPanelTimer;
    private QuickPanelWindow? _quick;
    private TrayMenuWindow? _menu;
    private long _lastDoubleClickTick;
    private DispatcherQueueTimer? _toastTimer;
    private Guid? _toastNudgeId;
    private DispatcherQueueTimer? _tickTimer;
    private DispatcherQueueTimer? _busyTimer;
    private DispatcherQueueTimer? _debugEyeTimer;
    private DispatcherQueueTimer? _debugNudgeTimer;
    private DispatcherQueueTimer? _debugApprovalTimer;
    private ApprovalCardWindow? _debugApprovalCard;
    private DispatcherQueueTimer? _debugCrashTimer;
    private DispatcherQueueTimer? _testQuitTimer;
    private readonly List<DispatcherQueueTimer> _debugBloopTimers = [];
    private readonly CancellationTokenSource _shutdownCts = new();
    private bool _shuttingDown;

    public App()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            LogCrash("domain unhandled (terminating=" + e.IsTerminating + ")", e.ExceptionObject as Exception,
                source: "AppDomain.UnhandledException", handled: !e.IsTerminating);
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            LogCrash("unobserved task", e.Exception, source: "TaskScheduler.UnobservedTaskException", handled: true);
            e.SetObserved();
        };

        // --offscreen without a throwaway data folder under the temp folder is refused before anything is read or written.
        if (AppData.OffscreenRequest is { Requested: true, Allowed: false })
            Environment.Exit(OffscreenMode.ExitRefused);
        var sid = WindowsIdentity.GetCurrent().User?.Value ?? Environment.UserName;
        var mutexName = "DeskPal-" + sid + (AppData.OffScreen ? OffscreenMode.InstanceSuffix(AppData.Dir) : AppData.DebugSettings ? "-debug-settings" : AppData.DebugMain ? "-debug-main" : AppData.DebugQuickPanel ? "-debug-quickpanel" : AppData.DebugTrayMenu ? "-debug-traymenu" : AppData.IsDebugRun ? "-debug" : "");
        _instanceMutex = AppRestart.AcquireMutex(mutexName, out var created);
        if (!created)
        {
            var arg = PackagedApp.StartLinkArg();
            if (arg is not null) DeskPalProtocol.ForwardToRunning(DeskPalLink.Parse(arg));
            Environment.Exit(0);
        }
        InitializeComponent();
        UnhandledException += OnUiUnhandledException;
    }

    private static void OnUiUnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
    {
        // A throwing UI event handler should not take the tray app down; corrupt-state exceptions still crash.
        var handled = e.Exception is not (OutOfMemoryException or AccessViolationException
            or System.Runtime.InteropServices.SEHException or InvalidProgramException);
        LogCrash("ui unhandled", e.Exception, e.Message, "Application.UnhandledException", handled);
        e.Handled = handled;
    }

    private static void LogCrash(string kind, Exception? ex, string? message = null, string? source = null, bool handled = true)
    {
        if (ex is null)
        {
            Logger.Log($"CRASH {kind}: {message}");
            return;
        }
        Logger.Log($"CRASH {kind}: {ex.GetType().FullName}: {ex.Message}{Environment.NewLine}{ex}");
        if (source is not null) CrashReporting.CaptureCrash(ex, source, handled);
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        // A tray app: closing the setup wizard or the keep-language prompt (the only windows open) must not end the process.
        DispatcherShutdownMode = DispatcherShutdownMode.OnExplicitShutdown;
        _dq = DispatcherQueue.GetForCurrentThread();
        _settingsFile = new SettingsFile(AppData.SettingsPath, TimeProvider.System);
        _settings = _settingsFile.Load();
        if (_settingsFile.IsNewerVersion)
            Logger.Log($"settings file is from a newer Desk Pal (version {_settingsFile.FileVersion}); running on defaults, never saving over it; copy: {_settingsFile.BackupPath ?? _settingsFile.BackupError}");
        if (AppData.OffScreen) OffscreenMode.ApplyLook(_settings.Appearance, Environment.GetEnvironmentVariable(OffscreenMode.ThemeVariable));
        if (JsonFileStore.IsWriteProtected(AppData.SettingsPath) && !_settingsFile.IsNewerVersion) Logger.Log("settings file could not be read; running on defaults and not saving over it");
        if (!_settingsFile.IsUnreadable && !_settingsFile.IsNewerVersion && _settings.Migrate())
        {
            try { _settingsFile.Save(_settings); }
            catch (Exception ex) { Logger.Log("settings save failed: " + ex.Message); }
        }
        // An unconfirmed language switch that ran out of time (or was cut short by a crash or a close) goes back before any text is shown.
        if (!_settingsFile.IsUnreadable && !_settingsFile.IsNewerVersion)
        {
            var revert = LanguageRevert.Evaluate(_settings, DateTimeOffset.Now);
            if (revert.Action == RevertAction.RevertNow)
            {
                LanguageRevert.Revert(_settings);
                try { _settingsFile.Save(_settings); }
                catch (Exception ex) { Logger.Log("settings save failed: " + ex.Message); }
            }
        }
        // The pipeline check always sends: it only runs in the debug data root, with a test exception.
        Loc.Apply(_settings.Language);
        CrashReporting.Apply(EffectiveCrashMode());
        StoreClickMarker.Configure(Path.Combine(AppData.Dir, "logs"));
        if (StoreClickMarker.ConsumeIncomplete() is { } incompleteStoreMarker)
        {
            Logger.Log("incomplete store call from previous run: " + incompleteStoreMarker);
            CrashReporting.StoreBreadcrumb("incomplete-previous-store-call");
        }
        _stateFile = new StateFile(AppData.StatePath, TimeProvider.System);
        var state = _stateFile.Load();
        if (_stateFile.IsNewerVersion)
            Logger.Log($"state file is from a newer Desk Pal (version {_stateFile.FileVersion}); never saving over it; copy: {_stateFile.BackupPath ?? _stateFile.BackupError}");
        if (_stateFile.IsUnreadable) Logger.Log("state file could not be read; running on defaults and not saving over it");
        if (_stateFile.DamagedKeptAs is { } damaged) Logger.Log($"state file was damaged and kept as {damaged}; backup used: {_stateFile.BackupUsed}");
        _ui = state.Ui ??= new MainWindowUi();
        if (_stateFile.IsNewerVersion || _stateFile.IsUnreadable || _stateFile.DamagedKeptAs is not null)
        {
            // There was a state file, so this is not a first run: the setup must not start again and save its choices over the settings.
            _ui.FirstRunShown = true;
            if (string.IsNullOrEmpty(_ui.WhatsNewSeen)) _ui.WhatsNewSeen = AppVersion;
        }
        _scheduler = new NudgeScheduler(TimeProvider.System, _settings, state);
        _router = _scheduler;
        _hub = new SettingsHub(_settings, _scheduler, _settingsFile, _stateFile);
        _hub.SaveFailed += again => _dq.TryEnqueue(() => ShowSaveFailedNotice(again));
        StartPro();
        _hub.ChangeLanguage = ChangeLanguage;
        _hub.RetryTray = RetryTrayIconCreation;
        _hub.RestartApp = () => Shutdown(true, []);
        _hub.HasPendingRestore = HasPendingRestoreFiles;
        _hub.RestorePending = RestoreUnsavedChanges;
        BloopSounds.Attach(_hub, _scheduler);
        Looks.Attach(_hub);
        Appearance.Attach(_settings);
        _hub.Changed += Appearance.Apply;
        _hub.Changed += OnSettingsChanged;
        _calls = new CallMonitor(new RegistryCallDetector(), _scheduler, TimeProvider.System);
        _scheduler.Event += e => _dq.TryEnqueue(() => OnSchedulerEvent(e));
        // A test run never talks to the real Automation Portal.
        if (!AppData.OffScreen)
        {
            try
            {
                _link = new AutomationPortalLink(_dq, _hub, _scheduler);
                _hub.Link = _link;
                _link.OpenPage = (page, _) => OpenMain(page);
                _link.Start();
            }
            catch (Exception ex)
            {
                Logger.Log("automation portal link failed: " + ex.Message);
                CrashReporting.CaptureCrash(ex, "AutomationPortalLink", handled: true);
            }
        }

        RegisterNotifications();

        _icons = new TrayIcons();
        StartTrayIconCreation();

        _tickTimer = _dq.CreateTimer();
        _tickTimer.Interval = TimeSpan.FromSeconds(5);
        _tickTimer.Tick += (_, _) => TickGuard.Run("scheduler", () => { _scheduler.Tick(); _link?.Tick(); _pro?.Reevaluate(); CheckTrialNotice(); UpdateTray(); });
        _tickTimer.Start();
        if (!AppData.IsDebugRun) OfferRestore();
        _stateFile.StatusChanged += () => _dq.TryEnqueue(ShowStateNotice);
        ShowStateNotice();

        _busyTimer = _dq.CreateTimer();
        _busyTimer.Interval = TimeSpan.FromSeconds(30);
        _busyTimer.Tick += (_, _) => TickGuard.Run("busy", () => { CheckBusy(); ReloadSettingsIfReadable(); if (_statePending || _stateFile.IsUnreadable) SaveState(); });
        _busyTimer.Start();
        CheckBusy();

        UpdateTray();
        Logger.Log("started");
        _ = RefreshProAsync(force: true);
        TourWindow.Configure(OpenMainPage);
        StartDebugTriggers();
        if (!AppData.OffScreen) DeskPalProtocol.RegisterInBackground();
        HandleStartLink();
    }

    // Launched with a deskpal: link and no copy running: show the page. Only "open" does anything; other links open Home.
    private void HandleStartLink()
    {
        var arg = PackagedApp.StartLinkArg();
        if (arg is null) return;
        var link = DeskPalLink.Parse(arg);
        if (!link.Supported) Logger.Log("unsupported link");
        OpenMain(link.Page);
    }

    private void StartDebugTriggers()
    {
        if (AppData.DebugSettings) OpenSettings();
        if (AppData.DebugMain || AppData.OffScreen) OpenMain(AppData.DebugPage);
        else if (!_ui.FirstRunShown) ShowWizard();
        if (AppData.DebugTour >= 0) TourWindow.Open(AppData.DebugTour);
        ShowKeepLanguagePrompt();
        MaybeShowWhatsNew();
        if (AppData.DebugEyeCue)
        {
            _debugEyeTimer = _dq.CreateTimer();
            _debugEyeTimer.Interval = TimeSpan.FromSeconds(3);
            _debugEyeTimer.Tick += (t, _) => TickGuard.Run("debug-eye", () =>
            {
                if (t.Interval != TimeSpan.FromSeconds(40))
                {
                    t.Stop();
                    t.Interval = TimeSpan.FromSeconds(40);
                    t.Start();
                }
                Logger.Log("debug eye cue");
                ShowEyeCue();
            });
            _debugEyeTimer.Start();
        }
        if (AppData.DebugCrash)
        {
            var crashTimer = _dq.CreateTimer();
            crashTimer.IsRepeating = false;
            crashTimer.Interval = TimeSpan.FromSeconds(3);
            // An exception escaping a dispatcher timer callback fails fast before Application.UnhandledException is raised,
            // so the test exception is caught here and goes through the same logging and reporting as a UI one.
            crashTimer.Tick += (_, _) => TickGuard.Run("debug-crash", () =>
            {
                try { throw new InvalidOperationException("Desk Pal crash report test"); }
                catch (Exception ex) { LogCrash("ui unhandled (debug test)", ex, null, "Application.UnhandledException", handled: true); }
            });
            crashTimer.Start();
            _debugCrashTimer = crashTimer;
        }
        if (AppData.DebugTray && _icons is not null)
        {
            var loops = _icons.LoopNames.ToArray();
            var next = 0;
            _debugTrayTimer = _dq.CreateTimer();
            _debugTrayTimer.Interval = TimeSpan.FromSeconds(4);
            _debugTrayTimer.Tick += (_, _) => TickGuard.Run("debug-tray", () =>
            {
                var loop = loops[next++ % loops.Length];
                Logger.Log("debug tray loop " + loop);
                _anim?.Play(loop, 4000, force: true);
            });
            _debugTrayTimer.Start();
        }
        if (AppData.DebugQuickPanel || AppData.DebugTrayMenu)
        {
            _debugPanelTimer = _dq.CreateTimer();
            _debugPanelTimer.IsRepeating = false;
            _debugPanelTimer.Interval = TimeSpan.FromSeconds(2);
            _debugPanelTimer.Tick += (_, _) => TickGuard.Run("debug-panel", () =>
            {
                if (AppData.DebugQuickPanel) ShowQuick();
                else ShowMenu();
                if (AppData.DebugQuickPanel && (AppData.DebugBloopDrag || AppData.DebugBloopActivate)) DebugBloopDrag();
            });
            _debugPanelTimer.Start();
        }
        if (AppData.DebugNudge)
        {
            _debugNudgeTimer = _dq.CreateTimer();
            _debugNudgeTimer.IsRepeating = false;
            _debugNudgeTimer.Interval = TimeSpan.FromSeconds(3);
            _debugNudgeTimer.Tick += (_, _) => TickGuard.Run("debug-nudge", () =>
            {
                var ok = _router.Execute(new TestNudgeCommand());
                Logger.Log("debug nudge " + (ok ? "requested" : "refused"));
            });
            _debugNudgeTimer.Start();
        }
        if (AppData.DebugApproval)
        {
            _debugApprovalTimer = _dq.CreateTimer();
            _debugApprovalTimer.IsRepeating = false;
            _debugApprovalTimer.Interval = TimeSpan.FromSeconds(2);
            _debugApprovalTimer.Tick += (_, _) => TickGuard.Run("debug-approval", () =>
            {
                // The answer is deliberately dropped: nothing is recorded, the card just closes.
                _debugApprovalCard = new ApprovalCardWindow();
                _debugApprovalCard.Answered += _ => TickGuard.Run("debug-approval-close", () => _debugApprovalCard?.Quit());
                _debugApprovalCard.Ask("Test app", "Test.Package_abc");
                Logger.Log("debug approval card shown");
            });
            _debugApprovalTimer.Start();
        }
        if (AppData.OffScreen && AppData.OffscreenQuitAfter is { } quitAfter)
        {
            _testQuitTimer = _dq.CreateTimer();
            _testQuitTimer.IsRepeating = false;
            _testQuitTimer.Interval = quitAfter;
            _testQuitTimer.Tick += (_, _) => TickGuard.Run("offscreen-test-quit", () =>
            {
                Logger.Log("offscreen test quit");
                ExitApp();
            });
            _testQuitTimer.Start();
        }
    }

    private void SetStyle(string style)
    {
        _settings.AvatarStyle = style;
        _hub.Commit(false);
    }

    private CrashReportingMode EffectiveCrashMode() =>
        AppData.OffScreen ? CrashReportingMode.Never : AppData.DebugCrash ? CrashReportingMode.Always : _settings.CrashReports;

    // A settings file that was locked at start: tried every 30 seconds, when Settings opens and when Desk Pal closes.
    private void ReloadSettingsIfReadable()
    {
        if (!_settingsRestored) _hub.ResumeSettings();
    }

    // On the way out: changes that are only in memory get up to a second more to reach the file.
    private void SaveSettingsForTheLastTime()
    {
        if (_settingsRestored) return; // the restored file must stay as it is
        ReloadSettingsIfReadable();
        for (var i = 0; i < 5 && _settingsFile.IsUnreadable; i++)
        {
            Thread.Sleep(200);
            ReloadSettingsIfReadable();
        }
        if (_settingsFile.IsUnreadable) Logger.Log("settings file still could not be read; changes of this run are not saved");
    }

    // On sends reports as they happen; off is Never, which keeps and sends nothing.
    private void ToggleCrashReports() => _hub.ChooseCrashReports(on: _settings.CrashReports != CrashReportingMode.Always);

    private void ToggleAnimateTray()
    {
        _settings.AnimateTray = !_settings.AnimateTray;
        _hub.Commit(false);
    }

    // Runs after every settings change, whether it came from the tray menu or the settings page.
    private void OnSettingsChanged()
    {
        // On the way to the restart the restored file counts, not the settings of this run: only off is still carried out.
        if (_restoring && EffectiveCrashMode() != CrashReportingMode.Never) return;
        if (!_settings.AnimateTray) _anim?.Stop();
        CrashReporting.ApplyInBackground(EffectiveCrashMode());
        UpdateTray();
        RemoveRestoreToastWithItsOffer();
    }

    private void OpenSettings()
    {
        _dq.TryEnqueue(() =>
        {
            if (_shuttingDown || OffscreenGate.Blocked("settings window")) return;
            ReloadSettingsIfReadable();
            try
            {
                _settingsWindow ??= new SettingsWindow(_hub);
                _settingsWindow.ShowSettings();
            }
            catch (Exception ex)
            {
                Logger.Log("settings window failed: " + ex.Message);
            }
        });
    }

    private bool IsPausedUntilTomorrow() =>
        _scheduler.ManualHold is { } h && h.Until.Date > TimeProvider.System.GetLocalNow().Date;

    private void CheckBusy()
    {
        // Calls and Do Not Disturb on the machine running a capture must not change what the app shows.
        if (AppData.OffScreen) return;
        BusyKind busy;
        try { busy = _busy.Kind(); }
        catch { busy = BusyKind.None; }
        _calls.Poll();
        var until = TimeProvider.System.GetLocalNow().AddSeconds(75);
        if (busy == BusyKind.DoNotDisturb) _scheduler.StartHold(NudgeScheduler.DndSource, Loc.Get("Hold_Dnd"), until);
        else _scheduler.EndHold(NudgeScheduler.DndSource);
        if (busy == BusyKind.FullScreen) _scheduler.StartHold(NudgeScheduler.FullScreenSource, Loc.Get("Hold_FullScreen"), until);
        else _scheduler.EndHold(NudgeScheduler.FullScreenSource);
    }

    private void StartTrayIconCreation()
    {
        // A test run never puts an icon in the owner's notification area.
        if (AppData.OffScreen) return;
        var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "deskpal.ico");
        TaskbarIcon CreateAttempt(int attempt)
        {
            var icon = new Icon(iconPath);
            var tray = new TaskbarIcon
            {
                ToolTipText = Loc.Get("App_TrayTooltip"),
                Icon = icon,
                NoLeftClickDelay = true,
                LeftClickCommand = new ActionCommand(() => _dq.TryEnqueue(() => TickGuard.Run("tray-left-click", OnTrayLeftClick))),
                DoubleClickCommand = new ActionCommand(() => _dq.TryEnqueue(() => TickGuard.Run("tray-double-click", OnTrayDoubleClick))),
                RightClickCommand = new ActionCommand(() => _dq.TryEnqueue(() => TickGuard.Run("tray-right-click", OnTrayRightClick))),
            };
            if (AppData.IsDebugRun || attempt >= 2) tray.Id = Guid.NewGuid();
            try
            {
                tray.ForceCreate();
                return tray;
            }
            catch
            {
                try { tray.Dispose(); } catch { }
                try { icon.Dispose(); } catch { }
                throw;
            }
        }

        _trayCreator = new TrayCreateCoordinator<TaskbarIcon>(
            CreateAttempt,
            AttachTray,
            ScheduleTrayRetry,
            onAttemptFailed: (ex, attempt) => Logger.Log($"tray icon create attempt {attempt + 1} failed: {ex.Message}"),
            onExhausted: (ex, attempts) =>
            {
                Logger.Log($"tray icon create exhausted after {attempts} attempts: {ex.Message}");
                // No taskbar window at all (hidden desktop, Explorer not running) is the machine's state, not a defect: log only.
                // The coordinator keeps retrying quietly, so the icon appears once a taskbar exists.
                if (TaskbarExists()) CrashReporting.CaptureCrash(ex, "TrayIcon.ForceCreate", handled: true);
                _dq.TryEnqueue(() =>
                {
                    if (_shuttingDown) return;
                    _hub.SetTrayStatus(created: false, failed: true, error: $"{ex.GetType().Name}: {ex.Message} ({attempts})");
                    ShowTrayFailedNotice();
                    if (!AppData.DebugQuickPanel && !AppData.DebugTrayMenu && !AppData.DebugSettings
                        && _main is not { AppWindow.IsVisible: true } && _wizard is null)
                        OpenMain("home");
                });
            },
            options: new TrayCreationOptions(slowRetryInterval: TimeSpan.FromSeconds(30)));
        _trayCreator.Start();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern IntPtr FindWindowW(string lpClassName, string? lpWindowName);

    private static bool TaskbarExists()
    {
        try { return FindWindowW("Shell_TrayWnd", null) != IntPtr.Zero; }
        catch { return true; }
    }

    private void RetryTrayIconCreation()
    {
        if (_shuttingDown || _tray is not null) return;
        _trayCreator?.Cancel();
        _pendingTrayRetry = null;
        _trayRetryTimer?.Stop();
        _hub.SetTrayStatus(created: false, failed: false);
        StartTrayIconCreation();
    }

    private void ShowTrayFailedNotice()
    {
        try
        {
            var toast = new AppNotificationBuilder()
                .AddArgument("action", "open-main")
                .AddText(Loc.Get("Home_TrayFailed_Title"))
                .AddText(Loc.Get("Home_TrayFailed_Body"))
                .AddButton(new AppNotificationButton(Loc.Get("Common_Retry")).AddArgument("action", "retry-tray"))
                .AddButton(new AppNotificationButton(Loc.Get("Tray_Open")).AddArgument("action", "open-main"))
                .BuildNotification();
            toast.Tag = "tray-failed";
            toast.Group = "tray-failed";
            ShowToast(toast);
        }
        catch (Exception ex) { Logger.Log("tray failed notice failed: " + ex.Message); }
    }

    private void ScheduleTrayRetry(TimeSpan delay, Action retry)
    {
        if (_shuttingDown) return;
        _pendingTrayRetry = retry;
        if (_trayRetryTimer is null)
        {
            _trayRetryTimer = _dq.CreateTimer();
            _trayRetryTimer.IsRepeating = false;
            _trayRetryTimer.Tick += (_, _) => TickGuard.Run("tray-retry", () =>
            {
                if (_shuttingDown) return;
                var next = _pendingTrayRetry;
                _pendingTrayRetry = null;
                next?.Invoke();
            });
        }
        _trayRetryTimer.Stop();
        _trayRetryTimer.Interval = delay;
        _trayRetryTimer.Start();
    }

    private void AttachTray(TaskbarIcon tray)
    {
        if (_shuttingDown)
        {
            try { tray.Dispose(); } catch { }
            return;
        }
        if (!_dq.HasThreadAccess)
        {
            _dq.TryEnqueue(() => AttachTray(tray));
            return;
        }
        if (_shuttingDown)
        {
            try { tray.Dispose(); } catch { }
            return;
        }
        _tray = tray;
        _baseIcon ??= tray.Icon;
        _icons ??= new TrayIcons();
        _anim ??= new TrayAnimator(_dq, _tray, _icons,
            () => _settings.AnimateTray,
            () => !_scheduler.IsWorkingTime(TimeProvider.System.GetLocalNow()) || IsPausedUntilTomorrow(),
            () => _scheduler.Holds.Any(h => h.Source is NudgeScheduler.DndSource or NudgeScheduler.FullScreenSource));
        _hub.SetTrayStatus(created: true, failed: false);
        UpdateTray();
    }

    private void UpdateTray()
    {
        if (_shuttingDown) return;
        if (_quick?.IsOpen == true) _quick.Refresh();
        if (_menu?.IsOpen == true) _menu.Refresh();
        if (_tray is null) return;
        var now = TimeProvider.System.GetLocalNow();
        // The tooltip says what the day state says, in the region's time format.
        var day = HomeInfo.Day(_scheduler, _settings, now);
        var text = day.Kind == DayKind.Running && _scheduler.NextDue is { } next
            ? Loc.Format("Tray_Tooltip_Next", HomeInfo.KindName(next.Kind), RegionTime.Short(next.At))
            : day.Kind == DayKind.Running ? Loc.Get("App_TrayTooltip") : HomeInfo.StatusLine(day, now);
        // The notification area shows at most 127 characters.
        if (text.Length > 120) text = text[..119] + "…";
        try { _tray.ToolTipText = text; }
        catch (Exception ex) { Logger.Log("tray tooltip update failed: " + ex.Message); }
        _icons?.SyncTint();
        _anim?.Refresh();
    }

    private void OnSchedulerEvent(SchedulerEvent e)
    {
        if (_shuttingDown) return;
        Logger.Log($"{e.Type} {e.Nudge?.Title ?? e.Hold?.Source}");
        if (OffscreenGate.Blocked("scheduler pop-up " + e.Type)) return;
        switch (e.Type)
        {
            case SchedulerEventType.EyeCue:
                ShowEyeCue();
                SaveState();
                return;
            case SchedulerEventType.NudgeShown:
                _pill?.Dismiss();
                _anim?.Stop();
                if (e.Nudge is not null)
                {
                    _anim?.Play(LoopFor(e.Nudge), 10_000);
                    PresentAsync(e.Nudge);
                }
                return;
            case SchedulerEventType.NudgeDone:
                _anim?.Play("celebrate", 3000);
                _card?.CelebrateThenHide();
                ClearToast();
                break;
            case SchedulerEventType.NudgeSkipped:
            case SchedulerEventType.NudgeSnoozed:
                _card?.HideCard();
                ClearToast();
                break;
        }
        SaveState();
        UpdateTray();
    }

    private string LoopFor(Nudge nudge)
    {
        if (nudge.IsLongCall) return "jumps";
        if (nudge.Kinds.Contains(NudgeKind.Walk)) return ++_walkNudges % 2 == 0 ? "fresh-air" : "walk";
        if (nudge.Kinds.Contains(NudgeKind.Water)) return "drink";
        if (nudge.Kinds.Contains(NudgeKind.Stretch)) return "stretch";
        if (nudge.Kinds.Contains(NudgeKind.Eyes)) return "eyes";
        return "fresh-air";
    }

    private void SaveState()
    {
        if (_keepStateFile) return;
        try
        {
            LoadStateAgain();
            if (_stateFile.IsUnreadable) return; // the timer tries again; the counts stay in memory until then
            _stateFile.Save(StateNow()); // keeps a newer file as it is; the main window's status line says so
            _statePending = false;
            RemoveRestoreToastWithItsOffer();
        }
        catch (Exception ex)
        {
            _statePending = true; // tried again by the 30 second timer
            Logger.Log("state save failed: " + ex.Message);
        }
    }

    private DeskPalState StateNow()
    {
        var snapshot = _scheduler.Snapshot();
        snapshot.Ui = _ui;
        return snapshot;
    }

    // True while breaks of this run are only in memory. A newer file is never written, so nothing waits for it.
    private bool StateUnsaved => !_stateFile.IsNewerVersion && (_statePending || _stateFile.IsUnreadable);

    // On the way out, with the windows gone already: breaks that are only in memory get up to a second more to reach the file.
    private void SaveStateForTheLastTime()
    {
        if (_keepStateFile) return; // the restored file, or the one with an offer, must stay as it is
        SaveState();
        for (var i = 0; i < 5 && (_statePending || _stateFile.IsUnreadable); i++)
        {
            Thread.Sleep(200);
            SaveState();
        }
        if (_statePending || _stateFile.IsUnreadable) Logger.Log("state file still could not be written; the breaks of this run are lost");
    }

    private bool _statePending;
    private bool _stateNoticeShown;

    // A state file that was locked at start is tried again before each save; what was counted since is added to it.
    private void LoadStateAgain()
    {
        if (_keepStateFile || _stateFile.TryLoadAgain() is not { } saved) return;
        Logger.Log("state file could be read after all; newer version: " + _stateFile.IsNewerVersion);
        _scheduler.Adopt(saved);
        if (saved.Ui is { } ui) _ui.TakeFrom(ui);
        // The notice said the file could not be opened; a newer file has its own line and gets its own notice.
        if (_stateNoticeShown && !AppData.OffScreen)
        {
            _stateNoticeShown = false;
            _card?.WithdrawNotice();
            if (s_notifications.ToastsAvailable)
            {
                try { _ = AppNotificationManager.Default.RemoveByTagAndGroupAsync("state-notice", "state-notice"); }
                catch (Exception ex) { Logger.Log("state notice not removed: " + ex.Message); }
            }
        }
        UpdateTray();
    }

    // One quiet notice per run when the streaks file is not used or not saved: most runs never open the main window, where the
    // status line is. The text is the same line.
    private void ShowStateNotice()
    {
        if (_stateNoticeShown || _restoring || AppData.OffScreen || _shuttingDown || _stateFile.StatusLine() is not { } line) return;
        _stateNoticeShown = true;
        ShowDataNotice(Loc.Get("Home_StreakHeader.Text"), Loc.Format(line.Key, line.Args), "state-notice");
    }

    // A notice about the user's own data, with the way to the data folder.
    private void ShowDataNotice(string title, string text, string tag)
    {
        // Without Windows notifications the notice appears in Desk Pal's own card rather than being dropped.
        if (NotificationAvailability.DataNoticeInApp(s_notifications))
        {
            try
            {
                EnsureCard().ShowNotice(new NudgeCardWindow.Notice(
                    title, text,
                    Loc.Get("About_DataFolder"), Loc.Get("About_DataFolder_Tip"),
                    () => _ = OffscreenGate.OpenDataFolder()));
                Logger.Log(tag + " shown in the card");
            }
            catch (Exception ex) { Logger.Log(tag + " card failed: " + ex.Message); }
            return;
        }
        try
        {
            var toast = new AppNotificationBuilder()
                .AddArgument("action", "open-main")
                .AddText(title)
                .AddText(text)
                .AddButton(new AppNotificationButton(Loc.Get("About_DataFolder")).AddArgument("action", "open-data-folder"))
                .BuildNotification();
            toast.Tag = tag;
            toast.Group = tag;
            ShowToast(toast);
        }
        catch (Exception ex) { Logger.Log(tag + " failed: " + ex.Message); }
    }

    private async void PresentAsync(Nudge nudge)
    {
        // Without Windows notifications the reminder appears in Desk Pal's own card, whatever the chosen style.
        if (NotificationAvailability.UseInAppCard(_settings.UseNudgeCard, s_notifications))
        {
            try
            {
                await ShowCardAsync(nudge);
                return;
            }
            catch (Exception ex)
            {
                Logger.Log("card failed, using toast: " + ex.Message);
            }
        }
        await ShowToastAsync(nudge);
    }

    private Task ShowCardAsync(Nudge nudge)
    {
        if (_shuttingDown) return Task.CompletedTask;
        return EnsureCard().ShowNudgeAsync(nudge, AppData.Debug3D ? "3d" : _settings.AvatarStyle);
    }

    private NudgeCardWindow EnsureCard()
    {
        if (_card is null)
        {
            _card = new NudgeCardWindow(_router)
            {
                HideSeconds = () => _settings.HideNudgeSeconds,
            };
            _card.Expired += id =>
            {
                Logger.Log("card auto-hidden");
                _scheduler.Expire(id);
            };
        }
        return _card;
    }

    private async Task ShowToastAsync(Nudge nudge)
    {
        try
        {
            await AppNotificationManager.Default.RemoveByTagAndGroupAsync(ToastTag, ToastTag);
            var id = nudge.Id.ToString();
            var builder = new AppNotificationBuilder()
                .AddArgument("action", "open")
                .AddArgument("id", id)
                .AddText(nudge.Title)
                .AddText(nudge.Message);
            if (nudge.Instruction is not null) builder.AddText(nudge.Instruction);
            var toast = builder
                .AddButton(new AppNotificationButton(Loc.Get("Toast_Start")).SetButtonStyle(AppNotificationButtonStyle.Success).AddArgument("action", "start").AddArgument("id", id))
                .AddButton(new AppNotificationButton(Loc.Get("Toast_Snooze10")).AddArgument("action", "snooze").AddArgument("id", id))
                .AddButton(new AppNotificationButton(Loc.Get("Toast_Skip")).AddArgument("action", "skip").AddArgument("id", id))
                .BuildNotification();
            toast.Tag = ToastTag;
            toast.Group = ToastTag;
            toast.Expiration = DateTimeOffset.Now.AddMinutes(10);
            ShowToast(toast);
            ArmToastTimer(nudge.Id);
        }
        catch (Exception ex)
        {
            Logger.Log("toast failed: " + ex.Message);
        }
    }

    // An ignored toast must not leave the scheduler waiting on it forever.
    private void ArmToastTimer(Guid id)
    {
        _toastNudgeId = id;
        _toastTimer ??= _dq.CreateTimer();
        _toastTimer.Stop();
        _toastTimer.IsRepeating = false;
        _toastTimer.Interval = TimeSpan.FromMinutes(10);
        _toastTimer.Tick -= OnToastExpired;
        _toastTimer.Tick += OnToastExpired;
        _toastTimer.Start();
    }

    private void OnToastExpired(DispatcherQueueTimer sender, object args) =>
        TickGuard.Run("toast-expiry", ToastExpired);

    private void ToastExpired()
    {
        if (_toastNudgeId is { } id && _card?.CurrentId != id)
        {
            Logger.Log("toast expired");
            _scheduler.Expire(id);
        }
        ClearToast();
    }

    private void ClearToast()
    {
        _toastTimer?.Stop();
        if (_toastNudgeId is null) return;
        _toastNudgeId = null;
        _ = RemoveToastAsync();
    }

    private static async Task RemoveToastAsync(string tag = ToastTag)
    {
        try { await AppNotificationManager.Default.RemoveByTagAndGroupAsync(tag, tag); }
        catch (Exception ex) { Logger.Log("toast remove failed: " + ex.Message); }
    }

    private async void OpenCardFor(Guid? id)
    {
        if (_scheduler.Current is not { } nudge || (id is not null && id != nudge.Id)) return;
        try
        {
            await ShowCardAsync(nudge);
            ClearToast();
        }
        catch (Exception ex)
        {
            Logger.Log("card failed from toast: " + ex.Message);
        }
    }

    private void OnNotificationInvoked(AppNotificationManager sender, AppNotificationActivatedEventArgs args)
    {
        var action = args.Arguments.TryGetValue("action", out var a) ? a : "";
        Guid? id = args.Arguments.TryGetValue("id", out var raw) && Guid.TryParse(raw, out var g) ? g : null;
        Logger.Log($"toast action: {action}");
        switch (action)
        {
            case "open":
            case "start":
                _dq.TryEnqueue(() => OpenCardFor(id));
                break;
            case "pro":
                _dq.TryEnqueue(() => OpenMain("pro"));
                break;
            case "restore":
                _dq.TryEnqueue(RestoreUnsavedChanges);
                break;
            case "retry-tray":
                _dq.TryEnqueue(RetryTrayIconCreation);
                break;
            case "retry-save":
                _dq.TryEnqueue(() => _hub.RetrySave());
                break;
            case "open-data-folder":
                _dq.TryEnqueue(() => _ = OffscreenGate.OpenDataFolder());
                break;
            case "open-main":
                _dq.TryEnqueue(() => OpenMain(null));
                break;
            case "snooze":
                _dq.TryEnqueue(() => _router.Execute(new SnoozeCommand(id)));
                break;
            case "skip":
                _dq.TryEnqueue(() => _router.Execute(new SkipCommand(id)));
                break;
        }
    }

    private void ShowEyeCue()
    {
        if (_shuttingDown || OffscreenGate.Blocked("eye cue")) return;
        try
        {
            if (_pill is null)
            {
                _pill = new EyeCuePillWindow();
                _pill.Finished += clicked =>
                {
                    Logger.Log(clicked ? "eye cue clicked" : "eye cue faded");
                    _anim?.Stop();
                };
            }
            _pill.ShowCue();
            _anim?.Play("eyes", 20_000);
        }
        catch (Exception ex)
        {
            Logger.Log("eye cue failed: " + ex.Message);
        }
    }

    private TrayContext PanelContext() =>
        new(_scheduler, _hub, ShowEyeCue, OpenMain, SetStyle, ToggleAnimateTray, ToggleCrashReports, ExitApp, SaveState);

    // The quick panel opens on the first click; a double-click hides it again and opens the main window.
    private void OnTrayLeftClick()
    {
        if (_shuttingDown) return;
        if (Environment.TickCount64 - _lastDoubleClickTick < GetDoubleClickTime() + 250) return;
        if (_quick is not null)
        {
            switch (_quick.HandleTrayClick())
            {
                case TrayClickAction.Hide:
                    _quick.HidePanel();
                    return;
                case TrayClickAction.SuppressReopen:
                    return;
            }
        }
        ShowQuick();
    }

    private void OnTrayDoubleClick()
    {
        if (_shuttingDown) return;
        _lastDoubleClickTick = Environment.TickCount64;
        _quick?.HidePanel();
        _menu?.HidePanel();
        OpenMain();
    }

    private void OnTrayRightClick()
    {
        if (_shuttingDown) return;
        if (_menu is not null)
        {
            switch (_menu.HandleTrayClick())
            {
                case TrayClickAction.Hide:
                    _menu.HidePanel();
                    return;
                case TrayClickAction.SuppressReopen:
                    return;
            }
        }
        ShowMenu();
    }

    private void ShowQuick()
    {
        if (_shuttingDown || OffscreenGate.Blocked("quick panel")) return;
        try
        {
            _quick ??= new QuickPanelWindow(PanelContext());
            _menu?.HidePanel();
            var anchor = TrayAnchor.Get(_tray?.Id ?? Guid.Empty);
            if (AppData.IsDebugRun) Logger.Log($"quick panel anchor {anchor}");
            _quick.ShowPanel(anchor);
        }
        catch (Exception ex) { Logger.Log("quick panel failed: " + ex.Message); }
    }

    // Debug: 3 s after the panel opens, pull Bloop up and left; with --debug-bloop-exit, close the panel 1.6 s later
    // while Bloop is still away.
    private void DebugBloopDrag()
    {
        void After(double seconds, string name, Action action)
        {
            var timer = _dq.CreateTimer();
            timer.IsRepeating = false;
            timer.Interval = TimeSpan.FromSeconds(seconds);
            _debugBloopTimers.Add(timer);
            timer.Tick += (_, _) => { timer.Stop(); _debugBloopTimers.Remove(timer); TickGuard.Run(name, action); };
            timer.Start();
        }
        if (AppData.DebugBloopActivate)
        {
            After(2, "debug-bloop-activate", () => _quick?.DebugActivateBloop());
            After(3, "debug-bloop-check", () => Logger.Log($"bloop activate check: panel open = {_quick?.IsOpen}"));
            After(6, "debug-bloop-check2", () => Logger.Log($"bloop activate check later: panel open = {_quick?.IsOpen}"));
        }
        if (!AppData.DebugBloopDrag) return;
        After(3, "debug-bloop-drag", () => _quick?.DebugDragBloop(new System.Numerics.Vector2(-420, -260)));
        if (AppData.DebugBloopExit) After(4.6, "debug-bloop-exit", () => _quick?.HidePanel());
    }

    private void ShowMenu()
    {
        if (_shuttingDown || OffscreenGate.Blocked("tray menu")) return;
        try
        {
            _menu ??= new TrayMenuWindow(PanelContext());
            _quick?.HidePanel();
            var anchor = TrayAnchor.Get(_tray?.Id ?? Guid.Empty);
            if (AppData.IsDebugRun) Logger.Log($"tray menu anchor {anchor}");
            _menu.ShowPanel(anchor);
        }
        catch (Exception ex) { Logger.Log("tray menu failed: " + ex.Message); }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetDoubleClickTime();

    // Desk Pal Evolution (Pro): the licence lives in settings.json (trial start + cached Store answer) and is saved through
    // the hub like any other setting. Checked at startup, when the main window is activated and after a purchase.
    private void StartPro()
    {
        _pro = new ProLicence(_settings.Pro, new WindowsProStore(MainWindowHandle), TimeProvider.System,
            () => _hub.Commit(false), forceOwned: AppData.DebugPro);
        Pro.Attach(_pro);
        Pro.OpenPage = () => OpenMain("pro");
        // Gated views follow the hub, so a Pro change refreshes them like a settings change (nothing is saved here).
        Pro.Changed += () => _hub.RaiseChanged();
    }

    // One heads-up on the trial's last day. The flag is saved first, so a failed save skips the toast instead of repeating it.
    private void CheckTrialNotice()
    {
        if (_pro is not { EndingToastDue: true } pro || !pro.MarkEndingToastShown()) return;
        try
        {
            var toast = new AppNotificationBuilder()
                .AddArgument("action", "pro")
                .AddText(Loc.Get("Pro_Toast_Title"))
                .AddText(Loc.Get("Pro_Toast_Body"))
                .AddButton(new AppNotificationButton(Loc.Get("Pro_Toast_Button")).AddArgument("action", "pro"))
                .BuildNotification();
            toast.Tag = "trial";
            toast.Group = "trial";
            toast.Expiration = DateTimeOffset.Now.AddHours(20);
            ShowToast(toast);
        }
        catch (Exception ex) { Logger.Log("trial toast failed: " + ex.Message); }
    }

    private bool _saveNoticeShown;
    private bool _restoring;
    // The restored settings are in the file: this run must not write it any more.
    private bool _settingsRestored;
    // The same for a state file that was on offer, also when it could not be restored: it is offered again after the restart.
    private bool _keepStateFile;

    // One quiet notice per run when the settings file cannot be written, so changes are not lost without a word.
    // Switching crash reports off is worth telling again: at the next start they would be on.
    private void ShowSaveFailedNotice(bool again)
    {
        if (_restoring || (_saveNoticeShown && !again)) return;
        _saveNoticeShown = true;
        try
        {
            var toast = new AppNotificationBuilder()
                .AddArgument("action", "open-main")
                .AddText(Loc.Get("SaveBlocked_Title"))
                .AddText(Loc.Get("SaveBlocked_Body"))
                .AddButton(new AppNotificationButton(Loc.Get("Common_Retry")).AddArgument("action", "retry-save"))
                .AddButton(new AppNotificationButton(Loc.Get("About_DataFolder")).AddArgument("action", "open-data-folder"))
                .BuildNotification();
            toast.Tag = "save-blocked";
            toast.Group = "save-blocked";
            ShowToast(toast);
        }
        catch (Exception ex) { Logger.Log("save notice failed: " + ex.Message); }
    }

    // A settings or state file from a newer Desk Pal is never replaced, not even by a temp file: its temps are not offered.
    private string? SettingsTempToRestore() => _settingsFile.CheckNewer() ? null : JsonFileStore.FindNewerTemp<DeskPalSettings>(AppData.SettingsPath);

    private string? StateTempToRestore() => _stateFile.CheckNewer() ? null : JsonFileStore.FindNewerTemp<DeskPalState>(AppData.StatePath);

    // The offer that the last failed Restore left behind: its text goes when the offer changes or is gone.
    private (string? Settings, string? State) _failedOffer;

    private bool HasPendingRestoreFiles()
    {
        if (AppData.IsDebugRun) return false;
        var offer = (SettingsTempToRestore(), StateTempToRestore());
        if (offer != _failedOffer) _hub.RestoreFailed = null;
        return offer is not (null, null);
    }

    // A save that never finished can leave its temp file behind with newer data. Offer to restore it (nothing happens until the user agrees).
    private void OfferRestore()
    {
        try
        {
            var found = SettingsTempToRestore() is not null
                        || StateTempToRestore() is not null;
            if (!found)
            {
                RemoveRestoreToast(); // one from an earlier run may still be in the notification centre
                return;
            }
            Logger.Log("newer unsaved data found; offering restore");
            var toast = new AppNotificationBuilder()
                .AddArgument("action", "restore")
                .AddText(Loc.Get("Restore_Title"))
                .AddText(Loc.Get("Restore_Body"))
                .AddButton(new AppNotificationButton(Loc.Get("Restore_Button")).AddArgument("action", "restore"))
                .BuildNotification();
            toast.Tag = RestoreTag;
            toast.Group = RestoreTag;
            ShowToast(toast);
            _restoreToastShown = true;
        }
        catch (Exception ex) { Logger.Log("restore offer failed: " + ex.Message); }
    }

    private const string RestoreTag = "restore";
    private bool _restoreToastShown;

    // A save makes the file newer than its offer. The toast goes with the last offer, so its button is never there without one.
    private void RemoveRestoreToastWithItsOffer()
    {
        if (!_restoreToastShown || SettingsTempToRestore() is not null || StateTempToRestore() is not null) return;
        RemoveRestoreToast();
    }

    private void RemoveRestoreToast()
    {
        _restoreToastShown = false;
        if (s_notifications.ToastsAvailable) _ = RemoveToastAsync(RestoreTag);
    }

    // The previous files become .bak copies (nothing is deleted). A restored file is not written again while Desk Pal restarts.
    private void RestoreUnsavedChanges()
    {
        if (_restoring || _shuttingDown) return;
        var s = SettingsTempToRestore();
        var t = StateTempToRestore();
        if (s is null && t is null)
        {
            // Nothing to restore any more: no restart, and the toast and the bar on Home go.
            RemoveRestoreToast();
            _hub.RaiseChanged();
            return;
        }
        var result = RestoreResult.NothingRestored;
        _restoring = true;
        try
        {
            result = SettingsRestore.Run(
                new RestoreFile(
                    s is null ? null : () => SettingsRestore.WithSavesBlocked(AppData.SettingsPath, () => SettingsRestore.FromTemp(AppData.SettingsPath, s, _settings)),
                    Unsaved: () => !_settingsFile.IsNewerVersion && _hub.SaveBlocked,
                    Save: SaveSettingsBeforeRestore,
                    KeepLive: () => SettingsRestore.KeepLive(AppData.SettingsPath, _settings)),
                new RestoreFile(
                    t is null ? null : () => SettingsRestore.WithSavesBlocked(AppData.StatePath, () => JsonFileStore.RestoreFromTemp<DeskPalState>(AppData.StatePath, t)),
                    Unsaved: () => StateUnsaved,
                    Save: () => { SaveState(); return !StateUnsaved; },
                    KeepLive: () => SettingsRestore.KeepLive(AppData.StatePath, StateNow())),
                choiceAtRisk: () => !_settingsFile.IsNewerVersion && SettingsRestore.NextStartMayTurnReportsOn(AppData.SettingsPath, _settings));
        }
        finally { _restoring = result == RestoreResult.Restart; }
        Logger.Log("restore unsaved changes: " + result);
        if (result == RestoreResult.Restart)
        {
            _keepStateFile = t is not null;
            if (s is not null)
            {
                _settingsRestored = true;
                // The restored choice counts from now on: what still waits must not go out on the way to the restart.
                if (new SettingsFile(AppData.SettingsPath, TimeProvider.System).Load().CrashReports == CrashReportingMode.Never)
                {
                    _settings.CrashReports = CrashReportingMode.Never;
                    CrashReporting.TurnOff();
                }
                JsonFileStore.BlockWrites(AppData.SettingsPath);
            }
            Shutdown(true, []);
            return;
        }
        var failure = new RestoreFailure(result, AppData.SettingsPath, AppData.StatePath, settingsOffered: s is not null);
        _failedOffer = (SettingsTempToRestore(), StateTempToRestore());
        _hub.RestoreFailed = failure;
        _hub.RaiseChanged(); // Home says it in the restore bar; a change that came in meanwhile is carried out now
        ShowDataNotice(Loc.Get("Restore_Button"), Loc.Format(failure.Key, failure.Args), "restore-failed");
    }

    private bool SaveSettingsBeforeRestore()
    {
        if (!_hub.ResumeSettings()) _hub.Commit(reminders: false);
        return !_hub.SaveBlocked;
    }

    private async Task RefreshProAsync(bool force)
    {
        try { if (_pro is not null && !_shuttingDown) await _pro.RefreshAsync(force, _shutdownCts.Token); }
        catch (OperationCanceledException) when (_shuttingDown) { }
        catch (Exception ex) { Logger.Log("pro refresh failed: " + ex.Message); }
    }

    private static NotificationRegistration s_notifications = NotificationRegistration.NotYet;

    // What Settings shows about Windows notifications.
    internal static NotificationRegistration Notifications => s_notifications;

    // Its own step: if Windows notifications cannot be set up, the rest of the start (tray, timers, reminders) still runs,
    // and reminders appear in Desk Pal's own card instead.
    private void RegisterNotifications()
    {
        // A test copy (its own data root) registers nothing, so no registration outlives it.
        if (!NotificationRegistrationPolicy.ShouldRegister(AppData.OffScreen, AppData.TestDataRoot))
        {
            s_notifications = NotificationRegistration.TestCopy;
            if (!AppData.OffScreen) Logger.Log("notifications: not registered in a test copy");
            return;
        }
        AppNotificationManager? manager = null;
        try
        {
            manager = AppNotificationManager.Default;
            manager.NotificationInvoked += OnNotificationInvoked;
            manager.Register();
            s_notifications = NotificationRegistration.Registered;
        }
        catch (Exception ex)
        {
            try { if (manager is not null) manager.NotificationInvoked -= OnNotificationInvoked; }
            catch (Exception inner) { Logger.Log("notifications: unsubscribe failed: " + ErrorDetails.Describe(inner)); }
            var what = ErrorDetails.Describe(ex);
            s_notifications = NotificationRegistration.Failed(ex.HResult, what);
            Logger.Log("notifications: register failed, reminders stay in Desk Pal: " + what);
            CrashReporting.CaptureCrash(ex, "NotificationRegister", handled: true);
        }
    }

    private static void ShowToast(AppNotification toast)
    {
        if (OffscreenGate.Blocked("toast")) return;
        if (!s_notifications.ToastsAvailable)
        {
            Logger.Log("notifications: toast skipped, not registered");
            return;
        }
        AppNotificationManager.Default.Show(toast);
    }

    private nint MainWindowHandle() => _main is null ? 0 : WinRT.Interop.WindowNative.GetWindowHandle(_main);

    private void OpenMain(string? page = null)
    {
        _dq.TryEnqueue(() =>
        {
            if (_shuttingDown) return;
            try
            {
                Logger.Log("open main window");
                _main ??= new MainWindow(
                    new MainContext(_scheduler, _hub, tag => _main?.Navigate(tag), ShowEyeCue, SaveState, _ui),
                    _ui, SaveState, ShowStillHereToast, ExitApp);
                if (!_mainHooked)
                {
                    _mainHooked = true;
                    _main.Activated += (_, e) =>
                    {
                        if (e.WindowActivationState != WindowActivationState.Deactivated) _ = RefreshProAsync(force: false);
                    };
                    if (AppData.IsDebugRun && (s_debugShowTrayMenuMsg != 0 || s_debugShowPaletteMsg != 0))
                    {
                        var hwnd = MainWindowHandle();
                        if (hwnd != 0)
                        {
                            SetWindowSubclass(hwnd, s_debugMainProc, new UIntPtr(201), IntPtr.Zero);
                            _main.Closed += (_, _) => RemoveWindowSubclass(hwnd, s_debugMainProc, new UIntPtr(201));
                        }
                    }
                }
                _main.ShowMain(page);
            }
            catch (Exception ex)
            {
                Logger.Log("main window failed: " + ex.Message);
            }
        });
    }

    private static void ShowStillHereToast()
    {
        try
        {
            ShowToast(new AppNotificationBuilder().AddText(Loc.Get("Toast_StillHere")).BuildNotification());
        }
        catch (Exception ex)
        {
            Logger.Log("close hint failed: " + ex.Message);
        }
    }

    private sealed class ActionCommand(Action action) : ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => action();
    }
    // Saves the language (and, with revert, the way back) first, so nothing is lost, then starts a new copy and exits.
    private void ChangeLanguage(string tag, bool withRevert)
    {
        if (withRevert)
        {
            // This process still runs in the language being left, so the wording for the way back is captured now.
            var newName = SupportedLanguages.All.FirstOrDefault(l => l.Tag == tag)?.NativeName ?? tag;
            var oldText = new LanguagePromptText
            {
                Title = Loc.Get("Language_Keep_Title"),
                Body = Loc.Format("Language_Keep_Body", newName),
                Countdown = Loc.Get("Language_Keep_Countdown"),
                Keep = Loc.Get("Language_Keep_Button"),
                GoBack = Loc.Get("Language_GoBack_Button"),
            };
            LanguageRevert.Begin(_settings, tag, DateTimeOffset.Now, oldText);
        }
        else _settings.Language = tag;
        _hub.Commit(false);
        SaveState();
        Shutdown(true, withRevert ? [AppRestart.LanguageSwitchedArg] : [AppRestart.LanguageSwitchedArg, AppRestart.WizardResumeArg]);
    }

    private LanguageKeepWindow? _keepWindow;
    private WelcomeWizardWindow? _wizard;

    private void ShowKeepLanguagePrompt()
    {
        if (AppData.OffScreen) return;
        var decision = LanguageRevert.Evaluate(_settings, DateTimeOffset.Now);
        if (decision.Action != RevertAction.AskToKeep) return;
        _keepWindow = new LanguageKeepWindow(_settings,
            keep: () =>
            {
                LanguageRevert.Confirm(_settings);
                _hub.Commit(false);
                _keepWindow?.Close();
                _keepWindow = null;
            },
            goBack: () =>
            {
                LanguageRevert.Revert(_settings);
                _hub.Commit(false);
                SaveState();
                Shutdown(true, [AppRestart.LanguageSwitchedArg]);
            });
        _keepWindow.ShowPrompt(decision.Remaining);
    }

    private static string AppVersion => System.Reflection.Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3) ?? "0.0.0";

    // Once after each update, never on a new install and never on top of the welcome or the language question.
    private void MaybeShowWhatsNew()
    {
        if (AppData.DebugWhatsNew) { WhatsNewWindow.Open(OpenMainPage); return; }
        if (AppData.IsDebugRun || _wizard is not null || _keepWindow is not null || !DeskPal.Core.WhatsNewPlan.ShouldShow(_ui.WhatsNewSeen, AppVersion, _ui.FirstRunShown)) return;
        _ui.WhatsNewSeen = AppVersion;
        SaveState();
        WhatsNewWindow.Open(OpenMainPage);
    }

    private void OpenMainPage(string page) => OpenMain(page);

    private void ShowWizard()
    {
        if (OffscreenGate.Blocked("welcome window")) return;
        var applied = string.IsNullOrEmpty(_settings.Language) ? Loc.ResolveWindowsLanguage() : _settings.Language;
        _wizard = new WelcomeWizardWindow(_hub, applied, AppData.DebugWizardPage >= 0 ? AppData.DebugWizardPage : AppRestart.HasArg(AppRestart.WizardResumeArg) ? 1 : 0,
            finished: () =>
            {
                _ui.WhatsNewSeen = AppVersion;
                _ui.FirstRunShown = true;
                SaveState();
                OpenMain();
            },
            closed: () =>
            {
                _ui.WhatsNewSeen = AppVersion;
                _ui.FirstRunShown = true;
                SaveState();
            },
            tryStretch: () => _router.Execute(new TestNudgeCommand()));
        _wizard.Activate();
    }
    private void ExitApp() => Shutdown(false, []);

    // Quitting looks instant: every window of this process is hidden before the work that has to finish (the work
    // below can take a moment).
    private static void HideAllWindows()
    {
        var pid = Environment.ProcessId;
        EnumWindows((hwnd, _) =>
        {
            if (IsWindowVisible(hwnd))
            {
                GetWindowThreadProcessId(hwnd, out var owner);
                if (owner == pid) ShowWindow(hwnd, 0);
            }
            return true;
        }, 0);
    }

    private delegate bool EnumWindowsProc(nint hwnd, nint lParam);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool EnumWindows(EnumWindowsProc callback, nint lParam);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(nint hwnd);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint hwnd, out uint processId);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool ShowWindow(nint hwnd, int command);

    private static readonly uint s_debugShowTrayMenuMsg = AppData.IsDebugRun ? RegisterWindowMessageW("DeskPal.Debug.ShowTrayMenu") : 0;
    private static readonly uint s_debugShowPaletteMsg = AppData.IsDebugRun ? RegisterWindowMessageW("DeskPal.Debug.ShowCommandPalette") : 0;
    private static readonly uint s_debugCaptureSnapshotMsg = AppData.IsDebugRun ? RegisterWindowMessageW("DeskPal.Debug.CaptureSnapshot") : 0;
    private delegate IntPtr SubclassProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, UIntPtr id, UIntPtr data);
    private static readonly SubclassProc s_debugMainProc = DebugMainProc;

    private static IntPtr DebugMainProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, UIntPtr id, UIntPtr data)
    {
        if (Current is App app && !app._shuttingDown)
        {
            if (s_debugShowTrayMenuMsg != 0 && msg == s_debugShowTrayMenuMsg)
            {
                app._dq.TryEnqueue(app.ShowMenu);
                return IntPtr.Zero;
            }
            if (s_debugShowPaletteMsg != 0 && msg == s_debugShowPaletteMsg)
            {
                app._dq.TryEnqueue(() => app._main?.ShowCommandPalette());
                return IntPtr.Zero;
            }
            if (s_debugCaptureSnapshotMsg != 0 && msg == s_debugCaptureSnapshotMsg)
            {
                app._dq.TryEnqueue(() => _ = app._main?.CaptureQaSnapshotAsync());
                return IntPtr.Zero;
            }
        }
        return DefSubclassProc(hWnd, msg, wParam, lParam);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern uint RegisterWindowMessageW(string lpString);

    [System.Runtime.InteropServices.DllImport("comctl32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool SetWindowSubclass(IntPtr hWnd, SubclassProc proc, UIntPtr id, IntPtr data);

    [System.Runtime.InteropServices.DllImport("comctl32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool RemoveWindowSubclass(IntPtr hWnd, SubclassProc proc, UIntPtr id);

    [System.Runtime.InteropServices.DllImport("comctl32.dll")]
    private static extern IntPtr DefSubclassProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    private static void ReleaseInstanceMutex()
    {
        var mutex = Interlocked.Exchange(ref _instanceMutex, null);
        if (mutex is null) return;
        try { mutex.ReleaseMutex(); } catch { }
        try { mutex.Dispose(); } catch { }
    }

    private void Shutdown(bool restart, string[] restartArgs)
    {
        if (_shuttingDown) return;
        _shuttingDown = true;

        Appearance.Stop();
        HideAllWindows();
        SaveSettingsForTheLastTime();
        SaveStateForTheLastTime();
        _shutdownCts.Cancel();
        _tickTimer?.Stop();
        _tickTimer = null;
        _busyTimer?.Stop();
        _busyTimer = null;
        _trayCreator?.Cancel();
        _pendingTrayRetry = null;
        _trayRetryTimer?.Stop();
        _trayRetryTimer = null;
        _toastTimer?.Stop();
        _toastTimer = null;
        _toastNudgeId = null;
        _debugEyeTimer?.Stop();
        _debugEyeTimer = null;
        _debugNudgeTimer?.Stop();
        _debugNudgeTimer = null;
        _debugCrashTimer?.Stop();
        _debugCrashTimer = null;
        _debugTrayTimer?.Stop();
        _debugTrayTimer = null;
        _debugPanelTimer?.Stop();
        _debugPanelTimer = null;
        _testQuitTimer?.Stop();
        _testQuitTimer = null;
        foreach (var t in _debugBloopTimers) t.Stop();
        _debugBloopTimers.Clear();

        try
        {
            switch (NotificationRegistrationPolicy.AtExit(AppData.OffScreen, AppData.TestDataRoot, PackagedApp.IsPackaged))
            {
                case NotificationExit.Unregister:
                    AppNotificationManager.Default.NotificationInvoked -= OnNotificationInvoked;
                    AppNotificationManager.Default.Unregister();
                    break;
                case NotificationExit.UnregisterAll:
                    // Also clears what an earlier build of a test copy may have left registered.
                    AppNotificationManager.Default.UnregisterAll();
                    break;
            }
        }
        catch (Exception ex) { Logger.Log("notification unregister failed: " + ex.Message); }

        FlyoutInstanceRegistry.Shared.DismissAll(FlyoutDismissReason.ProgrammaticHide);

        _anim?.Dispose();
        _anim = null;
        try { _tray?.Dispose(); }
        catch (Exception ex) { Logger.Log("tray dispose failed: " + ex.Message); }
        _tray = null;
        try { _baseIcon?.Dispose(); } catch { }
        _baseIcon = null;
        try { _icons?.Dispose(); } catch { }
        _icons = null;

        // Bloop's window is owned by the card or panel it was last shown for, and Windows destroys an owned window with its owner.
        // It closes first: closing it after its owner is gone ends the process with an access violation.
        BloopStage.CloseAll();
        _quick?.QuitPanel();
        _quick = null;
        _menu?.QuitPanel();
        _menu = null;
        _card?.Quit();
        _card = null;
        _pill?.Quit();
        _pill = null;
        _debugApprovalCard?.Quit();
        _debugApprovalCard = null;
        TourWindow.CloseOpen();
        WhatsNewWindow.CloseOpen();
        _keepWindow?.Quit();
        _keepWindow = null;
        _wizard?.Quit();
        _wizard = null;
        _main?.Quit();
        _main = null;
        _settingsWindow?.Quit();
        _settingsWindow = null;

        try { _link?.Dispose(); } catch (Exception ex) { Logger.Log("automation portal link stop failed: " + ex.Message); }
        _link = null;
        BloopSounds.Shutdown();
        CrashReporting.Shutdown();
        ReleaseInstanceMutex();

        Logger.Log(restart ? "exit for restart" : "exit");
        if (restart && !AppRestart.Launch(restartArgs)) Logger.Log("restart did not start");
        _shutdownCts.Dispose();
        Environment.ExitCode = 0;
        Exit();
    }
}


