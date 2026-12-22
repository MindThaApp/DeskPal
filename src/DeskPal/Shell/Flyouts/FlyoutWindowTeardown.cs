using System.Runtime.InteropServices;
using DeskPal;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Portal.Shell.Flyouts;

/// <summary>
/// Shared DWM, backdrop, foreground-activation, and Win32 teardown helpers so hidden flyouts and overlays
/// never leave lingering transparent HWNDs or DWM drop shadows.
/// </summary>
internal static class FlyoutWindowTeardown
{
    public const int DwmCornerDoNotRound = 1;
    public const int DwmCornerRound = 2;
    public const int DwmCornerRoundSmall = 3;

    private const int DwmwaNcRenderingPolicy = 2;
    private const int DwmncrpUseWindowStyle = 0;
    private const int DwmncrpDisabled = 1;
    private const int DwmwaCloak = 13;
    private const int DwmwaWindowCornerPreference = 33;
    private const int DwmwaBorderColor = 34;
    private const int DwmwaColorNone = unchecked((int)0xFFFFFFFE);

    private const int SwHide = 0;
    private const uint SwpNosize = 0x0001;
    private const uint SwpNomove = 0x0002;
    private const uint SwpNozorder = 0x0004;
    private const uint SwpNoactivate = 0x0010;
    private const uint SwpHidewindow = 0x0080;
    private const uint GwOwner = 4;
    private const uint GaRootOwner = 3;
    private const uint AsfwAny = unchecked((uint)-1);

    /// <summary>
    /// Restores DWM non-client shadow/corners, uncloaks the HWND, and restores the registered Appearance backdrop before showing.
    /// </summary>
    public static void PrepareShow(
        Window window,
        IntPtr hwnd,
        bool applyCardChrome = false,
        int cornerPreference = DwmCornerRound,
        bool restoreAppearanceBackdrop = true,
        SystemBackdrop? fallbackBackdrop = null)
    {
        if (hwnd != IntPtr.Zero)
        {
            var cloak = 0;
            _ = DwmSetWindowAttribute(hwnd, DwmwaCloak, ref cloak, sizeof(int));
            var policy = DwmncrpUseWindowStyle;
            _ = DwmSetWindowAttribute(hwnd, DwmwaNcRenderingPolicy, ref policy, sizeof(int));
            if (applyCardChrome)
            {
                var corner = cornerPreference;
                _ = DwmSetWindowAttribute(hwnd, DwmwaWindowCornerPreference, ref corner, sizeof(int));
                var noBorder = DwmwaColorNone;
                _ = DwmSetWindowAttribute(hwnd, DwmwaBorderColor, ref noBorder, sizeof(int));
            }
        }

        if (restoreAppearanceBackdrop)
        {
            Appearance.SetBackdropSuspended(window, false);
        }
        else if (fallbackBackdrop is not null && window.SystemBackdrop is null)
        {
            try { window.SystemBackdrop = fallbackBackdrop; } catch { }
        }
    }

