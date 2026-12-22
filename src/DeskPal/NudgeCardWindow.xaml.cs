using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using DeskPal.Core;
using DeskPal.Render;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Media.Imaging;
using Portal.Shell.Flyouts;
using Windows.Graphics;
using Windows.Storage.Streams;
using WinRT.Interop;

namespace DeskPal;

// A small reminder card near the tray corner: a title, a one or two line hint, Done and Snooze, and the rest under
// "...". Bloop stands beside it in the shared Bloop window (BloopStage), on the side away from the taskbar, and plays
// the exercise there. A thin line along the bottom counts down; when nobody uses the card it fades out by itself.
public sealed partial class NudgeCardWindow : Window
{
    private const int WidthDip = 340;
    private const int MarginDip = 12;
    private const double BloopSize = 1.6; // Bloop shows each move clearly next to the card

    private readonly ICommandRouter _router;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private readonly IntPtr _hwnd;
    private readonly NudgeAutoHide _autoHide = new();
    private Nudge? _nudge;
    private long _shownAtTick;
    private long _timedEndTick;
    private int _timedSeconds;
    private long _loadVersion;
    private bool _repeating;
    private long _repeatUntilTick;
    private bool _hovered;
    private bool _bloopBusy;
    private string _style = "flat";
    private PanelPlacement? _placement;
    private IntPtr _foregroundBefore;
    private readonly List<Microsoft.UI.Dispatching.DispatcherQueueTimer> _debugTimers = [];
    private readonly WindowLifecycleSubclass _lifecycle;
    private Storyboard? _activeStoryboard;
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _celebrateTimer;
    private bool _suppressDpiDismiss;
    private bool _quit;

    public NudgeCardWindow(ICommandRouter router)
    {
        _router = router;
        InitializeComponent();
        Portal.Shell.Flyouts.FlyoutWindowTeardown.CloseToolTipsWhenClosing(this);
        Appearance.Register(this, Root, Appearance.Role.Surface);
        Keys.Wire(Root, () => { if (_notice is not null) DismissNotice(); else Keys.Invoke(SnoozeButton); }, () => Keys.Invoke(DoneButton));
        Keys.Annotate(DoneButton, Loc.Get("Nudge_Done.Content"), "Enter");
        Keys.Annotate(SnoozeButton, Loc.Get("Nudge_Snooze.ToolTipService.ToolTip"), "Esc");
        _doneLook = ButtonLook.Of(DoneButton);
        _snoozeLook = ButtonLook.Of(SnoozeButton);
        _hwnd = WindowNative.GetWindowHandle(this);
        _timer.Tick += (s, e) => TickGuard.Run("nudge-card", () => OnTimer(s, e));
        if (AppData.Debug3D) After(10, "debug-3d-stats", LogStats, repeat: true);

        // Never takes focus from the user's app; same soft card as the quick panel, with no light outline.
        CardChrome.Apply(this, _hwnd, CardChrome.Round, noActivate: true);
        _lifecycle = new WindowLifecycleSubclass(_hwnd, subclassId: 102);
        _lifecycle.CloseRequested += () =>
        {
            if (_quit) return false;
            TickGuard.Run("nudge-wm-close", DismissFromSystem);
            return true;
        };
        _lifecycle.SystemLifecycleEvent += reason => TickGuard.Run("nudge-sys-event", () => OnSystemLifecycleEvent(reason));
        AppWindow.Closing += (_, e) =>
        {
            if (_quit) return;
            e.Cancel = true;
            TickGuard.Run("nudge-closing", DismissFromSystem);
        };
        Closed += (_, _) => _lifecycle.Dispose();
        Root.PointerEntered += (_, _) => TickGuard.Run("nudge-hover-in", () => { _hovered = true; Engage(); UpdatePause(); });
        Root.PointerExited += (_, _) => TickGuard.Run("nudge-hover-out", () => { _hovered = false; UpdatePause(); });
    }

