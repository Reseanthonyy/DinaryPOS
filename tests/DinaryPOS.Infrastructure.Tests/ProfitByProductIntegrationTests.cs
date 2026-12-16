using DinaryPOS.Application;
using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Application.Features.Categories.SaveCategory;
using DinaryPOS.Application.Features.Inventory.SaveProduct;
using DinaryPOS.Application.Features.Inventory.SetProductActive;
using DinaryPOS.Application.Features.Reports.CancelSale;
using DinaryPOS.Application.Features.Reports.GetProfitByProduct;
using DinaryPOS.Application.Features.Reports.GetSaleDetail;
using DinaryPOS.Application.Features.Reports.GetSalesReport;
using DinaryPOS.Application.Features.Reports.ReturnSaleItem;
using DinaryPOS.Application.Features.Sales.CompleteSale;
using DinaryPOS.Application.Features.Suppliers.SaveSupplier;
using DinaryPOS.Application.Features.Users;
using DinaryPOS.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace DinaryPOS.Infrastructure.Tests;

public sealed class ProfitByProductIntegrationTests : IAsyncLifetime
{
    private static readonly TimeZoneInfo StoreTimeZone =
        TimeZoneInfo.CreateCustomTimeZone("MX-ProfitProduct", TimeSpan.FromHours(-6), "MX-ProfitProduct", "MX-ProfitProduct");

    private readonly string _tempDir;
    private readonly ManualZonedTimeProvider _clock;
    private readonly ServiceProvider _services;

    public ProfitByProductIntegrationTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"dinarypos-profit-product-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        var dbPath = Path.Combine(_tempDir, "test.db");

        _clock = new ManualZonedTimeProvider(Local(2026, 12, 16, 10, 0));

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
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    private static DateTimeOffset Local(int year, int month, int day, int hour = 12, int minute = 0)
        => new(year, month, day, hour, minute, 0, TimeSpan.FromHours(-6));