    /// <summary>
    /// Cancels animations/timers, clears SystemBackdrop and DWM shadow/composition state, and hides via both AppWindow.Hide and ShowWindow(SW_HIDE).
    /// </summary>
    public static void SafeHide(Window window, IntPtr hwnd, Action? cancelAnimations = null, bool clearBackdrop = true)
    {
        try { cancelAnimations?.Invoke(); } catch { }

        if (clearBackdrop)
        {
            Appearance.SetBackdropSuspended(window, true);
            try { window.SystemBackdrop = null; } catch { }
        }

        if (hwnd != IntPtr.Zero)
        {
            var policy = DwmncrpDisabled;
            _ = DwmSetWindowAttribute(hwnd, DwmwaNcRenderingPolicy, ref policy, sizeof(int));
            var cloak = 1;
            _ = DwmSetWindowAttribute(hwnd, DwmwaCloak, ref cloak, sizeof(int));
        }

        try { window.AppWindow.Hide(); } catch { }

        if (hwnd != IntPtr.Zero)
        {
            _ = ShowWindow(hwnd, SwHide);
            _ = SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, SwpHidewindow | SwpNoactivate | SwpNomove | SwpNosize | SwpNozorder);
        }
    }

    /// <summary>
    /// Reliably moves foreground activation to <paramref name="hwnd"/> so subsequent deactivation transitions fire.
    /// </summary>
    public static bool TryForceForeground(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return false;
        if (GetForegroundWindow() == hwnd) return true;

        _ = AllowSetForegroundWindow(AsfwAny);
        if (SetForegroundWindow(hwnd) && GetForegroundWindow() == hwnd) return true;

        var fg = GetForegroundWindow();
        var fgThread = fg != IntPtr.Zero ? GetWindowThreadProcessId(fg, out _) : 0u;
        var curThread = GetCurrentThreadId();
        if (fgThread != 0 && fgThread != curThread && AttachThreadInput(curThread, fgThread, true))
        {
            try
            {
                _ = BringWindowToTop(hwnd);
                _ = SetForegroundWindow(hwnd);
            }
            finally
            {
                _ = AttachThreadInput(curThread, fgThread, false);
            }
        }
        else
        {
            _ = BringWindowToTop(hwnd);
            _ = SetForegroundWindow(hwnd);
        }

        return GetForegroundWindow() == hwnd;
    }

    /// <summary>
    /// True when <paramref name="candidateHwnd"/> is a child or owned popup (e.g., MenuFlyout, ComboBox, ToolTip) of <paramref name="ownerHwnd"/>.
    /// </summary>
    public static bool IsOwnedPopup(IntPtr candidateHwnd, IntPtr ownerHwnd)
    {
        if (candidateHwnd == IntPtr.Zero || ownerHwnd == IntPtr.Zero || candidateHwnd == ownerHwnd) return false;
        if (IsChild(ownerHwnd, candidateHwnd)) return true;
        if (GetAncestor(candidateHwnd, GaRootOwner) == ownerHwnd) return true;

        var cur = candidateHwnd;
        for (var i = 0; i < 8 && cur != IntPtr.Zero; i++)
        {
            var owner = GetWindow(cur, GwOwner);
            if (owner == IntPtr.Zero) break;
            if (owner == ownerHwnd) return true;
            cur = owner;
        }

        return false;
    }

    public static bool IsWindowVisibleNative(IntPtr hwnd) => hwnd != IntPtr.Zero && IsWindowVisible(hwnd);

    public static IntPtr GetForegroundNative() => GetForegroundWindow();

    /// <summary>
    /// Dismisses any open ContentDialog or Popup hosted under <paramref name="xamlRoot"/> before closing its owner window.
    /// </summary>
    public static void CloseOpenPopups(XamlRoot? xamlRoot)
    {
        if (xamlRoot is null) return;
        try
        {
            foreach (var popup in VisualTreeHelper.GetOpenPopupsForXamlRoot(xamlRoot).ToArray())
            {
                if (popup.Child is ContentDialog dialog)
                {
                    try { dialog.Hide(); } catch { }
                }
                else
                {
                    try { popup.IsOpen = false; } catch { }
                }
            }
        }
        catch { }
    }

    /// <summary>
    /// Closes every open tooltip under <paramref name="xamlRoot"/> while its tree is still alive. A tooltip left open until the
    /// XAML core shuts down keeps its input handlers on a root that is already gone, and its destructor then ends the process
    /// with an access violation in Microsoft.UI.Xaml.dll (Tab to a button, then Alt+F4). Tooltip popups are not light-dismiss,
    /// so <see cref="CloseOpenPopups"/> does not reach them.
    /// </summary>
    public static void CloseOpenToolTips(XamlRoot? xamlRoot)
    {
        if (xamlRoot is null) return;
        try
        {
            var popups = VisualTreeHelper.GetOpenPopupsForXamlRoot(xamlRoot);
            for (var i = popups.Count - 1; i >= 0; i--)
            {
                if (popups[i].Child is ToolTip { IsOpen: true } tip)
                {
                    try { tip.IsOpen = false; } catch { }
                }
            }
        }
        catch { }
    }

    /// <summary>
    /// Every window calls this once from its constructor: its tooltips are closed in the last steps of closing (the closing
    /// notification and Closed), never later. It changes nothing else about how the window closes.
    /// </summary>
    public static void CloseToolTipsWhenClosing(Window window)
    {
        try { window.AppWindow.Closing += (_, _) => CloseOpenToolTips(window.Content?.XamlRoot); } catch { }
        window.Closed += (_, _) => CloseOpenToolTips(window.Content?.XamlRoot);
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hWnd, int attribute, ref int value, int size);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(IntPtr hWnd, int command);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool BringWindowToTop(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AllowSetForegroundWindow(uint dwProcessId);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, [MarshalAs(UnmanagedType.Bool)] bool fAttach);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsChild(IntPtr hWndParent, IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetAncestor(IntPtr hWnd, uint gaFlags);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr hWnd);
}