    public event Action<Guid>? Expired;

    public Guid? CurrentId => _nudge?.Id;

    // Seconds a card left alone stays up; read from the settings when each card opens.
    public Func<int> HideSeconds { get; set; } = () => DeskPalSettings.RecommendedHideNudgeSeconds;

    // A notice about the user's data, shown here while Windows notifications are not available: a title, one selectable
    // line, an action button and Got it. It never counts down and never hides by itself; a reminder that arrives first or
    // meanwhile goes before it, and the notice comes back when the reminder is gone.
    public sealed record Notice(string Title, string Text, string ActionLabel, string ActionTip, Action Action);

    private Notice? _notice;
    private Notice? _pendingNotice;
    private readonly ButtonLook _doneLook;
    private readonly ButtonLook _snoozeLook;

    public bool NoticeShown => _notice is not null;

    public void ShowNotice(Notice notice)
    {
        if (_quit) return;
        if (_nudge is not null)
        {
            _pendingNotice = notice;
            return;
        }
        _pendingNotice = null;
        _notice = notice;
        _loadVersion++;
        _timer.Stop();
        _autoHide.Stop();
        _repeating = false;
        BloopStage.Release(this); // a celebration still running gives Bloop back
        TitleText.Text = notice.Title;
        ToolTipService.SetToolTip(TitleText, notice.Title);
        HintText.Text = notice.Text;
        HintText.Visibility = Visibility.Visible;
        ToolTipService.SetToolTip(HintText, null);
        CountdownPanel.Visibility = Visibility.Collapsed;
        MoreButton.Visibility = Visibility.Collapsed;
        HideLine.Visibility = Visibility.Collapsed;
        ButtonLook.Apply(DoneButton, Loc.Get("Pro_Expiry_Dismiss"), Loc.Get("Panel_Close"));
        ButtonLook.Apply(SnoozeButton, notice.ActionLabel, notice.ActionTip);
        DoneButton.IsEnabled = SnoozeButton.IsEnabled = true;

        CancelCardAnimations();
        FlyoutWindowTeardown.PrepareShow(this, _hwnd, applyCardChrome: true, cornerPreference: FlyoutWindowTeardown.DwmCornerRound, restoreAppearanceBackdrop: true);
        _suppressDpiDismiss = true;
        try { Place(); }
        finally { _suppressDpiDismiss = false; }
        Root.Opacity = 0;
        Slide.Y = 8;
        AppWindow.Show(false);
        SetWindowPos(_hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW);
        _suppressDpiDismiss = true;
        try { Place(); }
        finally { _suppressDpiDismiss = false; }
        PlayEntrance();
        Logger.Log("card shows a notice");
    }

    // The notice is no longer true (the file opened): it goes, and is not shown again later.
    public void WithdrawNotice()
    {
        _pendingNotice = null;
        if (_notice is not null) DismissNotice();
    }

    private void DismissNotice()
    {
        if (_notice is null) return;
        _notice = null;
        RestoreNudgeLook();
        _loadVersion++;
        FlyoutWindowTeardown.SafeHide(this, _hwnd, CancelCardAnimations, clearBackdrop: true);
    }

    private void RestoreNudgeLook()
    {
        _doneLook.Restore(DoneButton);
        _snoozeLook.Restore(SnoozeButton);
        MoreButton.Visibility = Visibility.Visible;
        HideLine.Visibility = Visibility.Visible;
    }

    // A reminder that was in the way is gone: a notice that waited behind it comes back.
    private void ShowPendingNotice()
    {
        if (_quit || _nudge is not null || _pendingNotice is not { } pending) return;
        DispatcherQueue.TryEnqueue(() => TickGuard.Run("card-pending-notice", () =>
        {
            if (_nudge is null && _notice is null && ReferenceEquals(_pendingNotice, pending)) ShowNotice(pending);
        }));
    }

