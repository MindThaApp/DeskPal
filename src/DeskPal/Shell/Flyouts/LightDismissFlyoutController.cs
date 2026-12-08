using System.Runtime.InteropServices;
using DeskPal;
using DeskPal.Core;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using WinRT.Interop;

namespace Portal.Shell.Flyouts;

/// <summary>
/// Controls light-dismiss activation, Escape handling, single-instance guarding, system lifecycle dismissal,
/// and ghost-free DWM/backdrop teardown for WinUI 3 flyout windows.
/// </summary>
public sealed class LightDismissFlyoutController : ILightDismissFlyoutInstance, IDisposable
{
    private readonly Window _window;
    private readonly FrameworkElement _root;
    private readonly IntPtr _hwnd;
    private readonly LightDismissFlyoutState _state = new();
    private readonly WindowLifecycleSubclass _lifecycle;
    private readonly int _cornerPreference;
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _watch;
    private IntPtr _foregroundAtOpen;
    private bool _allowClose;
    private bool _disposed;

    public LightDismissFlyoutController(
        Window window,
        FrameworkElement root,
        int cornerPreference = FlyoutWindowTeardown.DwmCornerRound)
    {
        _window = window;
        _root = root;
        _hwnd = WindowNative.GetWindowHandle(window);
        _cornerPreference = cornerPreference;

        CardChrome.Apply(window, _hwnd, cornerPreference, noActivate: false);

        _lifecycle = new WindowLifecycleSubclass(_hwnd, subclassId: 101);
        _lifecycle.ActivateChanged += (active, otherHwnd) => TickGuard.Run("flyout-wm-activate", () =>
        {
            if (active)
            {
                _state.MarkActivated();
                _watch?.Stop();
            }
            else
            {
                HandleDeactivation(otherHwnd);
            }
        });
        _lifecycle.EscapeKeyPressed += () => TickGuard.Run("flyout-wm-esc", () => HandleEscape(fromNativeMessage: true));
        _lifecycle.CloseRequested += () =>
        {
            if (_allowClose) return false;
            TickGuard.Run("flyout-wm-close", () => Hide(FlyoutDismissReason.WindowClosing));
            return true;
        };
        _lifecycle.SystemLifecycleEvent += reason => TickGuard.Run("flyout-sys-event", () => OnSystemLifecycleEvent(reason));

        window.Activated += (_, e) => TickGuard.Run("flyout-activated", () => OnWindowActivated(e.WindowActivationState));
        window.AppWindow.Closing += (_, e) =>
        {
            if (_allowClose) return;
            e.Cancel = true;
            TickGuard.Run("flyout-closing", () => Hide(FlyoutDismissReason.WindowClosing));
        };
        window.Closed += (_, _) => Dispose();
        root.KeyDown += OnRootKeyDown;
    }

    public IntPtr Hwnd => _hwnd;
    public bool IsOpen => _state.IsOpenOrShowing;
    public bool JustDeactivated => _state.WasJustDismissedByDeactivation(Environment.TickCount64);
    public LightDismissFlyoutState State => _state;

    public Func<bool>? EscapeIntercept { get; set; }
    public Func<bool>? KeepOnFocusLoss { get; set; }
    public Action? CancelAnimations { get; set; }

    public IntPtr CompanionHwnd { get; set; }
    public Func<bool>? CompanionInteracting { get; set; }
    public Func<long>? CompanionReleaseTick { get; set; }

    public event Action<FlyoutDismissReason>? Dismissed;

    private bool Interacting => CompanionInteracting?.Invoke() ?? false;
    private long SinceRelease => CompanionReleaseTick is { } f ? Environment.TickCount64 - f() : long.MaxValue;

    public TrayClickAction HandleTrayClick() => _state.HandleTrayClick(Environment.TickCount64);

    public void Show(Action layoutBeforeShow, Action? afterShow = null)
    {
        if (_disposed || !_state.BeginShow()) return;
        var generation = _state.Generation;

        FlyoutInstanceRegistry.Shared.RegisterOpen(this);
        CancelAnimations?.Invoke();
        FlyoutWindowTeardown.PrepareShow(
            _window,
            _hwnd,
            applyCardChrome: true,
            cornerPreference: _cornerPreference,
            restoreAppearanceBackdrop: true);

        RunWithSuppressedDpiDismiss(layoutBeforeShow);

        _window.AppWindow.Show(true);
        _ = SetWindowPos(_hwnd, HwndTopmost, 0, 0, 0, 0, SwpNomove | SwpNosize | SwpShowwindow);

        RunWithSuppressedDpiDismiss(layoutBeforeShow);

        _window.Activate();
        var forced = FlyoutWindowTeardown.TryForceForeground(_hwnd);
        if (forced || FlyoutWindowTeardown.GetForegroundNative() == _hwnd)
            _state.MarkActivated();

        _foregroundAtOpen = FlyoutWindowTeardown.GetForegroundNative();
        _state.CompleteShow(generation);

        if (!_state.ActivatedOnce && IsOpen)
            StartWatch();

        afterShow?.Invoke();
    }

    public void Relayout(Action layoutAction)
    {
        if (!IsOpen) return;
        RunWithSuppressedDpiDismiss(layoutAction);
    }

    public void Hide() => Hide(FlyoutDismissReason.ProgrammaticHide);

    public void Hide(FlyoutDismissReason reason)
    {
        if (_disposed || !_state.BeginHide(reason, Environment.TickCount64, out var generation)) return;
        _watch?.Stop();
        FlyoutInstanceRegistry.Shared.Unregister(this);
        FlyoutWindowTeardown.SafeHide(_window, _hwnd, CancelAnimations, clearBackdrop: true);
        _state.CompleteHide(generation);
        Dismissed?.Invoke(reason);
    }

