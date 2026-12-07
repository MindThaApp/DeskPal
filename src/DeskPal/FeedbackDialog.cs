using System.Runtime.InteropServices.WindowsRuntime;
using DeskPal.Core;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage.Streams;

namespace DeskPal;

/// <summary>
/// App-wide local feedback history store in <see cref="AppData.Dir"/> and live change notification.
/// </summary>
internal static class FeedbackHistory
{
    private static readonly LocalFeedbackStore Store = new(Path.Combine(AppData.Dir, "feedback-history.json"));

    public static event Action? Changed;

    public static IReadOnlyList<LocalFeedbackEntry> Load() => Store.Load();

    public static bool Add(FeedbackPayload payload, bool sentToDeveloper)
    {
        var saved = Store.Add(payload, sentToDeveloper);
        Changed?.Invoke();
        return saved;
    }

    public static bool Clear()
    {
        var cleared = Store.Clear();
        Changed?.Invoke();
        return cleared;
    }
}

/// <summary>
/// In-app Send feedback dialog supporting Idea / Problem / Praise, optional Desk Pal window-only screenshot
/// via PrintWindow, a live preview of the redacted payload before sending, Sentry user-feedback submission
/// respecting opt-out rules, and local-only history logging.
/// </summary>
internal static class FeedbackDialog
{
    private static bool _open;

    public static async void Show(XamlRoot? root, SettingsHub hub, nint windowHandle, string? activePage = null)
    {
        if (_open || root is null) return;
        _open = true;
        byte[]? screenshotPng = null;
        var canSend = FeedbackPayloadBuilder.CanSendToDeveloper(hub.Settings.CrashReports);

        var typePicker = new RadioButtons
        {
            Header = Loc.Get("Feedback_TypeHeader"),
            MaxColumns = 3,
        };
        var ideaItem = new RadioButton { Content = Loc.Get("Feedback_Type_Idea"), Tag = FeedbackType.Idea };
        var problemItem = new RadioButton { Content = Loc.Get("Feedback_Type_Problem"), Tag = FeedbackType.Problem };
        var praiseItem = new RadioButton { Content = Loc.Get("Feedback_Type_Praise"), Tag = FeedbackType.Praise };
        ToolTipService.SetToolTip(ideaItem, Loc.Get("Feedback_Type_Idea_Tip"));
        ToolTipService.SetToolTip(problemItem, Loc.Get("Feedback_Type_Problem_Tip"));
        ToolTipService.SetToolTip(praiseItem, Loc.Get("Feedback_Type_Praise_Tip"));
        typePicker.Items.Add(ideaItem);
        typePicker.Items.Add(problemItem);
        typePicker.Items.Add(praiseItem);
        typePicker.SelectedIndex = 0;

        var messageBox = new TextBox
        {
            Header = Loc.Get("Feedback_MessageHeader"),
            PlaceholderText = Loc.Get("Feedback_MessagePlaceholder"),
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 96,
            MaxHeight = 160,
            MaxLength = FeedbackPayloadBuilder.MaxMessageLength,
        };
        AutomationProperties.SetName(messageBox, Loc.Get("Feedback_MessageHeader"));

        var screenshotCheck = new CheckBox
        {
            Content = Loc.Get("Feedback_IncludeScreenshot"),
            IsEnabled = windowHandle != 0,
        };
        ToolTipService.SetToolTip(screenshotCheck, Loc.Get("Feedback_IncludeScreenshot_Tip"));
        AutomationProperties.SetName(screenshotCheck, Loc.Get("Feedback_IncludeScreenshot"));
        AutomationProperties.SetHelpText(screenshotCheck, Loc.Get("Feedback_IncludeScreenshot_Tip"));

        var thumbnailImage = new Image
        {
            MaxHeight = 110,
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Left,
            Visibility = Visibility.Collapsed,
        };
        AutomationProperties.SetName(thumbnailImage, Loc.Get("Feedback_ScreenshotPreviewName"));

        var optOutBar = new InfoBar
        {
            Severity = InfoBarSeverity.Informational,
            IsClosable = false,
            IsOpen = !canSend,
            Message = Loc.Get("Feedback_OptOutNotice"),
        };

        var previewHeader = new TextBlock
        {
            Text = Loc.Get("Feedback_PreviewHeader"),
            FontWeight = FontWeights.SemiBold,
        };
        var previewText = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12,
            Opacity = 0.85,
            IsTextSelectionEnabled = true,
        };
        var previewCard = new Border
        {
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(12, 8, 12, 8),
            BorderThickness = new Thickness(1),
            Background = (Brush)Application.Current.Resources["CardBackgroundFillColorDefaultBrush"],
            BorderBrush = (Brush)Application.Current.Resources["CardStrokeColorDefaultBrush"],
            Child = new StackPanel
            {
                Spacing = 4,
                Children = { previewHeader, previewText },
            },
        };

