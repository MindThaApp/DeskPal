using DeskPal.Core;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace DeskPal;

// The Desk Pal Evolution (Pro) page: status, what Pro adds, what always stays free, and the trial / buy / restore buttons.
public sealed class ProPage : Page
{
    private const string StoreProductUrl = "ms-windows-store://pdp/?ProductId=9P25MTVTB600";
    private const string WebProductUrl = "https://apps.microsoft.com/detail/9P25MTVTB600";

    private readonly TextBlock _status = Line("");
    private readonly InfoBar _messageBar = new()
    {
        IsOpen = false,
        IsClosable = true,
        Visibility = Visibility.Collapsed,
    };
    private readonly Button _try = new() { Content = Loc.Get("Pro_TryFree"), Style = DpStyles.Primary };
    private readonly Button _buy = new();
    private readonly Button _restore = new() { Content = Loc.Get("Pro_Restore") };
    private readonly Button _openStore = new() { Content = Loc.Get("Pro_OpenStore") };
    private readonly ProgressRing _busy = new() { IsActive = false, Width = 20, Height = 20, Visibility = Visibility.Collapsed };
    private readonly VisualFirstCommand _storeCommand = new();
    private bool _working;
    private bool _summaryDismissed;
    private readonly Border _summary;

    public ProPage(MainContext ctx)
    {
        var badge = new ProBadge { HideWhenUnlocked = false };
        var titleText = PageKit.Title(Loc.Get("Pro_Title"));
        var title = new Grid { ColumnSpacing = 12 };
        title.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        title.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        title.Children.Add(titleText);
        Grid.SetColumn(badge, 1);
        title.Children.Add(badge);

        ToolTipService.SetToolTip(_try, Loc.Get("Pro_TryFree_Tip"));
        AutomationProperties.SetName(_try, Loc.Get("Pro_TryFree"));
        AutomationProperties.SetHelpText(_try, Loc.Get("Pro_TryFree_Tip"));
        AutomationProperties.SetAutomationId(_try, "ProTryButton");

        ToolTipService.SetToolTip(_buy, Loc.Get("Pro_Buy_Tip"));
        AutomationProperties.SetHelpText(_buy, Loc.Get("Pro_Buy_Tip"));
        AutomationProperties.SetAutomationId(_buy, "ProBuyButton");

        ToolTipService.SetToolTip(_restore, Loc.Get("Pro_Restore_Tip"));
        AutomationProperties.SetName(_restore, Loc.Get("Pro_Restore"));
        AutomationProperties.SetHelpText(_restore, Loc.Get("Pro_Restore_Tip"));
        AutomationProperties.SetAutomationId(_restore, "ProRestoreButton");

        ToolTipService.SetToolTip(_openStore, Loc.Get("Pro_OpenStore_Tip"));
        AutomationProperties.SetName(_openStore, Loc.Get("Pro_OpenStore"));
        AutomationProperties.SetHelpText(_openStore, Loc.Get("Pro_OpenStore_Tip"));
        AutomationProperties.SetAutomationId(_openStore, "ProOpenStoreButton");

        AutomationProperties.SetAutomationId(_messageBar, "ProMessageBar");
        AutomationProperties.SetLiveSetting(_messageBar, AutomationLiveSetting.Polite);
        _messageBar.Closed += (_, _) =>
        {
            _messageBar.Visibility = Visibility.Collapsed;
            _messageBar.ActionButton = null;
        };

        // Stacked, so long translations never push a button off the card.
        foreach (var b in new[] { _try, _buy, _restore, _openStore }) b.MinWidth = 180;
        AutomationProperties.SetAccessibilityView(_busy, AccessibilityView.Raw);
        AutomationProperties.SetName(_busy, Loc.Get("Pro_Status_Working"));
        var buttons = new StackPanel { Spacing = 8, Children = { _try, _buy, _restore, _openStore, _busy } };
        _busy.HorizontalAlignment = HorizontalAlignment.Left;
        var statusCard = Card(new StackPanel
        {
            Spacing = 10,
            Children = { _status, buttons, _messageBar, Secondary(Loc.Get("Pro_OneTime")) },
        });

        // Shown once after the trial ended without a purchase: what stopped and what stays free.
        var gotIt = new Button { Content = Loc.Get("Pro_Expiry_Dismiss"), HorizontalAlignment = HorizontalAlignment.Left };
        ToolTipService.SetToolTip(gotIt, Loc.Get("Pro_Expiry_Dismiss_Tip"));
        AutomationProperties.SetName(gotIt, Loc.Get("Pro_Expiry_Dismiss"));
        AutomationProperties.SetHelpText(gotIt, Loc.Get("Pro_Expiry_Dismiss_Tip"));
        AutomationProperties.SetAutomationId(gotIt, "ProExpiryDismissButton");
        gotIt.Click += (_, _) => TickGuard.Run("pro-summary-dismiss", () =>
        {
            _summaryDismissed = true;
            Pro.Licence?.MarkExpirySummaryShown();
            Pro.Notify();
            Update();
        });
        _summary = Card(new StackPanel
        {
            Spacing = 8,
            Children = { Line(Loc.Get("Pro_Expiry_Title"), bold: true), Line(Loc.Get("Pro_Expiry_Stopped")), Line(Loc.Get("Pro_Expiry_Free")), gotIt },
        });
        _summary.Visibility = Visibility.Collapsed;

        var adds = new StackPanel { Spacing = 6, Children = { Line(Loc.Get("Pro_Includes"), bold: true) } };
        foreach (var key in new[] { "Pro_Feature_Custom", "Pro_Feature_Future" })
            adds.Children.Add(Bullet(Loc.Get(key)));

        var free = new StackPanel
        {
            Spacing = 6,
            Children = { Line(Loc.Get("Pro_AlwaysFree"), bold: true), Secondary(Loc.Get("Pro_AlwaysFreeText")) },
        };

        Content = PageKit.Scroll(new StackPanel
        {
            Children = { title, PageKit.Body(Loc.Get("Pro_Intro")), _summary, statusCard, Card(adds), Card(free) },
        });

        _try.Click += (_, _) => TickGuard.Run("pro-try", StartTrial);
        _buy.Click += (_, _) => _ = BuyAsync();
        _restore.Click += (_, _) => _ = RestoreAsync();
        _openStore.Click += (_, _) => TickGuard.Run("pro-open-store", OpenStorePage);
        Loaded += (_, _) =>
        {
            Pro.Changed -= Update;
            Pro.Changed += Update;
            Update();
            _ = RefreshAsync();
        };
        Unloaded += (_, _) => Pro.Changed -= Update;
        Update();
    }