    // The text, tooltip and accessible help of a card button, so a notice can borrow it and give it back.
    private sealed record ButtonLook(object Content, object? Tip, string Help, string Name)
    {
        public static ButtonLook Of(Button b) => new(b.Content, ToolTipService.GetToolTip(b), AutomationProperties.GetHelpText(b), AutomationProperties.GetName(b));

        public void Restore(Button b)
        {
            b.Content = Content;
            ToolTipService.SetToolTip(b, Tip);
            AutomationProperties.SetHelpText(b, Help);
            AutomationProperties.SetName(b, Name);
        }

        public static void Apply(Button b, string label, string tip)
        {
            b.Content = label;
            ToolTipService.SetToolTip(b, tip);
            AutomationProperties.SetHelpText(b, tip);
            AutomationProperties.SetName(b, label);
        }
    }

    public async Task ShowNudgeAsync(Nudge nudge, string style)
    {
        // A notice on screen steps aside for the reminder and comes back after it.
        if (_notice is { } shown)
        {
            _pendingNotice = shown;
            _notice = null;
            RestoreNudgeLook();
        }
        _nudge = nudge;
        _style = style;
        var version = ++_loadVersion;
        TitleText.Text = nudge.Title;
        Microsoft.UI.Xaml.Controls.ToolTipService.SetToolTip(TitleText, nudge.Title);
        var hint = string.IsNullOrWhiteSpace(nudge.Instruction) ? nudge.Message : nudge.Instruction!;
        HintText.Text = hint;
        HintText.Visibility = string.IsNullOrWhiteSpace(hint) ? Visibility.Collapsed : Visibility.Visible;
        ToolTipService.SetToolTip(HintText, string.IsNullOrWhiteSpace(nudge.Instruction) ? null : nudge.Message + "\n" + nudge.Instruction);

        _shownAtTick = Environment.TickCount64;
        _timedSeconds = nudge.TimedSeconds ?? 0;
        _timedEndTick = long.MaxValue; // set when the user engages
        UpdateCountdownVisibility();
        DoneButton.IsEnabled = true;
        SnoozeButton.IsEnabled = MoreButton.IsEnabled = true;
        _repeating = false;
        _hovered = _bloopBusy = false;
        _autoHide.Start(_shownAtTick, HideSeconds(), _timedSeconds);
        UpdateCountdown();

        if (AppData.IsDebugRun)
        {
            _foregroundBefore = GetForegroundWindow();
            LogStats("before card");
        }

        await Task.Yield();
        if (version != _loadVersion) return;

        CancelCardAnimations();
        FlyoutWindowTeardown.PrepareShow(this, _hwnd, applyCardChrome: true, cornerPreference: FlyoutWindowTeardown.DwmCornerRound, restoreAppearanceBackdrop: true);
        _suppressDpiDismiss = true;
        try { Place(); }
        finally { _suppressDpiDismiss = false; }
        Root.Opacity = 0;
        Slide.Y = 8;
        AppWindow.Show(false);
        SetWindowPos(_hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW);
        _suppressDpiDismiss = true;
        try { Place(); }
        finally { _suppressDpiDismiss = false; }
        PlayEntrance();
        _timer.Start();
        if (_placement is { } placement)
            BloopStage.Claim(new BloopClaim(this, _hwnd, placement, style, nudge.AssetName, v => StartClips(nudge, v), BloopSize));

        if (AppData.IsDebugRun)
        {
            var r = AppWindow.Position;
            var s = AppWindow.Size;
            Logger.Log($"card rect {r.X} {r.Y} {s.Width} {s.Height}");
            if (BloopStage.Window is { } w) Logger.Log($"card bloop hwnd 0x{w.Hwnd:X}");
            After(2, "debug-card-fg", () => LogForeground("after card shown"), once: true);
            if (AppData.DebugPoke)
                foreach (var at in new[] { 2.0, 5, 8 })
                    After(at, "debug-poke", () => BloopStage.LiveFor(this)?.Poke(withClip: false), once: true);
            // Debug only: drives the shared Bloop through its own drag code while the card is up.
            if (AppData.DebugBloopDrag) After(4, "debug-card-bloop-drag", () =>
            {
                BloopStage.Window?.DebugDrag(new System.Numerics.Vector2(-300, -180));
                After(0.6, "debug-card-bloop-check", () => Logger.Log($"card during bloop drag: open={_nudge is not null} paused={_autoHide.Paused}"), once: true);
            }, once: true);
        }
    }

