using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;

namespace DeskPal;

// Shared InfoBar content and "Copy details" builder: WinUI InfoBar.Message is not selectable, so messages live in a
// selectable TextBlock inside InfoBar.Content alongside any secondary links and a Copy details button on errors.
internal static class NoticeBar
{
    public static void CopyToClipboard(string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        var package = new DataPackage();
        package.SetText(text);
        Clipboard.SetContent(package);
    }

    public static Button CreateCopyDetailsButton(string automationId, Func<string> getDetails, string tickName = "copy-details")
    {
        var button = new Button { VerticalAlignment = VerticalAlignment.Center };
        ConfigureCopyDetailsButton(button, automationId, getDetails, tickName);
        return button;
    }

    public static void ConfigureCopyDetailsButton(Button button, string automationId, Func<string> getDetails, string tickName = "copy-details")
    {
        var label = Loc.Get("Common_CopyDetails");
        var tip = Loc.Get("Common_CopyDetails_Tip");
        button.Content = label;
        AutomationProperties.SetAutomationId(button, automationId);
        AutomationProperties.SetName(button, label);
        ToolTipService.SetToolTip(button, tip);
        AutomationProperties.SetHelpText(button, tip);
        button.Click += (_, _) => TickGuard.Run(tickName, () => CopyToClipboard(getDetails()));
    }

    public static TextBlock SelectableText(string text) => new()
    {
        Text = text,
        TextWrapping = TextWrapping.Wrap,
        IsTextSelectionEnabled = true,
    };

    public static void SetContent(
        InfoBar bar,
        string message,
        bool showCopyDetails = false,
        string? copyAutomationId = null,
        Func<string>? getDetails = null,
        params FrameworkElement[] extraActions)
    {
        bar.Message = string.Empty;
        var body = new StackPanel
        {
            Spacing = 8,
            Margin = new Thickness(0, string.IsNullOrEmpty(bar.Title) ? 6 : 0, 0, 10),
        };
        if (!string.IsNullOrEmpty(message))
            body.Children.Add(SelectableText(message));

        var actions = new List<FrameworkElement>(extraActions);
        if (showCopyDetails && getDetails is not null)
            actions.Add(CreateCopyDetailsButton(copyAutomationId ?? "CopyDetailsButton", getDetails));

        if (actions.Count > 0)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            foreach (var item in actions) row.Children.Add(item);
            body.Children.Add(row);
        }

        bar.Content = body;
    }

    public static void Show(
        InfoBar bar,
        InfoBarSeverity severity,
        string message,
        string? actionLabel = null,
        string? actionTip = null,
        Action? onAction = null,
        string? actionAutomationId = null,
        bool copyDetails = false,
        string? copyAutomationId = null,
        Func<string>? getDetails = null)
    {
        bar.Severity = severity;
        SetContent(bar, message, showCopyDetails: copyDetails, copyAutomationId: copyAutomationId, getDetails: getDetails);
        if (onAction is not null && actionLabel is not null)
        {
            var action = new Button { Content = actionLabel };
            ToolTipService.SetToolTip(action, actionTip ?? actionLabel);
            AutomationProperties.SetName(action, actionLabel);
            AutomationProperties.SetHelpText(action, actionTip ?? actionLabel);
            if (!string.IsNullOrEmpty(actionAutomationId))
                AutomationProperties.SetAutomationId(action, actionAutomationId);
            action.Click += (_, _) => onAction();
            bar.ActionButton = action;
        }
        else
        {
            bar.ActionButton = null;
        }
        bar.Visibility = Visibility.Visible;
        bar.IsOpen = true;
    }

    public static void Clear(InfoBar bar)
    {
        bar.Visibility = Visibility.Collapsed;
        bar.ActionButton = null;
        bar.Content = null;
    }
}
