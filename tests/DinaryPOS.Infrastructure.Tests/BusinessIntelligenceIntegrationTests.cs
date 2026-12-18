using DinaryPOS.Application;
using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Application.Features.BusinessIntelligence;
using DinaryPOS.Application.Features.BusinessIntelligence.GetAbcAnalysis;
using DinaryPOS.Application.Features.BusinessIntelligence.GetDeadStock;
using DinaryPOS.Application.Features.BusinessIntelligence.GetSalesPatterns;
using DinaryPOS.Application.Features.BusinessIntelligence.GetSmartRestock;
using DinaryPOS.Application.Features.Inventory.QuickCreateLookup;
using DinaryPOS.Application.Features.Inventory.SaveProduct;
using DinaryPOS.Application.Features.Reports.CancelSale;
using DinaryPOS.Application.Features.Reports.GetSaleDetail;
using DinaryPOS.Application.Features.Reports.ReturnSaleItem;
using DinaryPOS.Application.Features.Sales.CompleteSale;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace DinaryPOS.Infrastructure.Tests;

public sealed class BusinessIntelligenceIntegrationTests : IAsyncLifetime
{
    private readonly string _tempDir;
    private readonly ManualUtcTimeProvider _clock;
    private readonly ServiceProvider _services;

    public BusinessIntelligenceIntegrationTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"dinarypos-bi-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        var dbPath = Path.Combine(_tempDir, "test.db");

        _clock = new ManualUtcTimeProvider(new DateTimeOffset(2026, 12, 8, 15, 0, 0, TimeSpan.Zero));

        var collection = new ServiceCollection();
        collection
            .AddApplication()
            .AddInfrastructure(
                sqliteConnectionString: $"Data Source={dbPath}",
                dataDirectory: _tempDir);