    // A wave on arrival, then the clip that matches the nudge, repeated (or looped) while its countdown runs.
    private void StartClips(Nudge nudge, LiveViewport viewport)
    {
        if (_nudge != nudge) return;
        var (clip, loop, gap) = nudge switch
        {
            _ when nudge.IsLongCall => ("star_jump", false, 0.8f),
            _ when nudge.Kinds.Contains(NudgeKind.Walk) => ("walk", true, 0f),
            { Stretch: { } s } => (s.Id switch
            {
                "side-bend" => "side_bend",
                "shoulder-shrug" => "shoulder_shrug",
                _ => "stretch_overhead",
            }, false, 1.5f),
            _ when nudge.Kinds.Contains(NudgeKind.Stretch) => ("stretch_overhead", false, 1.5f),
            _ => ((string?)null, false, 0f),
        };
        // Debug runs only: DESKPAL_DEBUG_CLIP picks the move Bloop shows, to check each one fits on screen.
        if (AppData.IsDebugRun && Environment.GetEnvironmentVariable("DESKPAL_DEBUG_CLIP") is { Length: > 0 } debugClip) clip = debugClip;
        viewport.PlaySequence("wave");
        if (clip is null) return;
        if (loop) viewport.Loop(clip);
        // A character with a move for this very stretch (Pip) shows it; Bloop shows his nearest one.
        else if (nudge.Stretch is { } stretch && !nudge.IsLongCall && Environment.GetEnvironmentVariable("DESKPAL_DEBUG_CLIP") is not { Length: > 0 }) viewport.RepeatFirst(gap, stretch.Id.Replace('-', '_'), clip);
        else viewport.Repeat(clip, gap);
        _repeating = true;
        _repeatUntilTick = _timedSeconds > 0 && _autoHide.Engaged ? _timedEndTick
            : _shownAtTick + (_timedSeconds > 0 ? HideSeconds() * 1000L : 12_000);
    }

    // Done: a high five from Bloop beside the card, then a little celebration, then the card goes.
    public void CelebrateThenHide()
    {
        if (_notice is not null && _nudge is null) return; // a reminder answered elsewhere leaves the notice alone
        if (BloopStage.LiveFor(this) is not { } viewport || Stage3D.Failed)
        {
            HideCard();
            return;
        }
        _nudge = null;
        _repeating = false;
        _autoHide.Stop();
        DoneButton.IsEnabled = SnoozeButton.IsEnabled = MoreButton.IsEnabled = false;
        viewport.PlaySequence("high_five", "celebrate");
        var version = _loadVersion;
        _celebrateTimer?.Stop();
        var timer = DispatcherQueue.CreateTimer();
        timer.IsRepeating = false;
        timer.Interval = TimeSpan.FromSeconds(3.9);
        timer.Tick += (_, _) => TickGuard.Run("card-celebrate-hide", () =>
        {
            timer.Stop();
            if (ReferenceEquals(_celebrateTimer, timer)) _celebrateTimer = null;
            if (version == _loadVersion) HideCard();
        });
        _celebrateTimer = timer;
        timer.Start();
    }

