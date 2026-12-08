namespace DeskPal.Core;

public sealed record StoreCatalogProbeResult(bool Found, int? ExtendedErrorHResult = null, string? ExtendedErrorMessage = null);

public interface IStorePurchaseGateway
{
    Task<StoreCatalogProbeResult> QueryAssociatedProductsAsync(string storeId, string[] productKinds, CancellationToken cancellationToken);
    Task<StoreCatalogProbeResult> QueryCurrentAppProductAsync(string storeId, CancellationToken cancellationToken);
    Task<ProPurchaseOutcome> RequestPurchaseAsync(string storeId, CancellationToken cancellationToken);
}

/// <summary>
/// Pre-purchase Store catalogue check: verifies the product/add-on exists in the Microsoft Store catalogue
/// before calling RequestPurchaseAsync so unpublished/unavailable SKUs degrade cleanly to a non-modal InfoBar
/// and a PII-free "store" breadcrumb instead of surfacing a native Store error sheet.
/// </summary>
public static class StoreCatalogGuard
{
    public const int CatalogAvailabilityDataNotFoundHResult = unchecked((int)0x803F6107);

    public static readonly string[] AddOnProductKinds =
    [
        "Durable",
        "Consumable",
        "UnmanagedConsumable",
        "Subscription",
    ];

    public static bool MatchesStoreId(string? candidate, string targetStoreId) =>
        !string.IsNullOrWhiteSpace(candidate)
        && candidate.StartsWith(targetStoreId, StringComparison.OrdinalIgnoreCase);

    public static bool IsCatalogUnavailableError(int? hresult, string? message)
    {
        if (hresult == CatalogAvailabilityDataNotFoundHResult) return true;
        if (string.IsNullOrWhiteSpace(message)) return false;
        return message.Contains("0x803F6107", StringComparison.OrdinalIgnoreCase)
            || message.Contains("PEX-CatalogAvailabilityDataNotFound", StringComparison.OrdinalIgnoreCase)
            || message.Contains("CatalogAvailabilityDataNotFound", StringComparison.OrdinalIgnoreCase)
            || message.Contains("CatalogAvailability", StringComparison.OrdinalIgnoreCase);
    }

    public static async Task<ProPurchaseOutcome> PurchaseWithGuardAsync(
        IStorePurchaseGateway gateway,
        string storeId,
        Action<string>? storeBreadcrumb,
        CancellationToken cancellationToken)
    {
        StoreClickMarker.MarkStarted("purchase");
        try
        {
            StoreCatalogProbeResult associated;
            try
            {
                associated = await gateway.QueryAssociatedProductsAsync(storeId, AddOnProductKinds, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                if (IsCatalogUnavailableError(ex.HResult, ex.Message))
                {
                    storeBreadcrumb?.Invoke("catalog-unavailable:associated-exception");
                    return ProPurchaseOutcome.CatalogUnavailable;
                }
                storeBreadcrumb?.Invoke("catalog-check-failed:" + ex.GetType().Name);
                return ProPurchaseOutcome.Unavailable;
            }

            if (associated.Found)
            {
                storeBreadcrumb?.Invoke("catalog-ok:associated");
                return await gateway.RequestPurchaseAsync(storeId, cancellationToken).ConfigureAwait(false);
            }

            if (IsCatalogUnavailableError(associated.ExtendedErrorHResult, associated.ExtendedErrorMessage))
            {
                storeBreadcrumb?.Invoke("catalog-unavailable:associated-error");
                return ProPurchaseOutcome.CatalogUnavailable;
            }

            // Fallback for main-app SKUs when the SKU is not listed among associated add-ons.
            StoreCatalogProbeResult currentApp;
            try
            {
                currentApp = await gateway.QueryCurrentAppProductAsync(storeId, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                if (IsCatalogUnavailableError(ex.HResult, ex.Message))
                {
                    storeBreadcrumb?.Invoke("catalog-unavailable:current-app-exception");
                    return ProPurchaseOutcome.CatalogUnavailable;
                }
                storeBreadcrumb?.Invoke("catalog-check-failed:" + ex.GetType().Name);
                return ProPurchaseOutcome.Unavailable;
            }

            if (currentApp.Found)
            {
                storeBreadcrumb?.Invoke("catalog-ok:current-app");
                return await gateway.RequestPurchaseAsync(storeId, cancellationToken).ConfigureAwait(false);
            }

            if (IsCatalogUnavailableError(currentApp.ExtendedErrorHResult, currentApp.ExtendedErrorMessage)
                || (associated.ExtendedErrorHResult is null or >= 0 && currentApp.ExtendedErrorHResult is null or >= 0))
            {
                storeBreadcrumb?.Invoke("catalog-unavailable:absent");
                return ProPurchaseOutcome.CatalogUnavailable;
            }

            var err = associated.ExtendedErrorHResult ?? currentApp.ExtendedErrorHResult ?? 0;
            storeBreadcrumb?.Invoke($"catalog-error:0x{err:X8}");
            return ProPurchaseOutcome.Unavailable;
        }
        finally
        {
            StoreClickMarker.Clear();
        }
    }
}
