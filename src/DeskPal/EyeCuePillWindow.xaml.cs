using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media.Animation;
using Portal.Shell.Flyouts;
using Windows.Graphics;
using WinRT.Interop;

namespace DeskPal;

public sealed partial class EyeCuePillWindow : Window
{
    private const int WidthDip = 220;
    private const int HeightDip = 56;
    private const int MarginDip = 12;
    private const int Seconds = 20;

    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly IntPtr _hwnd;
    private Storyboard? _fade;
    private readonly WindowLifecycleSubclass _lifecycle;
    private long _endTick;
    private bool _active;
    private bool _fading;
    private bool _quit;

    public EyeCuePillWindow()
    {
        InitializeComponent();
        Appearance.Register(this, Root, Appearance.Role.Surface);
        _hwnd = WindowNative.GetWindowHandle(this);
        _timer.Tick += (_, _) => TickGuard.Run("eye-cue-pill", OnTimer);

        // Tool window plus no-activate: no taskbar button and it never takes focus. Same soft card as the nudge card,
        // with no light outline.
        CardChrome.Apply(this, _hwnd, CardChrome.RoundSmall, noActivate: true);
        _lifecycle = new WindowLifecycleSubclass(_hwnd, subclassId: 103);
        _lifecycle.CloseRequested += () =>
        {
            if (_quit) return false;
            TickGuard.Run("eye-cue-wm-close", DismissFromSystem);
            return true;
        };
        _lifecycle.SystemLifecycleEvent += _ => TickGuard.Run("eye-cue-sys-event", DismissFromSystem);
        AppWindow.Closing += (_, e) =>
        {
            if (_quit) return;
            e.Cancel = true;
            TickGuard.Run("eye-cue-closing", DismissFromSystem);
        };
        Closed += (_, _) => _lifecycle.Dispose();
    }

    // True when the user clicked it, false when it faded out on its own.
    public event Action<bool>? Finished;

    public void ShowCue()
    {
        _active = true;
        _fading = false;
        _endTick = Environment.TickCount64 + Seconds * 1000L;
        Update();
        var scale = GetDpiForWindow(_hwnd) / 96.0;
        var w = (int)(WidthDip * scale);
        var h = (int)(HeightDip * scale);
        var margin = (int)(MarginDip * scale);
        var work = DisplayArea.Primary.WorkArea;
        // A finished fade holds Opacity at 0 (HoldEnd) until the storyboard is stopped.
        _fade?.Stop();
        _fade = null;
        Root.Opacity = 1;
        FlyoutWindowTeardown.PrepareShow(this, _hwnd, applyCardChrome: true, cornerPreference: FlyoutWindowTeardown.DwmCornerRoundSmall, restoreAppearanceBackdrop: true);
        AppWindow.MoveAndResize(new RectInt32(work.X + work.Width - w - margin, work.Y + work.Height - h - margin, w, h));
        AppWindow.Show(false);
        SetWindowPos(_hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW);
        _timer.Start();
    }

    public void Dismiss()
    {
        if (!_active && !_fading && !FlyoutWindowTeardown.IsWindowVisibleNative(_hwnd)) return;
        _active = false;
        _fading = false;
        FlyoutWindowTeardown.SafeHide(this, _hwnd, CancelAnimations, clearBackdrop: true);
    }

    public void Quit()
    {
        _quit = true;
        Dismiss();
        _lifecycle.Dispose();
        try { Close(); } catch { }
    }

    private void CancelAnimations()
    {
        _timer.Stop();
        _fade?.Stop();
        _fade = null;
        Root.Opacity = 1;
    }

    private void DismissFromSystem()
    {
        if (!_active && !_fading) return;
        Dismiss();
        Finished?.Invoke(false);
    }

    private void OnDismissClick(object sender, RoutedEventArgs e)
    {
        if (!_active) return;
        Dismiss();
        Finished?.Invoke(true);
    }

    private void OnRootKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == Windows.System.VirtualKey.Escape && _active)
        {
            e.Handled = true;
            Dismiss();
            Finished?.Invoke(true);
        }
    }

    private void OnTimer()
    {
        if (!_active || _fading) return;
        Update();
        if (Environment.TickCount64 < _endTick) return;
        _fading = true;
        _fade?.Stop();
        _fade = Motion.Fade(Root, 1, 0, 300, isOpen: false, completed: () => TickGuard.Run("eye-cue-fade", () =>
        {
            if (!_active || !_fading) return;
            Dismiss();
            Finished?.Invoke(false);
        }));
    }

    private void Update()
    {
        var leftMs = Math.Max(0, _endTick - Environment.TickCount64);
        LabelText.Text = Loc.Format("Eye_Pill", (int)Math.Ceiling(leftMs / 1000.0));
        ToolTipService.SetToolTip(LabelText, LabelText.Text);
        Bar.Value = 100.0 * leftMs / (Seconds * 1000.0);
    }

    private const int GWL_EXSTYLE = -20;
    private const long WS_EX_TOOLWINDOW = 0x80;
    private const long WS_EX_NOACTIVATE = 0x08000000;
    private static readonly IntPtr HWND_TOPMOST = new(-1);
    private const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40;

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int index, IntPtr value);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hWnd, int attribute, ref int value, int size);
}