    // Hides the card; Bloop hops back to the card's side, fades and hides (or goes back to the quick panel).
    public void HideCard()
    {
        if (_notice is not null && _nudge is null && !_quit) return; // a reminder answered elsewhere leaves the notice alone
        if (_notice is not null) { _notice = null; RestoreNudgeLook(); }
        _repeating = false;
        _timer.Stop();
        _autoHide.Stop();
        _nudge = null;
        _loadVersion++;
        BloopStage.Release(this);
        FlyoutWindowTeardown.SafeHide(this, _hwnd, CancelCardAnimations, clearBackdrop: true);
        if (AppData.IsDebugRun) LogStats("card hidden");
        ShowPendingNotice();
    }

    public void Quit()
    {
        _quit = true;
        foreach (var t in _debugTimers) t.Stop();
        _debugTimers.Clear();
        HideCard();
        _lifecycle.Dispose();
        try { Close(); } catch { }
    }

    private void CancelCardAnimations()
    {
        _activeStoryboard?.Stop();
        _activeStoryboard = null;
        _celebrateTimer?.Stop();
        _celebrateTimer = null;
        Root.Opacity = 1;
        Slide.Y = 0;
        try { MoreButton.Flyout?.Hide(); } catch { }
    }

    private void DismissFromSystem()
    {
        if (_notice is not null && _nudge is null)
        {
            DismissNotice();
            return;
        }
        var pending = _nudge;
        HideCard();
        if (pending is not null) Expired?.Invoke(pending.Id);
    }

    private void OnSystemLifecycleEvent(FlyoutDismissReason reason)
    {
        if (reason == FlyoutDismissReason.DpiChanged && _suppressDpiDismiss) return;
        if (_nudge is not null || FlyoutWindowTeardown.IsWindowVisibleNative(_hwnd))
            DismissFromSystem();
    }

    // Nobody used the card: it fades out, then hides, and the scheduler hears it went unanswered.
    private void FadeOutAndExpire()
    {
        if (_nudge is not { } nudge) return;
        Logger.Log($"card countdown ran out after {(Environment.TickCount64 - _shownAtTick) / 1000.0:F1} s (engaged {_autoHide.Engaged})");
        _repeating = false;
        _timer.Stop();
        _autoHide.Stop();
        var version = ++_loadVersion;
        BloopStage.Release(this);
        _activeStoryboard?.Stop();
        _activeStoryboard = Motion.Fade(Root, Root.Opacity, 0, 200, isOpen: false, completed: () => TickGuard.Run("card-fade-out", () =>
        {
            if (version != _loadVersion) return;
            _nudge = null;
            FlyoutWindowTeardown.SafeHide(this, _hwnd, CancelCardAnimations, clearBackdrop: true);
            Expired?.Invoke(nudge.Id);
            ShowPendingNotice();
        }));
    }

    private void LogForeground(string when)
    {
        var now = GetForegroundWindow();
        Logger.Log($"foreground {when}: before=0x{_foregroundBefore:X} now=0x{now:X} same={now == _foregroundBefore} card=0x{_hwnd:X}");
    }

    private void LogStats() => LogStats("3d presents/10s: " + Interlocked.Exchange(ref LiveViewport.Presents, 0));

    private static void LogStats(string label)
    {
        using var p = Process.GetCurrentProcess();
        Logger.Log($"{label}; private {p.PrivateMemorySize64 / 1048576.0:F1} MB, working set {p.WorkingSet64 / 1048576.0:F1} MB");
    }

    private void After(double seconds, string name, Action action, bool repeat = false, bool once = false)
    {
        var timer = DispatcherQueue.CreateTimer();
        timer.IsRepeating = repeat;
        timer.Interval = TimeSpan.FromSeconds(seconds);
        timer.Tick += (_, _) => TickGuard.Run(name, () =>
        {
            if (once) timer.Stop();
            action();
        });
        _debugTimers.Add(timer);
        timer.Start();
    }

