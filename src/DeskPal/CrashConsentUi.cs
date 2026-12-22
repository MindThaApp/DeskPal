using DeskPal.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace DeskPal;

// The one pre-ticked crash-report option, shared by the welcome wizard and the one-time note on Home.
// Ticking is On, unticking is Off (which also removes anything waiting); it saves at once.
internal static class CrashConsentUi
{
    public const string PrivacyUrl = "https://github.com/MindThaApp/desk-pal-privacy#crash-reports";

    public static UIElement Build(SettingsHub hub, Action? openPrivacySettings = null)
    {
        var s = hub.Settings;
        // The box sits on the first text line; clicking the sentence toggles it too. "What's sent" follows below, outside
        // the box, so its own click never toggles anything.
        var check = new CheckBox
        {
            MinWidth = 0,
            Padding = new Thickness(0),
            Margin = new Thickness(0, -2, 8, 0),
            VerticalAlignment = VerticalAlignment.Top,
            IsChecked = s.CrashReports != CrashReportingMode.Never,
        };
        AutomationProperties.SetName(check, Loc.Get("Crash_Consent"));
        AutomationProperties.SetHelpText(check, Loc.Get("Crash_OffHint"));
        ToolTipService.SetToolTip(check, Loc.Get("Crash_OffHint"));
        check.Click += (_, _) =>
        {
            s.CrashReports = check.IsChecked == true ? CrashReportingMode.Always : CrashReportingMode.Never;
            hub.Commit(false);
        };
        var text = new TextBlock { Text = Loc.Get("Crash_Consent"), TextWrapping = TextWrapping.Wrap };
        text.Tapped += (_, _) =>
        {
            check.IsChecked = check.IsChecked != true;
            s.CrashReports = check.IsChecked == true ? CrashReportingMode.Always : CrashReportingMode.Never;
            hub.Commit(false);
        };
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        // The reason, then a quiet second line saying where to turn it off.
        var hint = (TextBlock)Microsoft.UI.Xaml.Markup.XamlReader.Load("<TextBlock xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TextWrapping='Wrap' Margin='0,2,0,0' Foreground='{ThemeResource TextFillColorSecondaryBrush}' />");
        hint.Text = Loc.Get("Crash_OffHint");
        var words = new StackPanel();
        words.Children.Add(text);
        words.Children.Add(hint);
        Grid.SetColumn(words, 1);
        row.Children.Add(check);
        row.Children.Add(words);
        var link = new HyperlinkButton
        {
            Style = DpStyles.Link,
            Content = Loc.Get("Crash_WhatsSent"),
            NavigateUri = new Uri(PrivacyUrl),
            Padding = new Thickness(0),
        };
        AutomationProperties.SetName(link, Loc.Get("Crash_WhatsSent"));
        AutomationProperties.SetHelpText(link, Loc.Get("Crash_WhatsSent_Tip"));
        ToolTipService.SetToolTip(link, Loc.Get("Crash_WhatsSent_Tip"));
        var links = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 12,
            Margin = new Thickness(28, 2, 0, 0),
            Children = { link },
        };
        if (openPrivacySettings is not null)
        {
            var settingsLabel = Loc.Get("Home_OpenSettings.Content");
            var settingsTip = Loc.Get("About_CrashLink_Tip");
            var settingsLink = new HyperlinkButton
            {
                Style = DpStyles.Link,
                Content = settingsLabel,
                Padding = new Thickness(0),
            };
            ToolTipService.SetToolTip(settingsLink, settingsTip);
            AutomationProperties.SetName(settingsLink, settingsLabel);
            AutomationProperties.SetHelpText(settingsLink, settingsTip);
            AutomationProperties.SetAutomationId(settingsLink, "CrashNoticeSettingsLink");
            settingsLink.Click += (_, _) => TickGuard.Run("crash-notice-settings", openPrivacySettings);
            links.Children.Add(settingsLink);
        }
        var panel = new StackPanel { Spacing = 0 };
        panel.Children.Add(row);
        panel.Children.Add(links);
        return panel;
    }
}