        collection.Replace(ServiceDescriptor.Singleton<TimeProvider>(_clock));
        _services = collection.BuildServiceProvider();
    }

    public async Task InitializeAsync()
    {
        var initializer = _services.GetRequiredService<IDatabaseInitializer>();
        await initializer.InitializeAsync();
    }

    public async Task DisposeAsync()
    {
        await _services.DisposeAsync();
        if (Directory.Exists(_tempDir))
        {
            try
            {
                Directory.Delete(_tempDir, recursive: true);
            }
            catch (IOException)
            {
                // Ignore transient SQLite lock
            }
        }
    }

    private async Task<Guid> CreateProductAsync(
        string name,
        decimal stock,
        decimal? minStock = null,
        decimal? purchasePrice = 10m,
        decimal salePrice = 20m,
        Guid? categoryId = null,
        Guid? supplierId = null)
    {
        var save = _services.GetRequiredService<SaveProductHandler>();
        var res = await save.CreateAsync(new SaveProductRequest(
            Name: name,
            Description: null,
            LocationReference: null,
            Barcode: null,
            CurrentStock: stock,
            MinStock: minStock,
            MaxStock: null,
            UnitOfMeasureId: Guid.Empty,
            CategoryId: categoryId,
            SupplierId: supplierId,
            PurchasePrice: purchasePrice,
            SalePrice: salePrice,
            WholesaleMinQuantity: null,
            WholesalePrice: null,
            TaxRate: null,
            SourceImageFilePath: null,
            RemoveExistingImage: false,
            SalesGroupIds: []));

        Assert.True(res.IsSuccess);
        return res.Value;
    }

    [Fact]
    public async Task GetSmartRestockAsync_FiltersActiveSalesHandlesNegativeWithoutInflatingAndSortsByProfit()
    {
        var completeSale = _services.GetRequiredService<CompleteSaleHandler>();
        var handler = _services.GetRequiredService<GetSmartRestockHandler>();

        // 1. Active product with high profit, low coverage: sells 30 in last 30d (1/day), ends with stock 2 (2 days coverage <= 7)
        var highProfitLowStock = await CreateProductAsync("Cheetos Rentables", stock: 32m, minStock: 5m, purchasePrice: 5m, salePrice: 20m);
        // 2. Active product sold 30 (1/day), starts at 28 so ends with stock -2 (Revisar conteo, effectiveStock=0 -> suggested = 7)
        var negativeDesync = await CreateProductAsync("Zote Desincronizado", stock: 28m, minStock: null, purchasePrice: 10m, salePrice: 15m);
        // 3. Zero stock but NEVER sold in last 30d -> excluded from SmartRestock noise
        _ = await CreateProductAsync("Sin Ventas Cero", stock: 0m, minStock: 5m, purchasePrice: 5m, salePrice: 10m);
        // 4. Healthy coverage: sells 15 (0.5/day), ends with 20 left (40 days coverage > 7) -> excluded at 7 days
        var healthy = await CreateProductAsync("Surtido Sano", stock: 35m, minStock: 2m, purchasePrice: 5m, salePrice: 10m);

        _clock.SetUtcNow(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));
        Assert.True((await completeSale.HandleAsync(new CompleteSaleRequest(
            Items:
            [
                new(highProfitLowStock, 30m),
                new(negativeDesync, 30m),
                new(healthy, 15m),
            ],
            CashAmount: 1200m,
            CardAmount: 0m,
            TransferAmount: 0m))).IsSuccess);

        _clock.SetUtcNow(new DateTimeOffset(2026, 12, 8, 15, 0, 0, TimeSpan.Zero));

        var allRes = await handler.HandleAsync(new SmartRestockFilter(CoverageDays: 7, StatusFilter: SmartRestockStatusFilter.All));
        Assert.Equal(2, allRes.TotalCount);
        Assert.Equal(2, allRes.AllCount);
        Assert.Equal(1, allRes.RestockCount);
        Assert.Equal(1, allRes.ReviewCount);

        // Ordered by highest GrossProfit30d: Cheetos ($450 profit) before Zote ($150 profit)
        Assert.Equal("Cheetos Rentables", allRes.Items[0].Name);
        Assert.Equal(5m, allRes.Items[0].SuggestedOrderQty); // (1/day * 7) - 2 = 5
        Assert.False(allRes.Items[0].IsDesynchronized);

        Assert.Equal("Zote Desincronizado", allRes.Items[1].Name);
        Assert.True(allRes.Items[1].IsDesynchronized);
        Assert.Equal("Revisar conteo", allRes.Items[1].StatusLabel);
        Assert.Equal(-2m, allRes.Items[1].CurrentStock);
        Assert.Equal(7m, allRes.Items[1].SuggestedOrderQty); // Uses 0 effective stock, NOT -2

        var reviewOnly = await handler.HandleAsync(new SmartRestockFilter(CoverageDays: 7, StatusFilter: SmartRestockStatusFilter.ReviewCount));
        var onlyItem = Assert.Single(reviewOnly.Items);
        Assert.Equal("Zote Desincronizado", onlyItem.Name);
        Assert.Equal(2, reviewOnly.AllCount);
    }

    [Fact]
    public async Task GetAbcAnalysisAsync_ClassifiesParetoBeforeClassFilterAndRespectsSupplierScope()
    {
        var lookups = _services.GetRequiredService<QuickCreateLookupHandler>();
        var completeSale = _services.GetRequiredService<CompleteSaleHandler>();
        var handler = _services.GetRequiredService<GetAbcAnalysisHandler>();

        var supA = (await lookups.CreateSupplierAsync("Distribuidora Uno")).Value.Id;
        var supB = (await lookups.CreateSupplierAsync("Distribuidora Dos")).Value.Id;

        // Supplier 1 products: profits $80, $15, $5 -> total $100 (80% / 95% / 100% -> A, B, C)
        var star = await CreateProductAsync("Estrella", stock: 50m, purchasePrice: 2m, salePrice: 10m, supplierId: supA);
        var mid = await CreateProductAsync("Medio", stock: 50m, purchasePrice: 5m, salePrice: 10m, supplierId: supA);
        var tail = await CreateProductAsync("Cola", stock: 50m, purchasePrice: 5m, salePrice: 10m, supplierId: supA);
        // Supplier 2 product (filtered out when supA is chosen)
        var otherSup = await CreateProductAsync("Otro Proveedor", stock: 50m, purchasePrice: 1m, salePrice: 101m, supplierId: supB);

        Assert.True((await completeSale.HandleAsync(new CompleteSaleRequest(
            Items:
            [
                new(star, 10m),     // Profit: 80 (80.0%)
                new(mid, 3m),       // Profit: 15 (cum 95.0%)
                new(tail, 1m),      // Profit: 5  (cum 100.0%)
                new(otherSup, 2m),
            ],
            CashAmount: 342m,
            CardAmount: 0m,
            TransferAmount: 0m))).IsSuccess);

        var scoped = await handler.HandleAsync(new AbcAnalysisFilter(
            Period: BiPeriod.Last30Days,
            Metric: AbcMetric.GrossProfit,
            ClassFilter: AbcClassFilter.All,
            SupplierId: supA));

        Assert.Equal(3, scoped.TotalCount);
        Assert.Equal(100m, scoped.TotalMetricValue);
        Assert.Equal(1, scoped.ClassA.Count);
        Assert.Equal(1, scoped.ClassB.Count);
        Assert.Equal(1, scoped.ClassC.Count);

        Assert.Equal("A", scoped.Items[0].AbcClass);
        Assert.Equal("B", scoped.Items[1].AbcClass);
        Assert.Equal("C", scoped.Items[2].AbcClass);

        // ClassFilter runs AFTER classification so summary counts remain intact
        var onlyB = await handler.HandleAsync(new AbcAnalysisFilter(
            Period: BiPeriod.Last30Days,
            Metric: AbcMetric.GrossProfit,
            ClassFilter: AbcClassFilter.B,
            SupplierId: supA));

        Assert.Equal(1, onlyB.TotalCount);
        Assert.Equal(3, onlyB.TotalProductsCount);
        Assert.Equal("Medio", Assert.Single(onlyB.Items).Name);
    }

    [Fact]
    public async Task GetDeadStockAsync_RespectsCreatedAtGraceWindowFullReturnsAndTrappedCapitalSort()
    {
        var completeSale = _services.GetRequiredService<CompleteSaleHandler>();
        var getSaleDetail = _services.GetRequiredService<GetSaleDetailHandler>();
        var returnSaleItem = _services.GetRequiredService<ReturnSaleItemHandler>();
        var handler = _services.GetRequiredService<GetDeadStockHandler>();

        // Created 90 days ago
        _clock.SetUtcNow(new DateTimeOffset(2026, 9, 1, 12, 0, 0, TimeSpan.Zero));
        var oldExpensive = await CreateProductAsync("Hueso Caro", stock: 10m, purchasePrice: 50m, salePrice: 80m); // trapped: 500
        var oldReturnedOnly = await CreateProductAsync("Hueso Devuelto", stock: 4m, purchasePrice: 20m, salePrice: 40m); // trapped: 80
        var activeSeller = await CreateProductAsync("Activo", stock: 10m, purchasePrice: 30m, salePrice: 60m);

        // 70 days ago (outside 60d window): sell 1 unit of oldExpensive so it gets a historical LastSaleAtUtc
        _clock.SetUtcNow(new DateTimeOffset(2026, 9, 25, 12, 0, 0, TimeSpan.Zero));
        Assert.True((await completeSale.HandleAsync(new CompleteSaleRequest(
            Items: [new(oldExpensive, 1m)],
            CashAmount: 80m,
            CardAmount: 0m,
            TransferAmount: 0m))).IsSuccess);

        // 10 days ago (inside 60d window):
        // - activeSeller sells 1 unit
        // - oldReturnedOnly sells 1 unit and gets 100% returned (net active qty = 0 -> still dead stock!)
        // - brandNew is created 10 days ago with no sales -> ignored due to CreatedAtUtc grace window
        _clock.SetUtcNow(new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero));
        _ = await CreateProductAsync("Nuevo En Gracia", stock: 10m, purchasePrice: 100m, salePrice: 150m);

        var saleRes = await completeSale.HandleAsync(new CompleteSaleRequest(
            Items: [new(activeSeller, 1m), new(oldReturnedOnly, 1m)],
            CashAmount: 100m,
            CardAmount: 0m,
            TransferAmount: 0m));
        Assert.True(saleRes.IsSuccess);
        var detail = await getSaleDetail.HandleAsync(saleRes.Value.SaleId);
        var returnedLine = detail!.Items.Single(i => i.ProductName == "Hueso Devuelto");
        Assert.True((await returnSaleItem.HandleAsync(saleRes.Value.SaleId, returnedLine.Id, 1m)).IsSuccess);

        _clock.SetUtcNow(new DateTimeOffset(2026, 12, 8, 15, 0, 0, TimeSpan.Zero));

        var dead = await handler.HandleAsync(new DeadStockFilter(InactivityDays: 60), new PageRequest(1, 25));

        Assert.Equal(2, dead.TotalCount);
        Assert.Equal(530m, dead.TotalTrappedCapital); // (9 * 50 = 450) + (4 * 20 = 80)
        Assert.Equal("Hueso Caro", dead.Items[0].Name);
        Assert.Equal(450m, dead.Items[0].TrappedCapital);
        Assert.NotNull(dead.Items[0].DaysSinceLastSale);
        Assert.Equal("Hueso Devuelto", dead.Items[1].Name);
    }

    [Fact]
    public async Task GetSalesPatternsAsync_AggregatesWeekdaysAndHoursExcludingCancelled()
    {
        var completeSale = _services.GetRequiredService<CompleteSaleHandler>();
        var cancelSale = _services.GetRequiredService<CancelSaleHandler>();
        var handler = _services.GetRequiredService<GetSalesPatternsHandler>();

        var prodId = await CreateProductAsync("Pan", stock: 100m, purchasePrice: 5m, salePrice: 20m);

        // Dec 5, 2026 = Saturday at 10:00 -> $200 (2 tickets)
        _clock.SetUtcNow(new DateTimeOffset(2026, 12, 5, 10, 15, 0, TimeSpan.Zero));
        Assert.True((await completeSale.HandleAsync(new CompleteSaleRequest([new(prodId, 5m)], 100m, 0m, 0m))).IsSuccess);
        Assert.True((await completeSale.HandleAsync(new CompleteSaleRequest([new(prodId, 5m)], 100m, 0m, 0m))).IsSuccess);

        // Dec 7, 2026 = Monday at 18:00 -> $80 valid + $300 cancelled (ignored)
        _clock.SetUtcNow(new DateTimeOffset(2026, 12, 7, 18, 30, 0, TimeSpan.Zero));
        Assert.True((await completeSale.HandleAsync(new CompleteSaleRequest([new(prodId, 4m)], 80m, 0m, 0m))).IsSuccess);

        var cancelled = await completeSale.HandleAsync(new CompleteSaleRequest([new(prodId, 15m)], 300m, 0m, 0m));
        Assert.True(cancelled.IsSuccess);
        Assert.True((await cancelSale.CancelTicketAsync(cancelled.Value.SaleId)).IsSuccess);

        _clock.SetUtcNow(new DateTimeOffset(2026, 12, 8, 15, 0, 0, TimeSpan.Zero));

        var patterns = await handler.HandleAsync(BiPeriod.Last30Days);

        Assert.Equal(280m, patterns.TotalSales);
        Assert.Equal(3, patterns.TotalTickets);
        Assert.Equal("Sábado", patterns.BusiestDayLabel);
        Assert.Equal(200m, patterns.BusiestDaySales);
        Assert.Equal(2, patterns.BusiestDayTickets);
        Assert.Equal("10:00–10:59", patterns.PeakHourLabel);
        Assert.Equal(200m, patterns.PeakHourSales);

        Assert.Equal(7, patterns.ByWeekday.Count);
        Assert.Equal(80m, patterns.ByWeekday.Single(d => d.IsoDayOfWeek == 1).SalesTotal); // Lunes
        Assert.Equal(200m, patterns.ByWeekday.Single(d => d.IsoDayOfWeek == 6).SalesTotal); // Sábado
    }

    private sealed class ManualUtcTimeProvider : TimeProvider
    {
        private DateTimeOffset _utcNow;

        public ManualUtcTimeProvider(DateTimeOffset initialUtcNow)
        {
            _utcNow = initialUtcNow.ToUniversalTime();
        }

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        public void SetUtcNow(DateTimeOffset utcNow) => _utcNow = utcNow.ToUniversalTime();

        public override DateTimeOffset GetUtcNow() => _utcNow;
    }
}