    private void Update()
    {
        var vm = ProPageState.Evaluate(new ProPageInput(
            HasLicence: Pro.Licence is not null,
            LicenceState: Pro.State,
            IsPackaged: PackagedApp.IsPackaged,
            IsWorking: _working,
            SummaryDue: Pro.SummaryDue,
            SummaryDismissed: _summaryDismissed));

        _summary.Visibility = vm.ShowSummary ? Visibility.Visible : Visibility.Collapsed;
        _status.Visibility = vm.ShowStatusLine ? Visibility.Visible : Visibility.Collapsed;
        _status.Text = vm.StatusFormatArg is { } arg ? Loc.Format(vm.StatusKey, arg) : Loc.Get(vm.StatusKey);

        var price = Pro.Licence?.Price;
        _buy.Content = string.IsNullOrEmpty(price) ? Loc.Get("Pro_Buy") : Loc.Format("Pro_BuyPrice", price);
        AutomationProperties.SetName(_buy, (string)_buy.Content);

        ApplyControl(_try, vm.TryButton, "Pro_TryFree_Tip");
        ApplyControl(_buy, vm.BuyButton, "Pro_Buy_Tip");
        ApplyControl(_restore, vm.RestoreButton, "Pro_Restore_Tip");
        ApplyControl(_openStore, vm.OpenStoreButton, "Pro_OpenStore_Tip");

        _busy.IsActive = vm.ShowBusy;
        _busy.Visibility = vm.ShowBusy ? Visibility.Visible : Visibility.Collapsed;
    }

    private static void ApplyControl(Button button, ProPageControlState control, string defaultTipKey)
    {
        button.Visibility = control.Visible ? Visibility.Visible : Visibility.Collapsed;
        button.IsEnabled = control.Enabled;
        button.Style = control.IsPrimary ? DpStyles.Primary : null;
        var tip = Loc.Get(control.DisabledReasonKey ?? defaultTipKey);
        ToolTipService.SetToolTip(button, tip);
        AutomationProperties.SetHelpText(button, tip);
    }

