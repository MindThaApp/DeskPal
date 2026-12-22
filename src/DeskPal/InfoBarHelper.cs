using DeskPal.Core;
using DeskPal.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;

namespace DeskPal;

// Shared InfoBar content builder and redacted clipboard copy helper (mirrors MainWindow.CopyGuardDetails).
internal static class InfoBarHelper
{
    public static void CopyDetails(string rawText)
    {
        var redacted = CrashReportRedactor.ForThisPc(AppContext.BaseDirectory).Redact(rawText);
        var package = new DataPackage();
        package.SetText(redacted);
        Clipboard.SetContent(package);
    }

    public static (string DisplayMessage, string CopyDetails) DescribeError(
        string title,
        string message,
        PortalErrorCode? code = null,
        string? rawDetail = null)
    {
        string? codeLine = null;
        string? recovery = null;
        string? errorMsg = null;
        if (code is { } c)
        {
            var (_, msgKey, recKey) = PortalErrorInfo.KeysFor(c);
            codeLine = Loc.Format("Error_CodeLabel", c.ToString());
            errorMsg = Loc.Get(msgKey);
            recovery = Loc.Get(recKey);
        }

        var parts = new List<string> { message };
        if (!string.IsNullOrWhiteSpace(errorMsg) && !string.Equals(errorMsg, message, StringComparison.Ordinal))
            parts.Add(errorMsg);
        if (!string.IsNullOrWhiteSpace(recovery))
            parts.Add(recovery);
        if (!string.IsNullOrWhiteSpace(codeLine))
            parts.Add(codeLine);

        var display = string.Join(" ", parts);
        var details = PortalErrorInfo.FormatDetails(
            title,
            message,
            code,
            codeLine,
            recovery,
            rawDetail,
            CrashReportRedactor.ForThisPc(AppContext.BaseDirectory));
        return (display, details);
    }

    public static void SetMessage(
        InfoBar bar,
        string title,
        string message,
        string? copyDetails = null,
        FrameworkElement? extraAction = null,
        string? copyButtonAutomationId = null)
    {
        bar.Title = title;
        bar.Message = "";
        AutomationProperties.SetName(bar, string.IsNullOrWhiteSpace(title) ? message : $"{title}. {message}");
        AutomationProperties.SetLiveSetting(bar, Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Polite);

        var body = new TextBlock
        {
            Text = message,
            TextWrapping = TextWrapping.Wrap,
            IsTextSelectionEnabled = true,
            Margin = new Thickness(0, 0, 0, copyDetails is not null || extraAction is not null ? 4 : 8),
        };

        var panel = new StackPanel { Spacing = 4 };
        panel.Children.Add(body);

        if (extraAction is not null || copyDetails is not null)
        {
            if (extraAction is not null)
            {
                if (ReferenceEquals(bar.Content, extraAction)) bar.Content = null;
                else if (extraAction.Parent is ContentControl cc) cc.Content = null;
                else if (extraAction.Parent is Panel oldParent) oldParent.Children.Remove(extraAction);
            }
            var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Margin = new Thickness(0, 0, 0, 6) };
            if (extraAction is not null)
                actions.Children.Add(extraAction);
            if (copyDetails is not null)
            {
                var copy = new HyperlinkButton
                {
                    Style = DpStyles.Link,
                    Content = Loc.Get("Common_CopyDetails"),
                    Padding = new Thickness(0),
                };
                ToolTipService.SetToolTip(copy, Loc.Get("Common_CopyDetails_Tip"));
                AutomationProperties.SetName(copy, Loc.Get("Common_CopyDetails"));
                AutomationProperties.SetHelpText(copy, Loc.Get("Common_CopyDetails_Tip"));
                if (!string.IsNullOrEmpty(copyButtonAutomationId))
                    AutomationProperties.SetAutomationId(copy, copyButtonAutomationId);
                var payload = copyDetails;
                copy.Click += (_, _) => TickGuard.Run("infobar-copy-details", () => CopyDetails(payload));
                actions.Children.Add(copy);
            }
            panel.Children.Add(actions);
        }

        bar.Content = panel;
    }
}