    [Fact]
    public async Task GetProfitByProduct_ShouldAggregateReconcileWithSalesReportFilterSortPaginateAndHandleReturnsNoCostAndSoftDelete()
    {
        var setupAdmin = _services.GetRequiredService<SetupInitialAdminHandler>();
        var saveSupplier = _services.GetRequiredService<SaveSupplierHandler>();
        var saveCategory = _services.GetRequiredService<SaveCategoryHandler>();
        var saveProduct = _services.GetRequiredService<SaveProductHandler>();
        var setActive = _services.GetRequiredService<SetProductActiveHandler>();
        var completeSale = _services.GetRequiredService<CompleteSaleHandler>();
        var cancelSale = _services.GetRequiredService<CancelSaleHandler>();
        var returnSaleItem = _services.GetRequiredService<ReturnSaleItemHandler>();
        var getSaleDetail = _services.GetRequiredService<GetSaleDetailHandler>();
        var getSalesReport = _services.GetRequiredService<GetSalesReportHandler>();
        var getProfitByProduct = _services.GetRequiredService<GetProfitByProductHandler>();

        await setupAdmin.HandleAsync(new SetupInitialAdminRequest("Rosa Admin", "rosa", null, "1234"));

        var supBimbo = (await saveSupplier.CreateAsync(new SaveSupplierRequest("Bimbo Norte", null, null, null, null))).Value;
        var supCoca = (await saveSupplier.CreateAsync(new SaveSupplierRequest("Coca-Cola", null, null, null, null))).Value;
        var catBebidas = (await saveCategory.CreateAsync(new SaveCategoryRequest("Bebidas", null))).Value;
        var catAbarrotes = (await saveCategory.CreateAsync(new SaveCategoryRequest("Abarrotes", null))).Value;

        var refrescoId = (await saveProduct.CreateAsync(new SaveProductRequest(
            "Refresco Naranja 600ml", null, null, "7501001", 50m, null, null, DatabaseInitializer.DefaultPieceUnitId,
            catBebidas, supCoca, 12m, 20m, null, null, 16m, null, false, []))).Value;

        var panId = (await saveProduct.CreateAsync(new SaveProductRequest(
            "Pan Blanco", null, null, "7502002", 40m, null, null, DatabaseInitializer.DefaultPieceUnitId,
            catAbarrotes, supBimbo, 30m, 25m, null, null, null, null, false, []))).Value;

        var bolsaId = (await saveProduct.CreateAsync(new SaveProductRequest(
            "Bolsa ecológica", null, null, "7503003", 100m, null, null, DatabaseInitializer.DefaultPieceUnitId,
            null, null, null, 5m, null, null, null, null, false, []))).Value;

        var legacyPromoId = (await saveProduct.CreateAsync(new SaveProductRequest(
            "Café promoción", null, null, "7504004", 20m, null, null, DatabaseInitializer.DefaultPieceUnitId,
            catBebidas, supBimbo, 10m, 22m, null, null, null, null, false, []))).Value;

        // Earlier in month (Dec 5, 2026): 3 x Refresco (Sub 60, IVA 9.60, Total 69.60, Cost 36, Profit 24)
        _clock.SetLocal(Local(2026, 12, 5, 11, 0));
        Assert.True((await completeSale.HandleAsync(new CompleteSaleRequest(
            [new CompleteSaleItemRequest(refrescoId, 3m)], 100m, 0m, 0m))).IsSuccess);

        // Today (Dec 16, 2026) tickets:
        // Ticket A (10:30): 2 x Refresco (Sub 40, IVA 6.40, Total 46.40, Cost 24, Profit 16) + 2 x Pan (loss: -10)
        _clock.SetLocal(Local(2026, 12, 16, 10, 30));
        Assert.True((await completeSale.HandleAsync(new CompleteSaleRequest(
            [
                new CompleteSaleItemRequest(refrescoId, 2m),
                new CompleteSaleItemRequest(panId, 2m),
            ],
            150m, 0m, 0m))).IsSuccess);

        // Ticket B (14:00): 4 x Bolsa (no cost, Sub 20, Total 20) + 2 x Café (partial return 1 later -> net 1 * 22 = 22, Cost 10, Profit 12)
        _clock.SetLocal(Local(2026, 12, 16, 14, 0));
        var ticketBRes = await completeSale.HandleAsync(new CompleteSaleRequest(
            [
                new CompleteSaleItemRequest(bolsaId, 4m),
                new CompleteSaleItemRequest(legacyPromoId, 2m),
            ],
            100m, 0m, 0m));
        Assert.True(ticketBRes.IsSuccess);

        // Partial return of 1 x Café promo & soft delete legacyPromoId afterwards
        var detailB = await getSaleDetail.HandleAsync(ticketBRes.Value.SaleId);
        var cafeItemId = detailB!.Items.Single(i => i.ProductName == "Café promoción").Id;
        Assert.True((await returnSaleItem.HandleAsync(ticketBRes.Value.SaleId, cafeItemId, 1m)).IsSuccess);
        Assert.True((await setActive.HandleAsync(legacyPromoId, isActive: false)).IsSuccess);

        // Ticket C (15:00): Cancelled sale (must be excluded completely)
        _clock.SetLocal(Local(2026, 12, 16, 15, 0));
        var ticketCRes = await completeSale.HandleAsync(new CompleteSaleRequest(
            [new CompleteSaleItemRequest(refrescoId, 10m)], 250m, 0m, 0m));
        Assert.True(ticketCRes.IsSuccess);
        Assert.True((await cancelSale.CancelTicketAsync(ticketCRes.Value.SaleId)).IsSuccess);

        // 1) Filter "Hoy" (Dec 16, 2026 local) and verify reconciliation against GetSalesReportHandler
        var todayStartUtc = Local(2026, 12, 16, 0, 0).ToUniversalTime();
        var todayByProduct = await getProfitByProduct.HandleAsync(
            new ProfitByProductFilter(FromUtc: todayStartUtc),
            new PageRequest(1, 25));
        var todaySalesReport = await getSalesReport.HandleAsync(
            new SalesReportFilter(FromUtc: todayStartUtc));

        Assert.Equal(4, todayByProduct.Rows.Count);
        Assert.Equal(todaySalesReport.Summary.TotalSold, todayByProduct.Summary.TotalSales);
        Assert.Equal(todaySalesReport.Summary.TaxTotal, todayByProduct.Summary.TotalTax);
        Assert.Equal(todaySalesReport.Summary.TotalProfit, todayByProduct.Summary.TotalProfit);
        Assert.Equal(todaySalesReport.Summary.ItemsWithoutCostCount, todayByProduct.Summary.ItemsWithoutCostCount);

        // Default sort: profit descending, no-cost ("Bolsa ecológica") at the end
        Assert.Equal("Refresco Naranja 600ml", todayByProduct.Rows[0].ProductName);
        Assert.Equal(16m, todayByProduct.Rows[0].Profit);
        Assert.Equal(46.40m, todayByProduct.Rows[0].SalesTotal);
        Assert.Equal(24m, todayByProduct.Rows[0].CostOfGoodsSold);
        Assert.Equal(6.40m, todayByProduct.Rows[0].TaxTotal);

        Assert.Equal("Café promoción", todayByProduct.Rows[1].ProductName);
        Assert.False(todayByProduct.Rows[1].IsProductActive);
        Assert.Equal(1m, todayByProduct.Rows[1].UnitsSold);
        Assert.Equal(12m, todayByProduct.Rows[1].Profit);

        Assert.Equal("Pan Blanco", todayByProduct.Rows[2].ProductName);
        Assert.Equal(-10m, todayByProduct.Rows[2].Profit);

        Assert.Equal("Bolsa ecológica", todayByProduct.Rows[3].ProductName);
        Assert.Null(todayByProduct.Rows[3].CostOfGoodsSold);
        Assert.Null(todayByProduct.Rows[3].Profit);
        Assert.Equal(1, todayByProduct.Rows[3].ItemsWithoutCostCount);

        // 2) Full month aggregates Dec 5 + Dec 16 Refresco into single row (5 pz, $116 sales, $60 cost, $16 tax, $40 profit)
        var monthStartUtc = Local(2026, 12, 1, 0, 0).ToUniversalTime();
        var monthResult = await getProfitByProduct.HandleAsync(
            new ProfitByProductFilter(FromUtc: monthStartUtc));
        var refrescoMonth = monthResult.Rows.Single(r => r.ProductId == refrescoId);
        Assert.Equal(5m, refrescoMonth.UnitsSold);
        Assert.Equal(116.00m, refrescoMonth.SalesTotal);
        Assert.Equal(60.00m, refrescoMonth.CostOfGoodsSold);
        Assert.Equal(16.00m, refrescoMonth.TaxTotal);
        Assert.Equal(40.00m, refrescoMonth.Profit);

        // 3) Supplier, Category & accent-insensitive Search filters recalculate summary
        var onlyCoca = await getProfitByProduct.HandleAsync(
            new ProfitByProductFilter(FromUtc: monthStartUtc, SupplierId: supCoca));
        Assert.Single(onlyCoca.Rows);
        Assert.Equal(116.00m, onlyCoca.Summary.TotalSales);
        Assert.Equal(40.00m, onlyCoca.Summary.TotalProfit);

        var withoutSupplier = await getProfitByProduct.HandleAsync(
            new ProfitByProductFilter(FromUtc: monthStartUtc, OnlyWithoutSupplier: true));
        Assert.Equal("Bolsa ecológica", Assert.Single(withoutSupplier.Rows).ProductName);

        var searchAccent = await getProfitByProduct.HandleAsync(
            new ProfitByProductFilter(SearchText: "cafe promocion", FromUtc: monthStartUtc));
        Assert.Equal("Café promoción", Assert.Single(searchAccent.Rows).ProductName);

        // 4) Ascending profit sort keeps no-cost item at the end; pagination preserves full summary
        var ascProfit = await getProfitByProduct.HandleAsync(
            new ProfitByProductFilter(FromUtc: todayStartUtc),
            new PageRequest(1, 2, SortBy: "profit", SortDirection: SortDirection.Ascending));
        Assert.Equal(2, ascProfit.Rows.Count);
        Assert.Equal(4, ascProfit.TotalCount);
        Assert.Equal("Pan Blanco", ascProfit.Rows[0].ProductName);
        Assert.Equal("Café promoción", ascProfit.Rows[1].ProductName);
        Assert.Equal(todayByProduct.Summary.TotalProfit, ascProfit.Summary.TotalProfit);

        // 5) Inverted custom date range returns empty
        var inverted = await getProfitByProduct.HandleAsync(new ProfitByProductFilter(
            FromUtc: Local(2026, 12, 17, 0, 0).ToUniversalTime(),
            ToUtc: Local(2026, 12, 15, 23, 59).ToUniversalTime()));
        Assert.Empty(inverted.Rows);
        Assert.Equal(0m, inverted.Summary.TotalSales);
    }

    private sealed class ManualZonedTimeProvider : TimeProvider
    {
        private DateTimeOffset _utcNow;

        public ManualZonedTimeProvider(DateTimeOffset initialTime)
        {
            _utcNow = initialTime.ToUniversalTime();
        }

        public override TimeZoneInfo LocalTimeZone => StoreTimeZone;

        public void SetLocal(DateTimeOffset localTime) => _utcNow = localTime.ToUniversalTime();

        public override DateTimeOffset GetUtcNow() => _utcNow;
    }
}
