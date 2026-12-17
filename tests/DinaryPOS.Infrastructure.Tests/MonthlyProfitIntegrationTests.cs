using DinaryPOS.Application;
using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Features.Expenses.SaveExpense;
using DinaryPOS.Application.Features.Expenses.SaveExpenseCategory;
using DinaryPOS.Application.Features.Inventory.SaveProduct;
using DinaryPOS.Application.Features.Reports.CancelSale;
using DinaryPOS.Application.Features.Reports.GetMonthlyExpenseDetails;
using DinaryPOS.Application.Features.Reports.GetMonthlyProfit;
using DinaryPOS.Application.Features.Reports.GetMonthlyShrinkageDetails;
using DinaryPOS.Application.Features.Reports.GetSaleDetail;
using DinaryPOS.Application.Features.Reports.ReturnSaleItem;
using DinaryPOS.Application.Features.Sales.CompleteSale;
using DinaryPOS.Application.Features.Shrinkages.SaveShrinkage;
using DinaryPOS.Application.Features.Users;
using DinaryPOS.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace DinaryPOS.Infrastructure.Tests;

public sealed class MonthlyProfitIntegrationTests : IAsyncLifetime
{
    private static readonly TimeZoneInfo StoreTimeZone =
        TimeZoneInfo.CreateCustomTimeZone("MX-Monthly", TimeSpan.FromHours(-6), "MX-Monthly", "MX-Monthly");

    private readonly string _tempDir;
    private readonly ManualZonedTimeProvider _clock;
    private readonly ServiceProvider _services;

    public MonthlyProfitIntegrationTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"dinarypos-monthly-profit-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        var dbPath = Path.Combine(_tempDir, "test.db");

