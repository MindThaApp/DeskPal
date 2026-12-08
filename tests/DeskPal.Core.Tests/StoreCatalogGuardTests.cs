using DeskPal.Core;

namespace DeskPal.Core.Tests;

public class StoreCatalogGuardTests
{
    private sealed class FakeGateway : IStorePurchaseGateway
    {
        public StoreCatalogProbeResult AssociatedResult { get; set; } = new(false);
        public StoreCatalogProbeResult CurrentAppResult { get; set; } = new(false);
        public Exception? AssociatedException { get; set; }
        public Exception? CurrentAppException { get; set; }
        public ProPurchaseOutcome PurchaseOutcome { get; set; } = ProPurchaseOutcome.Succeeded;

        public int AssociatedCalls { get; private set; }
        public int CurrentAppCalls { get; private set; }
        public int PurchaseCalls { get; private set; }
        public string[]? LastProductKinds { get; private set; }

        public Task<StoreCatalogProbeResult> QueryAssociatedProductsAsync(
            string storeId,
            string[] productKinds,
            CancellationToken cancellationToken)
        {
            AssociatedCalls++;
            LastProductKinds = productKinds;
            if (AssociatedException is not null) throw AssociatedException;
            return Task.FromResult(AssociatedResult);
        }

        public Task<StoreCatalogProbeResult> QueryCurrentAppProductAsync(string storeId, CancellationToken cancellationToken)
        {
            CurrentAppCalls++;
            if (CurrentAppException is not null) throw CurrentAppException;
            return Task.FromResult(CurrentAppResult);
        }

        public Task<ProPurchaseOutcome> RequestPurchaseAsync(string storeId, CancellationToken cancellationToken)
        {
            PurchaseCalls++;
            return Task.FromResult(PurchaseOutcome);
        }
    }

    private sealed class FakeGatewayProStore(IStorePurchaseGateway gateway, List<string> breadcrumbs) : IProStore
    {
        public StoreOwnership Ownership { get; set; } = StoreOwnership.NotOwned;
        public string? Price { get; set; } = null;

        public Task<StoreOwnership> QueryOwnershipAsync(CancellationToken cancellationToken) =>
            Task.FromResult(Ownership);

        public Task<ProPurchaseOutcome> PurchaseAsync(CancellationToken cancellationToken) =>
            StoreCatalogGuard.PurchaseWithGuardAsync(gateway, ProRules.StoreId, breadcrumbs.Add, cancellationToken);

        public Task<string?> GetFormattedPriceAsync(CancellationToken cancellationToken) =>
            Task.FromResult(Price);
    }