    // In the tray corner of the main screen, as tall as the content needs. The taskbar edge decides the corner and
    // which side Bloop stands on.
    private void Place()
    {
        var scale = GetDpiForWindow(_hwnd) / 96.0;
        var area = DisplayArea.Primary;
        // UI checks only: DESKPAL_DEBUG_WINPOS=x,y puts the test card on the screen holding that point, off the owner's.
        if (AppData.IsDebugRun && Environment.GetEnvironmentVariable("DESKPAL_DEBUG_WINPOS")?.Split(',') is [var px, var py]
            && int.TryParse(px, out var dx) && int.TryParse(py, out var dy))
            area = DisplayArea.GetFromPoint(new PointInt32(dx, dy), DisplayAreaFallback.Primary);
        var work = area.WorkArea;
        var mon = area.OuterBounds;
        var edge = work.Y + work.Height < mon.Y + mon.Height ? TaskbarEdge.Bottom
            : work.Y > mon.Y ? TaskbarEdge.Top
            : work.X + work.Width < mon.X + mon.Width ? TaskbarEdge.Right
            : work.X > mon.X ? TaskbarEdge.Left
            : TaskbarEdge.Bottom;
        // The content gets the client area, which is narrower than the window by its frame: measuring at the full width
        // wrapped long text (German, a long notice) into one line too few, and the last line pushed the buttons out.
        var insetW = Math.Max(0, AppWindow.Size.Width - AppWindow.ClientSize.Width) / scale;
        var insetH = Math.Max(0, AppWindow.Size.Height - AppWindow.ClientSize.Height) / scale;
        Root.Measure(new Windows.Foundation.Size(Math.Max(100, WidthDip - insetW), double.PositiveInfinity));
        var w = (int)Math.Round(WidthDip * scale);
        var hDip = Root.DesiredSize.Height is > 40 and var d ? d + insetH : 110;
        var h = (int)Math.Ceiling(hDip * scale);
        var margin = (int)(MarginDip * scale);
        var x = edge == TaskbarEdge.Left ? work.X + margin : work.X + work.Width - w - margin;
        var y = edge == TaskbarEdge.Top ? work.Y + margin : work.Y + work.Height - h - margin;
        var rect = new RectInt32(x, y, w, h);
        AppWindow.MoveAndResize(rect);
        var changed = _placement?.Card != rect;
        _placement = new PanelPlacement(rect, work, edge, scale, rect);
        if (changed && _nudge is not null) BloopStage.Move(this, _placement);
    }

    // A short, gentle fade and rise: no bounce, no flash.
    private void PlayEntrance()
    {
        _activeStoryboard?.Stop();
        _activeStoryboard = Motion.FadeAndSlide(Root, 0, 1, Slide, "Y", 8, 0, 200, isOpen: true);
    }

    private void OnTimer(object? sender, object e)
    {
        if (_nudge is null) return;
        var now = Environment.TickCount64;
        var busy = BloopStage.Owns(this) && BloopStage.Window is { IsBusy: true };
        if (busy != _bloopBusy) { _bloopBusy = busy; if (busy) Engage(); UpdatePause(); }
        if (_autoHide.Expired(now))
        {
            FadeOutAndExpire();
            return;
        }
        UpdateCountdown();
        if (_repeating && now >= _repeatUntilTick)
        {
            _repeating = false;
            BloopStage.LiveFor(this)?.StopRepeat();
        }
    }

    // The user hovered the card, touched Bloop or used a card button: a timed exercise starts its own countdown now,
    // and Bloop keeps showing the move until it ends.
    private void Engage()
    {
        if (_nudge is null) return;
        var now = Environment.TickCount64;
        if (!_autoHide.Engage(now)) return;
        _timedEndTick = _autoHide.ExerciseEndMs;
        if (_repeating) _repeatUntilTick = _timedEndTick;
        if (AppData.IsDebugRun) Logger.Log($"card engaged, exercise runs {_timedSeconds} s");
        UpdateCountdown();
    }