        _clock = new ManualZonedTimeProvider(Local(2026, 10, 1, 9, 0));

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
    public async Task GetMonthlyProfitAndExpenseDetails_ShouldAggregateMonthsDescendingHandleReturnsTaxNoCostAndExpenseOnlyMonths()
    {
        var setupAdmin = _services.GetRequiredService<SetupInitialAdminHandler>();
        var saveProduct = _services.GetRequiredService<SaveProductHandler>();
        var completeSale = _services.GetRequiredService<CompleteSaleHandler>();
        var cancelSale = _services.GetRequiredService<CancelSaleHandler>();
        var returnSaleItem = _services.GetRequiredService<ReturnSaleItemHandler>();
        var getSaleDetail = _services.GetRequiredService<GetSaleDetailHandler>();
        var saveExpenseCategory = _services.GetRequiredService<SaveExpenseCategoryHandler>();
        var saveExpense = _services.GetRequiredService<SaveExpenseHandler>();
        var getMonthlyProfit = _services.GetRequiredService<GetMonthlyProfitHandler>();
        var getExpenseDetails = _services.GetRequiredService<GetMonthlyExpenseDetailsHandler>();
        var getShrinkageDetails = _services.GetRequiredService<GetMonthlyShrinkageDetailsHandler>();
        var saveShrinkage = _services.GetRequiredService<SaveShrinkageHandler>();

        await setupAdmin.HandleAsync(new SetupInitialAdminRequest("Rosa Admin", "rosa", null, "1234"));

        var pTax = (await saveProduct.CreateAsync(new SaveProductRequest(
            "Refresco IVA", null, null, "7501", 30m, null, null, DatabaseInitializer.DefaultPieceUnitId,
            null, null, 10m, 20m, null, null, 16m, null, false, []))).Value;

        var pNoCost = (await saveProduct.CreateAsync(new SaveProductRequest(
            "Bolsa sin costo", null, null, "7502", 30m, null, null, DatabaseInitializer.DefaultPieceUnitId,
            null, null, null, 15m, null, null, null, null, false, []))).Value;

        var rentaCatId = (await saveExpenseCategory.HandleAsync(new SaveExpenseCategoryRequest(null, "Local"))).Value;

        // Month 1 (2026-10): Expenses only ($500) -> $0 revenue, -$500 net profit
        _clock.SetLocal(Local(2026, 10, 15, 10, 0));
        Assert.True((await saveExpense.HandleAsync(new SaveExpenseRequest(
            null, "Limpieza inicial", null, 500m, new DateOnly(2026, 10, 15), "Nota oct"))).IsSuccess);

        // Month 2 (2026-11): 2026-11-30 23:30 local (-06:00) == 2026-12-01 05:30 UTC (must count in 2026-11!)
        // 3*pTax (sub $60, tax $9.60, total $69.60, cost $30, gross profit $30) + partial return of 1 unit later in Dec -> net 2*pTax ($46.40 total, $40 sub, $6.40 tax, $20 cost, $20 profit)
        _clock.SetLocal(Local(2026, 11, 30, 23, 30));
        var novSale = await completeSale.HandleAsync(new CompleteSaleRequest(
            [new CompleteSaleItemRequest(pTax, 3m)], 100m, 0m, 0m));
        Assert.True(novSale.IsSuccess);

        // Partial return done in Dec must still adjust Nov
        _clock.SetLocal(Local(2026, 12, 2, 11, 0));
        var novDetail = await getSaleDetail.HandleAsync(novSale.Value.SaleId);
        Assert.NotNull(novDetail);
        Assert.True((await returnSaleItem.HandleAsync(novSale.Value.SaleId, novDetail!.Items[0].Id, 1m)).IsSuccess);

        // Month 3 (2026-12):
        // Sale 1: 1*pTax ($23.20, sub $20, tax $3.20, cost $10, gross $10) + 1*pNoCost ($15, no cost -> excluded from profit, ItemsWithoutCost=1)
        _clock.SetLocal(Local(2026, 12, 5, 14, 0));
        Assert.True((await completeSale.HandleAsync(new CompleteSaleRequest(
            [new(pTax, 1m), new(pNoCost, 1m)], 40m, 0m, 0m))).IsSuccess);

        // Sale 2 (Cancelled): must be excluded completely
        var cancelledDec = await completeSale.HandleAsync(new CompleteSaleRequest([new(pTax, 5m)], 120m, 0m, 0m));
        Assert.True(cancelledDec.IsSuccess);
        Assert.True((await cancelSale.CancelTicketAsync(cancelledDec.Value.SaleId)).IsSuccess);

        // Dec Expenses: $150 (with category) + $50 (no category) = $200
        Assert.True((await saveExpense.HandleAsync(new SaveExpenseRequest(
            null, "Renta dec", rentaCatId, 150m, new DateOnly(2026, 12, 1), "Pago 1"))).IsSuccess);
        Assert.True((await saveExpense.HandleAsync(new SaveExpenseRequest(
            null, "Escalera", null, 50m, new DateOnly(2026, 12, 6), null))).IsSuccess);

        // Dec Completed Shrinkage: 1*pTax ($10 cost) + 1*pNoCost ($0 cost, 1 missing cost); draft must be ignored
        _clock.SetLocal(Local(2026, 12, 7, 18, 0));
        Assert.True((await saveShrinkage.HandleAsync(new SaveShrinkageRequest(
            null, "Lata abollada", true, [new(pTax, 1m), new(pNoCost, 1m)]))).IsSuccess);
        Assert.True((await saveShrinkage.HandleAsync(new SaveShrinkageRequest(
            null, "Borrador ignorado", false, [new(pTax, 2m)]))).IsSuccess);

        var result = await getMonthlyProfit.HandleAsync();

        // Descending order: 2026-12, 2026-11, 2026-10
        Assert.Equal(3, result.Rows.Count);
        Assert.Equal("2026-12", result.Rows[0].YearMonthLabel);
        Assert.Equal("2026-11", result.Rows[1].YearMonthLabel);
        Assert.Equal("2026-10", result.Rows[2].YearMonthLabel);

        var dec = result.Rows[0];
        Assert.Equal(38.20m, dec.RevenueTotal); // 23.20 + 15.00
        Assert.Equal(10.00m, dec.CostOfGoodsSold);
        Assert.Equal(200.00m, dec.ExpensesTotal);
        Assert.Equal(2, dec.ExpensesCount);
        Assert.Equal(10.00m, dec.ShrinkagesTotal);
        Assert.Equal(1, dec.ShrinkagesCount);
        Assert.Equal(1, dec.ShrinkageItemsWithoutCostCount);
        Assert.Equal(3.20m, dec.TaxTotal);
        Assert.Equal(10.00m, dec.RegisteredGrossProfit);
        Assert.Equal(-200.00m, dec.NetProfit); // 10 - 200 - 10
        Assert.Equal(1, dec.ItemsWithoutCostCount);

        var nov = result.Rows[1];
        Assert.Equal(46.40m, nov.RevenueTotal);
        Assert.Equal(20.00m, nov.CostOfGoodsSold);
        Assert.Equal(0.00m, nov.ExpensesTotal);
        Assert.Equal(0.00m, nov.ShrinkagesTotal);
        Assert.Equal(6.40m, nov.TaxTotal);
        Assert.Equal(20.00m, nov.RegisteredGrossProfit);
        Assert.Equal(20.00m, nov.NetProfit);
        Assert.Equal(0, nov.ItemsWithoutCostCount);

        var oct = result.Rows[2];
        Assert.Equal(0m, oct.RevenueTotal);
        Assert.Equal(500m, oct.ExpensesTotal);
        Assert.Equal(-500m, oct.NetProfit);

        // Summary totals
        Assert.Equal(3, result.Summary.MonthsCount);
        Assert.Equal(84.60m, result.Summary.RevenueTotal);
        Assert.Equal(30.00m, result.Summary.CostOfGoodsSold);
        Assert.Equal(700.00m, result.Summary.ExpensesTotal);
        Assert.Equal(10.00m, result.Summary.ShrinkagesTotal);
        Assert.Equal(1, result.Summary.ShrinkageItemsWithoutCostCount);
        Assert.Equal(9.60m, result.Summary.TaxTotal);
        Assert.Equal(-680.00m, result.Summary.NetProfit);
        Assert.Equal(1, result.Summary.ItemsWithoutCostCount);

        // Shrinkage breakdown modal query for 2026-12
        var decShrinkages = await getShrinkageDetails.HandleAsync(2026, 12);
        var decShrink = Assert.Single(decShrinkages);
        Assert.Equal("#M00001", decShrink.FolioDisplay);
        Assert.Equal("Lata abollada", decShrink.Notes);
        Assert.Equal(2m, decShrink.TotalUnits);
        Assert.Equal(10.00m, decShrink.TotalCost);
        Assert.Equal(1, decShrink.ItemsWithoutCostCount);

        // Expense breakdown modal query for 2026-12
        var decExpenses = await getExpenseDetails.HandleAsync(2026, 12);
        Assert.Equal(2, decExpenses.Count);
        Assert.Equal("Escalera", decExpenses[0].Concept);
        Assert.Equal("Sin categoría", decExpenses[0].CategoryName);
        Assert.Equal("Rosa Admin", decExpenses[0].UserName);
        Assert.Equal(50m, decExpenses[0].Amount);

        Assert.Equal("Renta dec", decExpenses[1].Concept);
        Assert.Equal("Local", decExpenses[1].CategoryName);
        Assert.Equal(150m, decExpenses[1].Amount);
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
