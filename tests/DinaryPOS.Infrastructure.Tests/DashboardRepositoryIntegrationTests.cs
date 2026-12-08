using DinaryPOS.Application;
using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Features.Dashboard.GetDashboardSummary;
using DinaryPOS.Application.Features.Expenses.SaveExpense;
using DinaryPOS.Application.Features.Inventory.SaveProduct;
using DinaryPOS.Application.Features.Purchases.SavePurchase;
using DinaryPOS.Application.Features.Reports.CancelSale;
using DinaryPOS.Application.Features.Reports.GetSalesReport;
using DinaryPOS.Application.Features.Sales.CompleteSale;
using DinaryPOS.Application.Features.Shrinkage.SaveShrinkage;
using DinaryPOS.Domain.Expenses;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace DinaryPOS.Infrastructure.Tests;

public sealed class DashboardRepositoryIntegrationTests : IAsyncLifetime
{
    private readonly string _tempDir;
    private readonly ManualUtcTimeProvider _clock;
    private readonly ServiceProvider _services;

    public DashboardRepositoryIntegrationTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"dinarypos-dashboard-tests-{Guid.NewGuid():N}");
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
                // Ignore transient SQLite file lock cleanup
            }
        }
    }

    private async Task<Guid> CreateProductAsync(
        string name,
        decimal stock,
        decimal? minStock,
        decimal? purchasePrice,
        decimal salePrice)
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
            CategoryId: null,
            SupplierId: null,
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
    public async Task GetSummaryAsync_Today_CalculatesSalesGrossMarginExpensesAndInventoryIgnoringCancelledAndNegativeStock()
    {
        var completeSale = _services.GetRequiredService<CompleteSaleHandler>();
        var cancelSale = _services.GetRequiredService<CancelSaleHandler>();
        var saveExpense = _services.GetRequiredService<SaveExpenseHandler>();
        var saveShrinkage = _services.GetRequiredService<SaveShrinkageHandler>();
        var dashboard = _services.GetRequiredService<GetDashboardSummaryHandler>();

        var prodA = await CreateProductAsync("Leche 1L", stock: 10m, minStock: 3m, purchasePrice: 10m, salePrice: 20m);
        _ = await CreateProductAsync("Negativo", stock: -2m, minStock: null, purchasePrice: 15m, salePrice: 25m);
        var prodC = await CreateProductAsync("Pan dulce", stock: 5m, minStock: null, purchasePrice: null, salePrice: 30m);

        // Yesterday sale ($100) for trend comparison
        _clock.SetUtcNow(new DateTimeOffset(2026, 12, 7, 14, 0, 0, TimeSpan.Zero));
        Assert.True((await completeSale.HandleAsync(new CompleteSaleRequest(
            Items: [new(prodA, 5m)],
            CashAmount: 100m,
            CardAmount: 0m,
            TransferAmount: 0m))).IsSuccess);

        // Today completed sale: 2*A ($40, profit $20) + 1*C ($30, no cost) = $70
        _clock.SetUtcNow(new DateTimeOffset(2026, 12, 8, 10, 0, 0, TimeSpan.Zero));
        Assert.True((await completeSale.HandleAsync(new CompleteSaleRequest(
            Items: [new(prodA, 2m), new(prodC, 1m)],
            CashAmount: 70m,
            CardAmount: 0m,
            TransferAmount: 0m))).IsSuccess);

        // Today cancelled sale (must be excluded and stock restored)
        var cancelledRes = await completeSale.HandleAsync(new CompleteSaleRequest(
            Items: [new(prodA, 1m)],
            CashAmount: 20m,
            CardAmount: 0m,
            TransferAmount: 0m));
        Assert.True(cancelledRes.IsSuccess);
        Assert.True((await cancelSale.CancelTicketAsync(cancelledRes.Value.SaleId)).IsSuccess);

        // Today expense ($120) and shrinkage (1*A => $10 cost loss)
        Assert.True((await saveExpense.HandleAsync(new SaveExpenseRequest(
            Id: null,
            Concept: "Luz",
            CategoryId: null,
            Amount: 120m,
            ExpenseDate: new DateOnly(2026, 12, 8),
            Frequency: ExpenseFrequency.OneTime,
            Notes: null))).IsSuccess);

        Assert.True((await saveShrinkage.HandleAsync(new SaveShrinkageRequest(
            ShrinkageId: null,
            CompleteNow: true,
            Items: [new(prodA, 1m)]))).IsSuccess);

        // Final stocks: A = 10 - 5 - 2 - 1 + 1 - 1 = 2 (low stock vs min 3); Negativo = -2 (ignored in value)
        // InventoryValueAtCost = 2 * $10 = $20.00
        var summary = await dashboard.HandleAsync(DashboardPeriod.Today);

        Assert.Equal(70m, summary.SalesTotal);
        Assert.Equal(100m, summary.PreviousPeriodSalesTotal);
        Assert.Equal(-30.0m, summary.SalesChangePercent);
        Assert.Equal(1, summary.SalesTicketsCount);
        Assert.Equal(70m, summary.AverageTicket);
        Assert.Equal(20m, summary.GrossProfitTotal);
        Assert.Equal(50.0m, summary.GrossMarginPercent);
        Assert.Equal(1, summary.ItemsWithoutCostCount);
        Assert.Equal(120m, summary.ExpensesTotal);
        Assert.Equal(1, summary.ExpensesCount);
        Assert.Equal(10m, summary.ShrinkageCostLossTotal);
        Assert.Equal(20m, summary.InventoryValueAtCost);
        Assert.Equal(3, summary.ActiveProductsCount);
    }

    [Fact]
    public async Task GetSummaryAsync_PartialReturns_ReflectsNetSalesProfitAndTopProducts()
    {
        var completeSale = _services.GetRequiredService<CompleteSaleHandler>();
        var cancelSale = _services.GetRequiredService<CancelSaleHandler>();
        var salesReport = _services.GetRequiredService<GetSalesReportHandler>();
        var dashboard = _services.GetRequiredService<GetDashboardSummaryHandler>();

        var cheeseId = await CreateProductAsync("Queso", stock: 10m, minStock: 1m, purchasePrice: 10m, salePrice: 25m);

        var saleRes = await completeSale.HandleAsync(new CompleteSaleRequest(
            Items: [new(cheeseId, 4m)],
            CashAmount: 100m,
            CardAmount: 0m,
            TransferAmount: 0m));
        Assert.True(saleRes.IsSuccess);

        var detail = await salesReport.GetDetailAsync(saleRes.Value.SaleId);
        Assert.NotNull(detail);
        Assert.True((await cancelSale.ReturnItemAsync(saleRes.Value.SaleId, detail!.Items[0].Id, 1m)).IsSuccess);

        var summary = await dashboard.HandleAsync(DashboardPeriod.Today);

        Assert.Equal(75m, summary.SalesTotal);
        Assert.Equal(45m, summary.GrossProfitTotal);
        Assert.Equal(60.0m, summary.GrossMarginPercent);
        var top = Assert.Single(summary.TopProducts);
        Assert.Equal(3m, top.QuantitySold);
        Assert.Equal(75m, top.RevenueTotal);
        Assert.Equal(45m, top.GrossProfit);
    }

    [Fact]
    public async Task GetSummaryAsync_LowStock_PrioritizesByLast30DaysSalesRotation()
    {
        var completeSale = _services.GetRequiredService<CompleteSaleHandler>();
        var dashboard = _services.GetRequiredService<GetDashboardSummaryHandler>();

        var slowZero = await CreateProductAsync("Lento Agotado", stock: 1m, minStock: 2m, purchasePrice: 5m, salePrice: 10m);
        var fastLow = await CreateProductAsync("Rápido Bajo", stock: 10m, minStock: 5m, purchasePrice: 5m, salePrice: 10m);
        var staleLow = await CreateProductAsync("Sin Rotación 30d", stock: 21m, minStock: 3m, purchasePrice: 5m, salePrice: 10m);
        _ = await CreateProductAsync("Saludable", stock: 20m, minStock: 5m, purchasePrice: 5m, salePrice: 10m);

        // 45 days ago: 20 units sold of staleLow (stock becomes 1 <= 3, outside 30-day rotation window)
        _clock.SetUtcNow(new DateTimeOffset(2026, 10, 24, 12, 0, 0, TimeSpan.Zero));
        Assert.True((await completeSale.HandleAsync(new CompleteSaleRequest(
            Items: [new(staleLow, 20m)],
            CashAmount: 200m,
            CardAmount: 0m,
            TransferAmount: 0m))).IsSuccess);

        // 10 days ago: 1 unit sold of slowZero (stock becomes 0)
        _clock.SetUtcNow(new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero));
        Assert.True((await completeSale.HandleAsync(new CompleteSaleRequest(
            Items: [new(slowZero, 1m)],
            CashAmount: 10m,
            CardAmount: 0m,
            TransferAmount: 0m))).IsSuccess);

        // 5 days ago: 8 units sold of fastLow (stock becomes 2 <= 5)
        _clock.SetUtcNow(new DateTimeOffset(2026, 12, 3, 12, 0, 0, TimeSpan.Zero));
        Assert.True((await completeSale.HandleAsync(new CompleteSaleRequest(
            Items: [new(fastLow, 8m)],
            CashAmount: 80m,
            CardAmount: 0m,
            TransferAmount: 0m))).IsSuccess);

        _clock.SetUtcNow(new DateTimeOffset(2026, 12, 8, 15, 0, 0, TimeSpan.Zero));
        var summary = await dashboard.HandleAsync(DashboardPeriod.Today);

        Assert.Equal(3, summary.LowStockTotalCount);
        Assert.Equal(3, summary.LowStockItems.Count);
        Assert.Equal("Rápido Bajo", summary.LowStockItems[0].Name);
        Assert.Equal(8m, summary.LowStockItems[0].UnitsSoldLast30Days);
        Assert.False(summary.LowStockItems[0].IsOutOfStock);

        Assert.Equal("Lento Agotado", summary.LowStockItems[1].Name);
        Assert.Equal(1m, summary.LowStockItems[1].UnitsSoldLast30Days);
        Assert.True(summary.LowStockItems[1].IsOutOfStock);

        Assert.Equal("Sin Rotación 30d", summary.LowStockItems[2].Name);
        Assert.Equal(0m, summary.LowStockItems[2].UnitsSoldLast30Days);
    }

    [Fact]
    public async Task GetSummaryAsync_Last7Days_BuildsDailySalesVsPurchasesSeries()
    {
        var savePurchase = _services.GetRequiredService<SavePurchaseHandler>();
        var completeSale = _services.GetRequiredService<CompleteSaleHandler>();
        var dashboard = _services.GetRequiredService<GetDashboardSummaryHandler>();

        var prodId = await CreateProductAsync("Refresco", stock: 20m, minStock: 5m, purchasePrice: 10m, salePrice: 15m);

        // 3 days ago: completed purchase ($200)
        _clock.SetUtcNow(new DateTimeOffset(2026, 12, 5, 11, 0, 0, TimeSpan.Zero));
        Assert.True((await savePurchase.HandleAsync(new SavePurchaseRequest(
            PurchaseId: null,
            SupplierId: null,
            Notes: null,
            AveragePurchasePrice: false,
            CompleteNow: true,
            Items: [new SavePurchaseItemRequest(prodId, 20m, 0m, false, 10m, 15m)]))).IsSuccess);

        // Today: draft purchase ($500 - must be ignored) + sale ($150)
        _clock.SetUtcNow(new DateTimeOffset(2026, 12, 8, 16, 0, 0, TimeSpan.Zero));
        Assert.True((await savePurchase.HandleAsync(new SavePurchaseRequest(
            PurchaseId: null,
            SupplierId: null,
            Notes: null,
            AveragePurchasePrice: false,
            CompleteNow: false,
            Items: [new SavePurchaseItemRequest(prodId, 50m, 0m, false, 10m, 15m)]))).IsSuccess);

        Assert.True((await completeSale.HandleAsync(new CompleteSaleRequest(
            Items: [new(prodId, 10m)],
            CashAmount: 150m,
            CardAmount: 0m,
            TransferAmount: 0m))).IsSuccess);

        var summary = await dashboard.HandleAsync(DashboardPeriod.Last7Days);

        Assert.Equal(7, summary.CashFlowSeries.Count);
        Assert.Equal(150m, summary.SalesTotal);
        Assert.Equal(200m, summary.PeriodPurchasesTotal);
        Assert.Equal(200m, summary.CashFlowSeries[3].PurchasesTotal);
        Assert.Equal(0m, summary.CashFlowSeries[3].SalesTotal);
        Assert.Equal(150m, summary.CashFlowSeries[6].SalesTotal);
        Assert.Equal(0m, summary.CashFlowSeries[6].PurchasesTotal);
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