    [Fact]
    public async Task MissingCatalogProduct_DoesNotInvokeRequestPurchase_AndRecordsStoreBreadcrumb()
    {
        var gateway = new FakeGateway
        {
            AssociatedResult = new StoreCatalogProbeResult(false),
            CurrentAppResult = new StoreCatalogProbeResult(false),
        };
        var breadcrumbs = new List<string>();
        var store = new FakeGatewayProStore(gateway, breadcrumbs);
        var record = new ProLicenceRecord();
        var licence = new ProLicence(record, store, TimeProvider.System, () => true);

        var outcome = await licence.PurchaseAsync();

        Assert.Equal(ProPurchaseOutcome.CatalogUnavailable, outcome);
        Assert.Equal(1, gateway.AssociatedCalls);
        Assert.NotNull(gateway.LastProductKinds);
        Assert.Equal(["Durable", "Consumable", "UnmanagedConsumable", "Subscription"], gateway.LastProductKinds!);
        Assert.Equal(1, gateway.CurrentAppCalls);
        Assert.Equal(0, gateway.PurchaseCalls);
        Assert.False(record.StoreOwned);
        Assert.Contains(breadcrumbs, b => b.StartsWith("catalog-unavailable:", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(unchecked((int)0x803F6107), null)]
    [InlineData(unchecked((int)0x80004005), "PEX-CatalogAvailabilityDataNotFound")]
    [InlineData(null, "CatalogAvailability error 0x803F6107")]
    public async Task ExtendedErrorCatalogUnavailable_DoesNotInvokeRequestPurchase_AndRecordsStoreBreadcrumb(
        int? hresult,
        string? message)
    {
        var gateway = new FakeGateway
        {
            AssociatedResult = new StoreCatalogProbeResult(false, hresult, message),
        };
        var breadcrumbs = new List<string>();

        var outcome = await StoreCatalogGuard.PurchaseWithGuardAsync(
            gateway,
            ProRules.StoreId,
            breadcrumbs.Add,
            CancellationToken.None);

        Assert.Equal(ProPurchaseOutcome.CatalogUnavailable, outcome);
        Assert.Equal(0, gateway.PurchaseCalls);
        Assert.Contains(breadcrumbs, b => b.StartsWith("catalog-unavailable:", StringComparison.Ordinal));
    }

    [Fact]
    public async Task CatalogException_With0x803F6107_DoesNotInvokeRequestPurchase()
    {
        var ex = new InvalidOperationException("PEX-CatalogAvailabilityDataNotFound")
        {
            HResult = StoreCatalogGuard.CatalogAvailabilityDataNotFoundHResult,
        };
        var gateway = new FakeGateway { AssociatedException = ex };
        var breadcrumbs = new List<string>();

        var outcome = await StoreCatalogGuard.PurchaseWithGuardAsync(
            gateway,
            ProRules.StoreId,
            breadcrumbs.Add,
            CancellationToken.None);

        Assert.Equal(ProPurchaseOutcome.CatalogUnavailable, outcome);
        Assert.Equal(0, gateway.PurchaseCalls);
        Assert.Single(breadcrumbs);
    }

    [Fact]
    public async Task ValidAssociatedCatalogProduct_InvokesRequestPurchase_AndUnlocksPro()
    {
        var gateway = new FakeGateway
        {
            AssociatedResult = new StoreCatalogProbeResult(true),
            PurchaseOutcome = ProPurchaseOutcome.Succeeded,
        };
        var breadcrumbs = new List<string>();
        var store = new FakeGatewayProStore(gateway, breadcrumbs);
        var record = new ProLicenceRecord();
        var licence = new ProLicence(record, store, TimeProvider.System, () => true);

        var outcome = await licence.PurchaseAsync();

        Assert.Equal(ProPurchaseOutcome.Succeeded, outcome);
        Assert.Equal(1, gateway.AssociatedCalls);
        Assert.Equal(0, gateway.CurrentAppCalls);
        Assert.Equal(1, gateway.PurchaseCalls);
        Assert.True(record.StoreOwned);
        Assert.Equal(ProTier.Owned, licence.Current.Tier);
        Assert.Contains("catalog-ok:associated", breadcrumbs);
    }

    [Fact]
    public async Task FallbackCurrentAppProduct_WhenAssociatedMissing_InvokesRequestPurchase()
    {
        var gateway = new FakeGateway
        {
            AssociatedResult = new StoreCatalogProbeResult(false),
            CurrentAppResult = new StoreCatalogProbeResult(true),
            PurchaseOutcome = ProPurchaseOutcome.AlreadyPurchased,
        };
        var breadcrumbs = new List<string>();

        var outcome = await StoreCatalogGuard.PurchaseWithGuardAsync(
            gateway,
            ProRules.StoreId,
            breadcrumbs.Add,
            CancellationToken.None);

        Assert.Equal(ProPurchaseOutcome.AlreadyPurchased, outcome);
        Assert.Equal(1, gateway.AssociatedCalls);
        Assert.Equal(1, gateway.CurrentAppCalls);
        Assert.Equal(1, gateway.PurchaseCalls);
        Assert.Contains("catalog-ok:current-app", breadcrumbs);
    }

    [Fact]
    public void StoreClickMarker_WritesClearsAndDetectsIncompleteRuns()
    {
        var dir = Path.Combine(Path.GetTempPath(), "deskpal-store-marker-" + Guid.NewGuid().ToString("N"));
        try
        {
            StoreClickMarker.Configure(dir);
            Assert.True(StoreClickMarker.MarkStarted("purchase"));
            Assert.True(File.Exists(StoreClickMarker.MarkerPath));

            var incomplete = StoreClickMarker.ConsumeIncomplete();
            Assert.NotNull(incomplete);
            Assert.StartsWith(StoreClickMarker.Prefix + "|", incomplete, StringComparison.Ordinal);
            Assert.False(File.Exists(StoreClickMarker.MarkerPath));
            Assert.Null(StoreClickMarker.ConsumeIncomplete());

            Assert.True(StoreClickMarker.MarkStarted("purchase"));
            StoreClickMarker.Clear();
            Assert.False(File.Exists(StoreClickMarker.MarkerPath));
        }
        finally
        {
            StoreClickMarker.Configure(null);
            try { Directory.Delete(dir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void WindowsProStore_AndProPage_WireCatalogGuardStoreBreadcrumbAndInfoBar()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "DeskPal.sln"))) dir = dir.Parent;
        var root = dir?.FullName ?? throw new InvalidOperationException("DeskPal.sln not found.");

        var storeCs = File.ReadAllText(Path.Combine(root, "src", "DeskPal", "WindowsProStore.cs"));
        var proPageCs = File.ReadAllText(Path.Combine(root, "src", "DeskPal", "ProPage.cs"));
        var appCs = File.ReadAllText(Path.Combine(root, "src", "DeskPal", "App.xaml.cs"));

        Assert.Contains("GetAssociatedStoreProductsAsync", storeCs, StringComparison.Ordinal);
        Assert.Contains("GetStoreProductForCurrentAppAsync", storeCs, StringComparison.Ordinal);
        Assert.Contains("StoreCatalogGuard.PurchaseWithGuardAsync", storeCs, StringComparison.Ordinal);
        Assert.Contains("CrashReporting.StoreBreadcrumb", storeCs, StringComparison.Ordinal);

        Assert.Contains("ProPurchaseOutcome.CatalogUnavailable", proPageCs, StringComparison.Ordinal);
        Assert.Contains("Pro_Msg_NotAvailableYet", proPageCs, StringComparison.Ordinal);

        Assert.Contains("StoreClickMarker.Configure", appCs, StringComparison.Ordinal);
        Assert.Contains("StoreClickMarker.ConsumeIncomplete", appCs, StringComparison.Ordinal);
    }
}