    // The countdown waits while the pointer is on the card or Bloop is pressed, dragged or away.
    private void UpdatePause()
    {
        if (_nudge is null) return;
        var now = Environment.TickCount64;
        if (_hovered || _bloopBusy) _autoHide.Pause(now);
        else _autoHide.Resume(now);
        HideLine.Opacity = _autoHide.Paused ? 0.25 : 0.6;
    }

    private void UpdateCountdown()
    {
        var now = Environment.TickCount64;
        HideLineScale.ScaleX = _autoHide.Fraction(now);
        if (_timedSeconds <= 0) return;
        var leftMs = _autoHide.Engaged ? Math.Max(0, _timedEndTick - now) : _timedSeconds * 1000L;
        CountdownText.Text = Loc.Format("Nudge_CountdownSeconds", (int)Math.Ceiling(leftMs / 1000.0));
        BonusHint.Text = leftMs == 0 ? Loc.Get("Nudge_BonusDone") : Loc.Get("Nudge_BonusHint");
        Ring.Value = 100.0 * (1 - leftMs / (_timedSeconds * 1000.0));
    }

    private void OnDone(object sender, RoutedEventArgs e)
    {
        if (_notice is not null)
        {
            DismissNotice();
            return;
        }
        // Time on the countdown only counts once the user engaged; Done before that earns no share of the exercise.
        var share = _timedSeconds <= 0 ? 1.0
            : !_autoHide.Engaged ? 0.0
            : Math.Clamp(1 - Math.Max(0, _timedEndTick - Environment.TickCount64) / (_timedSeconds * 1000.0), 0, 1);
        Send(id => new DoneCommand(id, share));
    }
    private void OnSnooze(object sender, RoutedEventArgs e)
    {
        // In a notice this is its action (open the data folder); the notice stays until Got it.
        if (_notice is { } notice)
        {
            notice.Action();
            return;
        }
        BloopStage.LiveFor(this)?.Sulk();
        Send(id => new SnoozeCommand(id));
    }
    private void OnSkip(object sender, RoutedEventArgs e) => Send(id => new SkipCommand(id));


    // Shows the countdown ring and bonus line only for timed exercises.
    private void UpdateCountdownVisibility() =>
        CountdownPanel.Visibility = _timedSeconds > 0 ? Visibility.Visible : Visibility.Collapsed;

    private void Send(Func<Guid, Command> make)
    {
        if (_nudge is { } n) _router.Execute(make(n.Id));
    }

    public static string? ResolveAvatarPath(string style, string name)
    {
        var root = Path.Combine(AppContext.BaseDirectory, "Assets", "Characters");
        if (style is "soft3d" or "3d")
        {
            var soft = Path.Combine(root, "soft3d", name + ".svg");
            if (File.Exists(soft)) return soft;
        }
        var flat = Path.Combine(root, name + ".svg");
        return File.Exists(flat) ? flat : null;
    }

    // Draws the picture in the chosen look (Looks.Current) unless a look is given, as the Customise preview does.
    internal static async Task<SvgImageSource?> LoadAvatarAsync(string style, string name, int pixels = 160, CharacterLook? look = null)
    {
        var path = ResolveAvatarPath(style, name);
        if (path is null) return null;
        try
        {
            var bytes = await File.ReadAllBytesAsync(path);
            var wear = look ?? Looks.Current;
            if (!wear.IsDefault)
                bytes = System.Text.Encoding.UTF8.GetBytes(CharacterSvg.Apply(System.Text.Encoding.UTF8.GetString(bytes), name, wear));
            using var stream = new InMemoryRandomAccessStream();
            await stream.WriteAsync(bytes.AsBuffer());
            stream.Seek(0);
            var source = new SvgImageSource { RasterizePixelWidth = pixels, RasterizePixelHeight = pixels };
            var status = await source.SetSourceAsync(stream);
            return status == SvgImageSourceLoadStatus.Success ? source : null;
        }
        catch
        {
            return null;
        }
    }

    private static readonly IntPtr HWND_TOPMOST = new(-1);
    private const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40;

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
}