        var statusBar = new InfoBar
        {
            IsOpen = false,
            IsClosable = false,
        };

        var layout = new Grid
        {
            RowSpacing = 10,
            MinWidth = 440,
            MaxWidth = 520,
        };
        for (var i = 0; i < 6; i++)
        {
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }

        Grid.SetRow(optOutBar, 0);
        Grid.SetRow(typePicker, 1);
        Grid.SetRow(messageBox, 2);
        var screenshotPanel = new StackPanel { Spacing = 6, Children = { screenshotCheck, thumbnailImage } };
        Grid.SetRow(screenshotPanel, 3);
        Grid.SetRow(previewCard, 4);
        Grid.SetRow(statusBar, 5);

        layout.Children.Add(optOutBar);
        layout.Children.Add(typePicker);
        layout.Children.Add(messageBox);
        layout.Children.Add(screenshotPanel);
        layout.Children.Add(previewCard);
        layout.Children.Add(statusBar);

        var scroll = new ScrollViewer
        {
            Content = layout,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            MaxHeight = 520,
        };

        var dialog = new ContentDialog
        {
            XamlRoot = root,
            Title = Loc.Get("Feedback_DialogTitle"),
            Content = scroll,
            PrimaryButtonText = Loc.Get(canSend ? "Feedback_SendButton" : "Feedback_SaveLocalButton"),
            CloseButtonText = Loc.Get("Language_CancelButton"),
            DefaultButton = ContentDialogButton.Primary,
            IsPrimaryButtonEnabled = false,
        };

        FeedbackType SelectedType() => typePicker.SelectedItem is RadioButton { Tag: FeedbackType t } ? t : FeedbackType.Idea;

        string TypeDisplayName(FeedbackType type) => type switch
        {
            FeedbackType.Problem => Loc.Get("Feedback_Type_Problem"),
            FeedbackType.Praise => Loc.Get("Feedback_Type_Praise"),
            _ => Loc.Get("Feedback_Type_Idea"),
        };

        FeedbackPayload? BuildCurrentPayload() => FeedbackPayloadBuilder.Build(
            new FeedbackDraft(
                SelectedType(),
                messageBox.Text,
                screenshotCheck.IsChecked == true,
                CrashReporting.ReleaseText,
                activePage),
            CrashReporting.SharedRedactor,
            screenshotPng);

        void RefreshPreview()
        {
            var payload = BuildCurrentPayload();
            dialog.IsPrimaryButtonEnabled = payload is not null;

            var typeName = TypeDisplayName(SelectedType());
            var body = payload?.RedactedMessage ?? Loc.Get("Feedback_PreviewEmpty");
            var shotText = payload is { HasScreenshot: true }
                ? Loc.Format("Feedback_PreviewScreenshotYes", FeedbackPayloadBuilder.FormatByteSize(payload.ScreenshotBytes))
                : Loc.Get("Feedback_PreviewScreenshotNo");
            var channel = Loc.Get(canSend ? "Feedback_PreviewChannelSentry" : "Feedback_PreviewChannelLocal");

            var lines = new List<string>
            {
                Loc.Format("Feedback_PreviewType", typeName),
                Loc.Format("Feedback_PreviewVersion", CrashReporting.ReleaseText),
            };
            if (!string.IsNullOrWhiteSpace(activePage))
            {
                lines.Add(Loc.Format("Feedback_PreviewPage", CrashReporting.SharedRedactor.Redact(activePage) ?? activePage));
            }
            lines.Add(Loc.Format("Feedback_PreviewScreenshot", shotText));
            lines.Add(channel);
            lines.Add(string.Empty);
            lines.Add(body);
            previewText.Text = string.Join(Environment.NewLine, lines);
        }