    public static string StatusText(ProState state)
    {
        var vm = ProPageState.Evaluate(new ProPageInput(
            HasLicence: true,
            LicenceState: state,
            IsPackaged: true,
            IsWorking: false,
            SummaryDue: false,
            SummaryDismissed: false));
        return vm.StatusFormatArg is { } arg ? Loc.Format(vm.StatusKey, arg) : Loc.Get(vm.StatusKey);
    }

    private void ShowMessage(InfoBarSeverity severity, string text, string? actionLabel = null, string? actionTip = null, Action? onAction = null, DeskPal.Models.PortalErrorCode? errorCode = null, string? detail = null)
    {
        _messageBar.Severity = severity;
        string display = text;
        string? copyDetails = null;
        if (severity is InfoBarSeverity.Error or InfoBarSeverity.Warning)
        {
            (display, copyDetails) = InfoBarHelper.DescribeError(Loc.Get("Pro_Title"), text, errorCode, detail);
        }
        InfoBarHelper.SetMessage(_messageBar, "", display, copyDetails, copyButtonAutomationId: "ProMessageCopyDetailsButton");
        if (onAction is not null && actionLabel is not null)
        {
            var action = new Button { Content = actionLabel };
            ToolTipService.SetToolTip(action, actionTip ?? actionLabel);
            AutomationProperties.SetName(action, actionLabel);
            AutomationProperties.SetHelpText(action, actionTip ?? actionLabel);
            AutomationProperties.SetAutomationId(action, "ProMessageActionButton");
            action.Click += (_, _) => onAction();
            _messageBar.ActionButton = action;
        }
        else _messageBar.ActionButton = null;
        _messageBar.Visibility = Visibility.Visible;
        _messageBar.IsOpen = true;
    }

    private void StartTrial()
    {
        if (Pro.Licence is { } licence)
        {
            if (licence.TryStartTrial(out var saveFailed))
                ShowMessage(InfoBarSeverity.Success, Loc.Get("Pro_Msg_TrialStarted"));
            else if (saveFailed)
                ShowMessage(InfoBarSeverity.Error, Loc.Get("Pro_Msg_TrialSaveFailed"), Loc.Get("Common_Retry"), Loc.Get("Common_Retry_Tip"), () => TickGuard.Run("pro-retry-trial", StartTrial), DeskPal.Models.PortalErrorCode.FileInUse);
        }
        Update();
    }

    private async Task RefreshAsync()
    {
        try
        {
            if (Pro.Licence is { } licence) await licence.RefreshAsync();
        }
        catch (Exception ex) { Logger.Log("pro page refresh failed: " + ex.Message); }
        Update();
    }

    private async Task BuyAsync()
    {
        if (_storeCommand.IsRunning || _working || Pro.Licence is not { } licence) return;
        if (!PackagedApp.IsPackaged)
        {
            ShowMessage(InfoBarSeverity.Informational, Loc.Get("Pro_Msg_NoStore"), Loc.Get("Pro_OpenStore"), Loc.Get("Pro_OpenStore_Tip"), () => TickGuard.Run("pro-open-store", OpenStorePage));
            return;
        }
        ProPurchaseOutcome? outcome = null;
        await _storeCommand.RunAsync(
            applyVisual: () => SetWorking(true),
            yieldFrame: static async () => await Task.Yield(),
            work: async _ =>
            {
                outcome = await licence.PurchaseAsync();
                return true;
            },
            onSuccess: () =>
            {
                switch (outcome)
                {
                    case ProPurchaseOutcome.Succeeded:
                    case ProPurchaseOutcome.AlreadyPurchased:
                        ShowMessage(InfoBarSeverity.Success, Loc.Get("Pro_Msg_Thanks"));
                        break;
                    case ProPurchaseOutcome.NotPurchased:
                        ShowMessage(InfoBarSeverity.Warning, Loc.Get("Pro_Msg_NotPurchased"), Loc.Get("Pro_Buy"), Loc.Get("Pro_Buy_Tip"), () => _ = BuyAsync());
                        break;
                    case ProPurchaseOutcome.CatalogUnavailable:
                        ShowMessage(InfoBarSeverity.Informational, Loc.Get("Pro_Msg_NotAvailableYet"));
                        break;
                    default:
                        ShowMessage(InfoBarSeverity.Error, Loc.Get("Pro_Msg_StoreError"), Loc.Get("Common_Retry"), Loc.Get("Common_Retry_Tip"), () => _ = BuyAsync());
                        break;
                }
                SetWorking(false);
            },
            rollback: ex =>
            {
                if (ex is not null) Logger.Log("pro purchase failed: " + ex.Message);
                SetWorking(false);
                ShowMessage(InfoBarSeverity.Error, Loc.Get("Pro_Msg_StoreError"), Loc.Get("Common_Retry"), Loc.Get("Common_Retry_Tip"), () => _ = BuyAsync(), PortalErrorInfo.FromException(ex), ex?.Message);
            });
    }

