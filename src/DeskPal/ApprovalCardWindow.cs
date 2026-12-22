using System.Runtime.InteropServices;
using Microsoft.UI.Text;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Portal.Shell.Flyouts;
using Windows.Graphics;
using WinRT.Interop;

namespace DeskPal;

// Asks once whether another app may change Desk Pal over the control pipe. Shown without taking focus; closing it counts as "Not now".
// Never really closed until the app exits (closing the last window would end the tray app), only hidden.
public sealed class ApprovalCardWindow : Window
{
    private const int WidthDip = 440;
    private const int HeightDip = 250;
    private const int MarginDip = 16;
    private readonly TextBlock _title = new() { FontWeight = FontWeights.SemiBold, FontSize = 16, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _body = new() { TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
    private readonly TextBlock _detail = new() { Style = DpStyles.Secondary, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, IsTextSelectionEnabled = true };
    private readonly IntPtr _hwnd;
    private readonly WindowLifecycleSubclass _lifecycle;
    private bool _answered = true;
    private bool _quit;

    public ApprovalCardWindow()
    {
        Title = Loc.Get("Approval_Title");
        SystemBackdrop = new Microsoft.UI.Xaml.Media.MicaBackdrop();
        Portal.Shell.Flyouts.FlyoutWindowTeardown.CloseToolTipsWhenClosing(this);
        _hwnd = WindowNative.GetWindowHandle(this);

        var allow = new Button { Content = Loc.Get("Approval_Allow"), Style = DpStyles.Primary, MinWidth = 96 };
        var notNow = new Button { Content = Loc.Get("Approval_NotNow"), MinWidth = 96 };
        AutomationProperties.SetName(allow, Loc.Get("Approval_Allow"));
        ToolTipService.SetToolTip(allow, Loc.Get("Approval_Allow_Tip"));
        AutomationProperties.SetHelpText(allow, Loc.Get("Approval_Allow_Tip"));
        AutomationProperties.SetAutomationId(allow, "ApprovalAllowButton");
        AutomationProperties.SetName(notNow, Loc.Get("Approval_NotNow"));
        AutomationProperties.SetAutomationId(notNow, "ApprovalNotNowButton");
        allow.Click += (_, _) => TickGuard.Run("approval-allow", () => Finish(true));
        notNow.Click += (_, _) => TickGuard.Run("approval-not-now", () => Finish(false));

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(notNow);
        buttons.Children.Add(allow);

        var panel = new StackPanel { Spacing = 8, Padding = new Thickness(20, 12, 20, 16) };
        panel.Children.Add(_title);
        panel.Children.Add(_body);
        panel.Children.Add(_detail);
        panel.Children.Add(buttons);
        Content = panel;
        Appearance.Register(this, panel, Appearance.Role.Chrome);
        // Granting access never happens from a stray Enter: Esc declines, Allow needs a deliberate click or Space on it.
        Keys.Wire(panel, () => Keys.Invoke(notNow), null);
        Keys.Annotate(notNow, Loc.Get("Approval_NotNow"), "Esc");

        var presenter = OverlappedPresenter.Create();
        presenter.IsResizable = false;
        presenter.IsMaximizable = false;
        presenter.IsMinimizable = false;
        presenter.IsAlwaysOnTop = true;
        AppWindow.SetPresenter(presenter);

        AppWindow.Closing += (_, e) =>
        {
            if (_quit) return;
            e.Cancel = true;
            TickGuard.Run("approval-close", () => Finish(false));
        };
        _lifecycle = new WindowLifecycleSubclass(_hwnd, subclassId: 104);
        _lifecycle.CloseRequested += () =>
        {
            if (_quit) return false;
            TickGuard.Run("approval-wm-close", () => Finish(false));
            return true;
        };
        _lifecycle.SystemLifecycleEvent += reason =>
        {
            if (reason is FlyoutDismissReason.SessionLock or FlyoutDismissReason.PowerSuspend or FlyoutDismissReason.ExplorerRestarted)
                TickGuard.Run("approval-sys-close", () => Finish(false));
        };
        Closed += (_, _) => _lifecycle.Dispose();
    }

    public event Action<bool>? Answered;

    public bool IsAsking => !_answered;

    public void Ask(string appName, string? detail)
    {
        _answered = false;
        _title.Text = Loc.Format("Approval_Question", appName);
        _body.Text = Loc.Format("Approval_Body", appName);
        _detail.Text = detail ?? "";
        Microsoft.UI.Xaml.Controls.ToolTipService.SetToolTip(_detail, string.IsNullOrEmpty(detail) ? null : detail);
        _detail.Visibility = string.IsNullOrEmpty(detail) ? Visibility.Collapsed : Visibility.Visible;
        var scale = GetDpiForWindow(_hwnd) / 96.0;
        var w = (int)(WidthDip * scale);
        var h = (int)(HeightDip * scale);
        var margin = (int)(MarginDip * scale);
        var work = DisplayArea.Primary.WorkArea;
        FlyoutWindowTeardown.PrepareShow(this, _hwnd, applyCardChrome: false, restoreAppearanceBackdrop: true);
        AppWindow.MoveAndResize(new RectInt32(work.X + work.Width - w - margin, work.Y + work.Height - h - margin, w, h));
        AppWindow.Show(false);
    }

    private void Finish(bool allow)
    {
        FlyoutWindowTeardown.SafeHide(this, _hwnd, clearBackdrop: true);
        if (_answered) return;
        _answered = true;
        Answered?.Invoke(allow);
    }

    public void Quit()
    {
        _quit = true;
        FlyoutWindowTeardown.SafeHide(this, _hwnd, clearBackdrop: true);
        _lifecycle.Dispose();
        try { Close(); } catch { }
    }

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);
}