        async void OnScreenshotChecked(object sender, RoutedEventArgs e)
        {
            if (windowHandle == 0)
            {
                screenshotCheck.IsChecked = false;
                return;
            }

            screenshotCheck.IsEnabled = false;
            try
            {
                screenshotPng = await WindowCapture.CaptureWindowPngAsync(windowHandle);
                if (screenshotPng is { Length: > 0 })
                {
                    using var stream = new InMemoryRandomAccessStream();
                    await stream.WriteAsync(screenshotPng.AsBuffer());
                    stream.Seek(0);
                    var bmp = new BitmapImage();
                    await bmp.SetSourceAsync(stream);
                    thumbnailImage.Source = bmp;
                    thumbnailImage.Visibility = Visibility.Visible;
                }
                else
                {
                    screenshotCheck.IsChecked = false;
                    thumbnailImage.Source = null;
                    thumbnailImage.Visibility = Visibility.Collapsed;
                }
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                Logger.Log("feedback screenshot preview failed: " + ex.Message);
                screenshotPng = null;
                screenshotCheck.IsChecked = false;
                thumbnailImage.Source = null;
                thumbnailImage.Visibility = Visibility.Collapsed;
            }
            finally
            {
                screenshotCheck.IsEnabled = windowHandle != 0;
                RefreshPreview();
            }
        }

        void OnScreenshotUnchecked(object sender, RoutedEventArgs e)
        {
            screenshotPng = null;
            thumbnailImage.Source = null;
            thumbnailImage.Visibility = Visibility.Collapsed;
            RefreshPreview();
        }

        void OnTypeChanged(object sender, SelectionChangedEventArgs e) => RefreshPreview();
        void OnMessageChanged(object sender, TextChangedEventArgs e) => RefreshPreview();

        async void OnPrimaryClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
        {
            var payload = BuildCurrentPayload();
            if (payload is null)
            {
                args.Cancel = true;
                return;
            }

            var deferral = args.GetDeferral();
            dialog.IsPrimaryButtonEnabled = false;
            try
            {
                var outcome = canSend
                    ? await CrashReporting.SendFeedbackAsync(payload, screenshotPng)
                    : FeedbackSendOutcome.SavedLocallyOnly;

                FeedbackHistory.Add(payload, sentToDeveloper: outcome == FeedbackSendOutcome.Sent);

                if (outcome == FeedbackSendOutcome.Failed)
                {
                    statusBar.Severity = InfoBarSeverity.Warning;
                    statusBar.Message = Loc.Get("Feedback_SendFailedSavedLocal");
                    statusBar.IsOpen = true;
                }
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                Logger.Log("feedback submit failed: " + ex.Message);
                FeedbackHistory.Add(payload, sentToDeveloper: false);
            }
            finally
            {
                deferral.Complete();
            }
        }

        typePicker.SelectionChanged += OnTypeChanged;
        messageBox.TextChanged += OnMessageChanged;
        screenshotCheck.Checked += OnScreenshotChecked;
        screenshotCheck.Unchecked += OnScreenshotUnchecked;
        dialog.PrimaryButtonClick += OnPrimaryClick;
        RefreshPreview();

        try
        {
            await dialog.ShowAsync();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Logger.Log("feedback dialog failed: " + ex.Message);
        }
        finally
        {
            typePicker.SelectionChanged -= OnTypeChanged;
            messageBox.TextChanged -= OnMessageChanged;
            screenshotCheck.Checked -= OnScreenshotChecked;
            screenshotCheck.Unchecked -= OnScreenshotUnchecked;
            dialog.PrimaryButtonClick -= OnPrimaryClick;
            thumbnailImage.Source = null;
            screenshotPng = null;
            _open = false;
        }
    }
}
