using System.Runtime.InteropServices;
using DeskPal.Core;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Portal.Shell.Flyouts;
using Windows.Graphics;

namespace DeskPal;

// Where the tray icon is, in physical screen pixels.
public readonly record struct TrayAnchor(int Left, int Top, int Right, int Bottom)
{
    // The icon's own rect when the shell knows it, else the cursor (the click that opened the panel was on the icon).
    public static TrayAnchor Get(Guid iconId)
    {
        if (iconId != Guid.Empty)
        {
            var id = new NotifyIconIdentifier { CbSize = (uint)Marshal.SizeOf<NotifyIconIdentifier>(), GuidItem = iconId };
            if (Shell_NotifyIconGetRect(ref id, out var r) == 0 && r.Right > r.Left && r.Bottom > r.Top)
                return new TrayAnchor(r.Left, r.Top, r.Right, r.Bottom);
        }
        GetCursorPos(out var p);
        return new TrayAnchor(p.X, p.Y, p.X + 1, p.Y + 1);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NotifyIconIdentifier
    {
        public uint CbSize;
        public IntPtr Wnd;
        public uint Id;
        public Guid GuidItem;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point { public int X, Y; }

    [DllImport("shell32.dll")]
    private static extern int Shell_NotifyIconGetRect(ref NotifyIconIdentifier identifier, out Rect rect);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out Point point);
}

public enum TaskbarEdge { Bottom, Top, Left, Right }

// The card's rect, its monitor's work area and the tray icon, all in physical pixels, plus the monitor's scale.
public sealed record PanelPlacement(RectInt32 Card, RectInt32 Work, TaskbarEdge Edge, double Scale, RectInt32 Anchor);

// Shared behaviour of the two tray panels: borderless acrylic popup that opens next to the tray icon, takes focus,
// and hides via LightDismissFlyoutController on click outside, on Esc, on system lifecycle events, and when told to.
public sealed class TrayPanelHost
{
    private const int GapDip = 8;

    private readonly Window _window;
    private readonly FrameworkElement _root;
    private readonly ScrollViewer? _scroller;
    private readonly LightDismissFlyoutController _controller;
    private int _widthDip;
    private TrayAnchor _anchor;
    // Knows the window's outer size minus its client area (the invisible resize frame), and when a layout has to end.
    private readonly PanelSizing _sizing = new();
    private double _scale = 1;
    // The tallest the panel may be, in pixels.
    private int _room;
    // How often the window was really moved or sized since it opened; debug runs log it.
    private int _moves;

    // Panels whose content widens with the text size change this before Show or Relayout.
    public int WidthDip { get => _widthDip; set => _widthDip = value; }

    // scroller: the part that gives way when the work area is too short for the whole content.
    public TrayPanelHost(Window window, FrameworkElement root, int widthDip, LightDismissFlyoutController? controller = null, ScrollViewer? scroller = null)
    {
        _scroller = scroller;
        _window = window;
        _root = root;
        _widthDip = widthDip;
        _controller = controller ?? new LightDismissFlyoutController(window, root, FlyoutWindowTeardown.DwmCornerRound);
        _controller.Dismissed += _ => Hidden?.Invoke();
        // The content can change after it was measured (a status line appearing, text wrapping at the real width): when the
        // window's client area no longer matches what the content needs, size it again so the last row is never cut off.
        _root.LayoutUpdated += (_, _) => TickGuard.Run("tray-panel-fit", FitToContent);
    }

    public bool IsOpen => _controller.IsOpen;

    // Edit mode: Esc first steps out of it (return true to consume the key), and focus loss does not hide the card.
    public Func<bool>? EscapeIntercept { get => _controller.EscapeIntercept; set => _controller.EscapeIntercept = value; }
    public Func<bool>? KeepOnFocusLoss { get => _controller.KeepOnFocusLoss; set => _controller.KeepOnFocusLoss = value; }
    public Action? CancelAnimations { get => _controller.CancelAnimations; set => _controller.CancelAnimations = value; }

    // A floating companion window (Bloop) that may take the foreground without dismissing the card.
    public IntPtr CompanionHwnd { get => _controller.CompanionHwnd; set => _controller.CompanionHwnd = value; }
    public Func<bool>? CompanionInteracting { get => _controller.CompanionInteracting; set => _controller.CompanionInteracting = value; }
    public Func<long>? CompanionReleaseTick { get => _controller.CompanionReleaseTick; set => _controller.CompanionReleaseTick = value; }

    public IntPtr Hwnd => _controller.Hwnd;

    // Where the card last went, the work area around it and which edge the taskbar is on.
    public PanelPlacement? Placement { get; private set; }

    public event Action<PanelPlacement>? Placed;

    public event Action? Hidden;

    // A click on the tray icon deactivates an open panel before the icon's own click arrives; that click is the "toggle off".
    public bool JustDeactivated => _controller.JustDeactivated;

    public TrayClickAction HandleTrayClick() => _controller.HandleTrayClick();

    public void Show(TrayAnchor anchor)
    {
        _anchor = anchor;
        _sizing.Open();
        _moves = 0;
        _controller.Show(Layout);
    }

    public void Hide() => _controller.Hide(FlyoutDismissReason.ProgrammaticHide);

    public void Quit() => _controller.Quit();

    // Re-measures the content (for panels whose height changes) and keeps the same edge against the taskbar.
    public void Relayout()
    {
        _sizing.Relayout();
        _controller.Relayout(Layout);
    }

    // Debug: runs the deactivation handler in-process, as the shell does when another window takes the foreground.
    public void DebugDeactivate() => _controller.DebugDeactivate();

    private void FitToContent()
    {
        if (!IsOpen || Placement is null || _root.DesiredSize.Height <= 0) return;
        var outer = _window.AppWindow.Size;
        var client = _window.AppWindow.ClientSize;
        var own = PanelContent.OwnHeight(_root.DesiredSize.Height, _root.ActualHeight, client.Height / _scale, _scroller?.ScrollableHeight ?? 0);
        if (_sizing.NeedsCorrection((int)Math.Ceiling(own * _scale), _room, outer.Width, outer.Height, client.Width, client.Height)) Layout();
    }

    // Sizing the window can teach something new about it (its frame, another monitor's scale), so it may take a second
    // pass; PanelSizing ends it after a few, whatever Windows answers.
    private void Layout()
    {
        _sizing.BeginLayout();
        PanelPlacement placement;
        do placement = Place();
        while (AnotherPass(placement.Card));
        Placement = placement;
        Placed?.Invoke(placement);
    }

    private bool AnotherPass(RectInt32 asked)
    {
        var outer = _window.AppWindow.Size;
        var client = _window.AppWindow.ClientSize;
        return _sizing.AnotherPass(asked.Width, asked.Height, outer.Width, outer.Height, client.Width, client.Height);
    }

    private PanelPlacement Place()
    {
        var anchor = new Rect { Left = _anchor.Left, Top = _anchor.Top, Right = _anchor.Right, Bottom = _anchor.Bottom };
        var monitor = MonitorFromRect(ref anchor, 2 /* MONITOR_DEFAULTTONEAREST */);
        var info = new MonitorInfo { CbSize = Marshal.SizeOf<MonitorInfo>() };
        GetMonitorInfo(monitor, ref info);
        var scale = GetDpiForMonitor(monitor, 0, out var dpiX, out _) == 0 ? dpiX / 96.0 : 1.0;

        var work = info.Work;
        var gap = (int)Math.Round(GapDip * scale);
        var w = (int)Math.Round(_widthDip * scale);
        if (w > work.Right - work.Left - 2 * gap) w = work.Right - work.Left - 2 * gap;
        _scale = scale;
        // Measured at the width the client area really gets, so text wraps here as it does on screen.
        _root.Measure(new Windows.Foundation.Size(Math.Max(1, (w - _sizing.FrameWidth) / scale), double.PositiveInfinity));
        var wanted = (int)Math.Ceiling(_root.DesiredSize.Height * scale) + _sizing.FrameHeight;
        var fit = PanelFit.Vertical(wanted, work.Top, work.Bottom, gap, 0);
        var h = fit.Height;
        _room = work.Bottom - work.Top - 2 * gap;
        var cx = (anchor.Left + anchor.Right) / 2;
        var cy = (anchor.Top + anchor.Bottom) / 2;
        var mon = info.Monitor;

        int x, y;
        TaskbarEdge edge;
        if (work.Bottom < mon.Bottom) edge = TaskbarEdge.Bottom;
        else if (work.Top > mon.Top) edge = TaskbarEdge.Top;
        else if (work.Right < mon.Right) edge = TaskbarEdge.Right;
        else if (work.Left > mon.Left) edge = TaskbarEdge.Left;
        else
        {
            // Auto-hidden taskbar: the whole monitor is work area, so go by the nearest screen edge.
            var dl = cx - mon.Left; var dr = mon.Right - cx; var dt = cy - mon.Top; var db = mon.Bottom - cy;
            var min = Math.Min(Math.Min(dl, dr), Math.Min(dt, db));
            edge = min == db ? TaskbarEdge.Bottom : min == dt ? TaskbarEdge.Top : min == dr ? TaskbarEdge.Right : TaskbarEdge.Left;
        }
        switch (edge)
        {
            case TaskbarEdge.Bottom: x = cx - w / 2; y = work.Bottom - h - gap; break;
            case TaskbarEdge.Top: x = cx - w / 2; y = work.Top + gap; break;
            case TaskbarEdge.Right: x = work.Right - w - gap; y = cy - h / 2; break;
            default: x = work.Left + gap; y = cy - h / 2; break;
        }
        x = Math.Max(work.Left + gap, Math.Min(x, work.Right - w - gap));
        y = PanelFit.Vertical(wanted, work.Top, work.Bottom, gap, y).Top;
        var window = _window.AppWindow;
        if (window.Position.X != x || window.Position.Y != y || window.Size.Width != w || window.Size.Height != h)
        {
            window.MoveAndResize(new RectInt32(x, y, w, h));
            _moves++;
            if (AppData.IsDebugRun) Logger.Log($"panel move {_moves} since opening, {_window.GetType().Name}: {x},{y} {w}x{h}");
        }
        return new PanelPlacement(new RectInt32(x, y, w, h),
            new RectInt32(work.Left, work.Top, work.Right - work.Left, work.Bottom - work.Top), edge, scale,
            new RectInt32(anchor.Left, anchor.Top, anchor.Right - anchor.Left, anchor.Bottom - anchor.Top));
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int CbSize;
        public Rect Monitor;
        public Rect Work;
        public uint Flags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromRect(ref Rect rect, uint flags);

    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint dpiX, out uint dpiY);
}