    public void Dismiss(FlyoutDismissReason reason) => Hide(reason);

    public void DebugDeactivate() => HandleDeactivation(IntPtr.Zero, forceCheck: true);

    public void Quit()
    {
        if (_disposed) return;
        _allowClose = true;
        Hide(FlyoutDismissReason.ProgrammaticHide);
        _state.MarkClosed();
        _lifecycle.Dispose();
        _disposed = true;
        try { _window.Close(); } catch { }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _allowClose = true;
        _watch?.Stop();
        FlyoutInstanceRegistry.Shared.Unregister(this);
        _state.MarkClosed();
        _lifecycle.Dispose();
        _disposed = true;
    }

    private void RunWithSuppressedDpiDismiss(Action action)
    {
        _state.SuppressDpiDismiss = true;
        try { action(); }
        finally { _state.SuppressDpiDismiss = false; }
    }

    private void OnWindowActivated(WindowActivationState state)
    {
        if (state != WindowActivationState.Deactivated)
        {
            _state.MarkActivated();
            _watch?.Stop();
            return;
        }
        HandleDeactivation(IntPtr.Zero);
    }

    private void HandleDeactivation(IntPtr otherHwnd, bool forceCheck = false)
    {
        if (!IsOpen) return;
        if (!forceCheck && _state.State == FlyoutLifecycleState.Showing) return;

        var keep = KeepOnFocusLoss?.Invoke() == true;
        if (keep) return;

        var fg = otherHwnd != IntPtr.Zero ? otherHwnd : FlyoutWindowTeardown.GetForegroundNative();
        var isOwned = FlyoutWindowTeardown.IsOwnedPopup(fg, _hwnd);
        if (AppData.IsDebugRun)
            Logger.Log($"flyout deactivated fg={fg} self={_hwnd} owned={isOwned} companion={CompanionHwnd} interacting={Interacting}");

        if (isOwned)
        {
            StartWatch();
            return;
        }

        if (CompanionHwnd != IntPtr.Zero && (fg == CompanionHwnd || Interacting || SinceRelease < LightDismissFlyoutState.DefaultCompanionSettleMs))
        {
            StartWatch();
            return;
        }

        if (_state.ShouldDismissOnDeactivation(
            fg,
            _hwnd,
            CompanionHwnd,
            Interacting,
            SinceRelease,
            keepOnFocusLoss: false,
            isOwnedPopup: false,
            requirePriorActivation: !forceCheck))
        {
            Hide(FlyoutDismissReason.Deactivated);
            return;
        }

        if (!_state.ActivatedOnce && fg != IntPtr.Zero && fg != _foregroundAtOpen && fg != _hwnd && fg != CompanionHwnd)
        {
            Hide(FlyoutDismissReason.OutsideClick);
        }
    }

    private void StartWatch()
    {
        _watch ??= CreateWatch();
        if (!_watch.IsRunning) _watch.Start();
    }

    private Microsoft.UI.Dispatching.DispatcherQueueTimer CreateWatch()
    {
        var t = _window.DispatcherQueue.CreateTimer();
        t.Interval = TimeSpan.FromMilliseconds(100);
        t.Tick += (_, _) => TickGuard.Run("flyout-watch", WatchTick);
        return t;
    }

    private void WatchTick()
    {
        if (!IsOpen)
        {
            _watch?.Stop();
            return;
        }

        var fg = FlyoutWindowTeardown.GetForegroundNative();
        if (fg == _hwnd)
        {
            _state.MarkActivated();
            _watch?.Stop();
            return;
        }

        if (KeepOnFocusLoss?.Invoke() == true) return;
        if (FlyoutWindowTeardown.IsOwnedPopup(fg, _hwnd)) return;

        if (_state.ActivatedOnce)
        {
            if (_state.ShouldDismissOnDeactivation(fg, _hwnd, CompanionHwnd, Interacting, SinceRelease, false, false, requirePriorActivation: true))
                Hide(FlyoutDismissReason.Deactivated);
            else if (PanelDismissRule.ShouldReclaimFocus(fg, CompanionHwnd, Interacting, SinceRelease))
                _ = FlyoutWindowTeardown.TryForceForeground(_hwnd);
            return;
        }

        if (fg != IntPtr.Zero && fg != _foregroundAtOpen && fg != CompanionHwnd && !Interacting)
            Hide(FlyoutDismissReason.OutsideClick);
    }

    private void OnRootKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != Windows.System.VirtualKey.Escape) return;
        if (e.OriginalSource is ComboBox { IsDropDownOpen: true }) return;
        e.Handled = true;
        TickGuard.Run("flyout-esc", () => HandleEscape(fromNativeMessage: false));
    }

    private void HandleEscape(bool fromNativeMessage)
    {
        if (!IsOpen) return;
        var intercepted = EscapeIntercept?.Invoke() == true;
        if (!_state.ShouldDismissOnEscape(intercepted)) return;
        Hide(FlyoutDismissReason.EscapeKey);
    }

    private void OnSystemLifecycleEvent(FlyoutDismissReason reason)
    {
        if (!_state.ShouldDismissOnSystemEvent(reason)) return;
        if (AppData.IsDebugRun) Logger.Log($"flyout system dismiss: {reason}");
        Hide(reason);
    }

    private static readonly IntPtr HwndTopmost = new(-1);
    private const uint SwpNosize = 0x1;
    private const uint SwpNomove = 0x2;
    private const uint SwpShowwindow = 0x40;

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
}