    private async Task RestoreAsync()
    {
        if (_storeCommand.IsRunning || _working || Pro.Licence is not { } licence) return;
        if (!PackagedApp.IsPackaged)
        {
            ShowMessage(InfoBarSeverity.Informational, Loc.Get("Pro_Msg_NoStore"), Loc.Get("Pro_OpenStore"), Loc.Get("Pro_OpenStore_Tip"), () => TickGuard.Run("pro-open-store", OpenStorePage));
            return;
        }
        await _storeCommand.RunAsync(
            applyVisual: () => SetWorking(true),
            yieldFrame: static async () => await Task.Yield(),
            work: async _ =>
            {
                await licence.RefreshAsync(force: true);
                return true;
            },
            onSuccess: () =>
            {
                if (licence.Current.Tier == ProTier.Owned)
                    ShowMessage(InfoBarSeverity.Success, Loc.Get("Pro_Msg_Restored"));
                else if (licence.LastStoreAnswer == StoreOwnership.Unknown)
                    ShowMessage(InfoBarSeverity.Error, Loc.Get("Pro_Msg_StoreError"), Loc.Get("Common_Retry"), Loc.Get("Common_Retry_Tip"), () => _ = RestoreAsync());
                else
                    ShowMessage(InfoBarSeverity.Informational, Loc.Get("Pro_Msg_NothingToRestore"), Loc.Get("Common_Retry"), Loc.Get("Common_Retry_Tip"), () => _ = RestoreAsync());
                SetWorking(false);
            },
            rollback: ex =>
            {
                if (ex is not null) Logger.Log("pro restore failed: " + ex.Message);
                SetWorking(false);
                ShowMessage(InfoBarSeverity.Error, Loc.Get("Pro_Msg_StoreError"), Loc.Get("Common_Retry"), Loc.Get("Common_Retry_Tip"), () => _ = RestoreAsync(), PortalErrorInfo.FromException(ex), ex?.Message);
            });
    }

    private static void OpenStorePage()
    {
        if (!TryShell(StoreProductUrl)) TryShell(WebProductUrl);
    }

    private static bool TryShell(string target)
    {
        if (OffscreenGate.Blocked("store link")) return true;
        try
        {
            using var _ = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(target) { UseShellExecute = true });
            return true;
        }
        catch (Exception ex)
        {
            Logger.Log("pro store link failed: " + ex.GetType().Name);
            return false;
        }
    }

    private void SetWorking(bool working)
    {
        _working = working;
        Update();
    }

    private static Border Card(UIElement child) => new()
    {
        Style = (Style)Application.Current.Resources["CardSurfaceStyle"],
        BorderThickness = new Thickness(1),
        CornerRadius = (CornerRadius)Application.Current.Resources["OverlayCornerRadius"],
        Padding = new Thickness(16, 12, 16, 12),
        Child = child,
    };

    private static TextBlock Line(string text, bool bold = false) => new()
    {
        Text = text,
        TextWrapping = TextWrapping.Wrap,
        FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
    };

    private static TextBlock Secondary(string text) => new()
    {
        Text = text,
        TextWrapping = TextWrapping.Wrap,
        FontSize = 12,
        Style = (Style)Application.Current.Resources["SecondaryTextStyle"],
    };

    private static Grid Bullet(string text)
    {
        var grid = new Grid { ColumnSpacing = 8 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(new TextBlock { Text = "•" });
        var body = Line(text);
        Grid.SetColumn(body, 1);
        grid.Children.Add(body);
        return grid;
    }
}
