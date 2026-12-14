using DinaryPOS.Application;
using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Features.Dashboard.GetDashboardSummary;
using DinaryPOS.Application.Features.Expenses.GetExpenseCategories;
using DinaryPOS.Application.Features.Expenses.GetExpenses;
using DinaryPOS.Application.Features.Expenses.ProcessDueRecurringExpenses;
using DinaryPOS.Application.Features.Expenses.SaveExpense;
using DinaryPOS.Application.Features.Expenses.SaveRecurringExpense;
using DinaryPOS.Application.Features.Inventory.SaveProduct;
using DinaryPOS.Application.Features.Purchases.GetPurchases;
using DinaryPOS.Application.Features.Purchases.SavePurchase;
using DinaryPOS.Application.Features.Reports.CancelSale;
using DinaryPOS.Application.Features.Reports.GetMonthlyExpenseDetails;
using DinaryPOS.Application.Features.Reports.GetMonthlyProfit;
using DinaryPOS.Application.Features.Reports.GetSaleDetail;
using DinaryPOS.Application.Features.Reports.GetSalesReport;
using DinaryPOS.Application.Features.Reports.ReturnSaleItem;
using DinaryPOS.Application.Features.Sales.CompleteSale;
using DinaryPOS.Application.Features.Suppliers.SaveSupplier;
using DinaryPOS.Domain.Expenses;
using DinaryPOS.Domain.Sales;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace DinaryPOS.Infrastructure.Tests;

public sealed class FinancialLifecycleSimulationTests : IAsyncLifetime
{
    private static readonly TimeZoneInfo StoreTimeZone =
        TimeZoneInfo.CreateCustomTimeZone("MX-Sim", TimeSpan.FromHours(-6), "MX-Sim", "MX-Sim");

    private readonly string _tempDir;
    private readonly ManualZonedTimeProvider _clock;
    private readonly ServiceProvider _services;

    public FinancialLifecycleSimulationTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"dinarypos-fin-sim-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        var dbPath = Path.Combine(_tempDir, "test.db");

        _clock = new ManualZonedTimeProvider(Local(2025, 11, 1, 9, 0));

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
                // Ignore transient SQLite cleanup locks
            }
        }
    }

    private static DateTimeOffset Local(int year, int month, int day, int hour = 12, int minute = 0)
        => new(year, month, day, hour, minute, 0, TimeSpan.FromHours(-6));

    private async Task<Guid> CreateProductAsync(
        string name,
        decimal stock,
        decimal? purchasePrice,
        decimal salePrice,
        decimal? minStock = null,
        decimal? wholesaleMinQty = null,
        decimal? wholesalePrice = null,
        decimal? taxRate = null)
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
            WholesaleMinQuantity: wholesaleMinQty,
            WholesalePrice: wholesalePrice,
            TaxRate: taxRate,
            SourceImageFilePath: null,
            RemoveExistingImage: false,
            SalesGroupIds: []));

        Assert.True(res.IsSuccess);
        return res.Value;
    }

    [Fact]
    public async Task FourteenMonthStoreOperation_AcrossYearBoundaryAndShortMonths_ReconcilesAllFinancialModulesToTheCent()
    {
        var completeSale = _services.GetRequiredService<CompleteSaleHandler>();
        var cancelSale = _services.GetRequiredService<CancelSaleHandler>();
        var savePurchase = _services.GetRequiredService<SavePurchaseHandler>();
        var saveExpense = _services.GetRequiredService<SaveExpenseHandler>();
        var saveRecurring = _services.GetRequiredService<SaveRecurringExpenseHandler>();
        var processRecurring = _services.GetRequiredService<ProcessDueRecurringExpensesHandler>();
        var getSalesReport = _services.GetRequiredService<GetSalesReportHandler>();
        var getMonthlyProfit = _services.GetRequiredService<GetMonthlyProfitHandler>();
        var getMonthlyExpenseDetails = _services.GetRequiredService<GetMonthlyExpenseDetailsHandler>();
        var getExpenses = _services.GetRequiredService<GetExpensesHandler>();
        var dashboard = _services.GetRequiredService<GetDashboardSummaryHandler>();

        // --- Month 1: Nov 2025 setup ---
        _clock.SetLocal(Local(2025, 11, 1, 9, 0));
        var p1TaxWholesale = await CreateProductAsync(
            "Refresco 600ml",
            stock: 50m,
            purchasePrice: 10.00m,
            salePrice: 20.00m,
            minStock: 10m,
            wholesaleMinQty: 6m,
            wholesalePrice: 18.00m,
            taxRate: 16m);
        var p2Bulk = await CreateProductAsync(
            "Queso granel",
            stock: 10.0m,
            purchasePrice: 80.00m,
            salePrice: 120.00m,
            minStock: 2m);
        var p3NullCost = await CreateProductAsync(
            "Bolsa camiseta",
            stock: 100m,
            purchasePrice: null,
            salePrice: 2.00m);
        var p4ZeroCost = await CreateProductAsync(
            "Promo costo cero",
            stock: 30m,
            purchasePrice: 0.00m,
            salePrice: 15.00m);
        var p5Loss = await CreateProductAsync(
            "Oferta liquidación",
            stock: 10m,
            purchasePrice: 25.00m,
            salePrice: 20.00m);

        Assert.True((await saveRecurring.HandleAsync(new SaveRecurringExpenseRequest(
            Id: null,
            Concept: "Renta local",
            CategoryId: null,
            IsFixedAmount: true,
            DefaultAmount: 4000m,
            Period: RecurrencePeriod.Monthly,
            NextDueDate: new DateOnly(2025, 11, 1),
            AutoRegister: true,
            Notes: null))).IsSuccess);

        var novRecurring = await processRecurring.HandleAsync();
        Assert.Equal(1, novRecurring.AutoRegisteredCount);

        // Nov 15, 2025: 2 x P1 => Sub $40.00, IVA $6.40, Total $46.40, Profit $20.00
        _clock.SetLocal(Local(2025, 11, 15, 12, 0));
        Assert.True((await completeSale.HandleAsync(new CompleteSaleRequest(
            [new(p1TaxWholesale, 2m)], 50m, 0m, 0m))).IsSuccess);

        // --- Month 2: Dec 2025 & Year Boundary ---
        _clock.SetLocal(Local(2025, 12, 5, 10, 0));
        Assert.Equal(1, (await processRecurring.HandleAsync()).AutoRegisteredCount);

        // Wholesale 6 x P1 => UnitPrice $18.00, Sub $108.00, IVA $17.28, Total $125.28, Profit $48.00
        Assert.True((await completeSale.HandleAsync(new CompleteSaleRequest(
            [new(p1TaxWholesale, 6m)], 130m, 0m, 0m))).IsSuccess);

        // Dec 31, 2025 23:30 -06:00 (2026-01-01 05:30Z): must belong to Dec 2025, NOT Jan 2026
        _clock.SetLocal(Local(2025, 12, 31, 23, 30));
        Assert.True((await completeSale.HandleAsync(new CompleteSaleRequest(
            [new(p1TaxWholesale, 1m)], 25m, 0m, 0m))).IsSuccess);

        // --- Month 3: Jan 2026 (verify MTD vs MTD across year boundary) ---
        _clock.SetLocal(Local(2026, 1, 5, 14, 0));
        Assert.Equal(1, (await processRecurring.HandleAsync()).AutoRegisteredCount);
        // 3 x P1 => Sub $60.00, IVA $9.60, Total $69.60, Profit $30.00
        Assert.True((await completeSale.HandleAsync(new CompleteSaleRequest(
            [new(p1TaxWholesale, 3m)], 70m, 0m, 0m))).IsSuccess);

        _clock.SetLocal(Local(2026, 1, 10, 12, 0));
        var janDashboard = await dashboard.HandleAsync(DashboardPeriod.ThisMonth);
        Assert.Equal(69.60m, janDashboard.SalesTotal);
        Assert.Equal(125.28m, janDashboard.PreviousPeriodSalesTotal); // Dec 1..10 excludes Dec 31 ($23.20)
        Assert.Equal(-44.4m, janDashboard.SalesChangePercent);

        // --- Months 4-5: Short Feb 2026 (28 days) vs Mar 31, 2026 ---
        _clock.SetLocal(Local(2026, 2, 10, 11, 0));
        Assert.True((await completeSale.HandleAsync(new CompleteSaleRequest(
            [new(p2Bulk, 2m)], 240m, 0m, 0m))).IsSuccess); // $240.00

        _clock.SetLocal(Local(2026, 2, 28, 19, 0));
        Assert.True((await completeSale.HandleAsync(new CompleteSaleRequest(
            [new(p2Bulk, 1m)], 120m, 0m, 0m))).IsSuccess); // $120.00 => Feb total = $360.00

        _clock.SetLocal(Local(2026, 3, 15, 12, 0));
        Assert.Equal(2, (await processRecurring.HandleAsync()).AutoRegisteredCount); // Feb + Mar rent
        Assert.True((await completeSale.HandleAsync(new CompleteSaleRequest(
            [new(p2Bulk, 1m)], 120m, 0m, 0m))).IsSuccess); // $120.00

        _clock.SetLocal(Local(2026, 3, 31, 18, 0));
        Assert.True((await completeSale.HandleAsync(new CompleteSaleRequest(
            [new(p2Bulk, 1m)], 120m, 0m, 0m))).IsSuccess); // $120.00 => Mar total = $240.00

        var marDashboard = await dashboard.HandleAsync(DashboardPeriod.ThisMonth);
        Assert.Equal(240.00m, marDashboard.SalesTotal);
        Assert.Equal(360.00m, marDashboard.PreviousPeriodSalesTotal); // Clamped cleanly to Feb 1..28
        Assert.Equal(-33.3m, marDashboard.SalesChangePercent);

        // --- Months 6-13: Weighted-average purchase + bonus proration & Nov 2026 baseline ---
        // P1 stock before purchase = 50 - 2 - 6 - 1 - 3 = 38 @ $10.00
        // Purchase 10 @ $16.00 + 2 bonus prorated => effective $13.33, avg ((38*10) + (12*13.33))/50 = $10.80, stock = 50
        _clock.SetLocal(Local(2026, 6, 10, 11, 0));
        Assert.True((await savePurchase.HandleAsync(new SavePurchaseRequest(
            PurchaseId: null,
            SupplierId: null,
            Notes: "Compra medio año",
            AveragePurchasePrice: true,
            CompleteNow: true,
            Items: [new(p1TaxWholesale, 10m, 2m, true, 16.00m, 20.00m)]))).IsSuccess);

        // Catch up recurring rent through Nov 2026 (Apr..Nov = 8 months)
        _clock.SetLocal(Local(2026, 11, 5, 10, 0));
        Assert.Equal(8, (await processRecurring.HandleAsync()).AutoRegisteredCount);
        // Nov 5, 2026 sale for Dec 2026 MTD comparison: 1 x P1 ($23.20)
        Assert.True((await completeSale.HandleAsync(new CompleteSaleRequest(
            [new(p1TaxWholesale, 1m)], 25m, 0m, 0m))).IsSuccess); // P1 stock = 49

        // --- Month 14: Dec 2026 (within Last7Days & ThisMonth + Today) ---
        _clock.SetLocal(Local(2026, 12, 1, 9, 0));
        Assert.Equal(1, (await processRecurring.HandleAsync()).AutoRegisteredCount); // Dec 2026 rent ($4,000 on Dec 1)

        // Future expense inside Dec 2026 (must count in ThisMonth Expenses on Dec 8, matching ExpenseHistory!)
        Assert.True((await saveExpense.HandleAsync(new SaveExpenseRequest(
            Id: null,
            Concept: "Aguinaldo apoyo",
            CategoryId: null,
            Amount: 1500m,
            ExpenseDate: new DateOnly(2026, 12, 15),
            Frequency: ExpenseFrequency.OneTime,
            Notes: null))).IsSuccess);

        // Dec 2: Purchase on P2 (stock was 5.0 @ $80): +2 @ $90 => avg 580/7 = $82.86, stock = 7.0, purchase total = $180.00
        _clock.SetLocal(Local(2026, 12, 2, 10, 0));
        Assert.True((await savePurchase.HandleAsync(new SavePurchaseRequest(
            PurchaseId: null,
            SupplierId: null,
            Notes: "Compra queso",
            AveragePurchasePrice: true,
            CompleteNow: true,
            Items: [new(p2Bulk, 2m, 0m, false, 90.00m, 120.00m)]))).IsSuccess);

        // Dec 4: Draft purchase $999.00 (must NEVER be counted)
        _clock.SetLocal(Local(2026, 12, 4, 12, 0));
        Assert.True((await savePurchase.HandleAsync(new SavePurchaseRequest(
            PurchaseId: null,
            SupplierId: null,
            Notes: "Borrador ignorado",
            AveragePurchasePrice: true,
            CompleteNow: false,
            Items: [new(p1TaxWholesale, 50m, 0m, false, 19.98m, 20.00m)]))).IsSuccess);

        // Dec 5: Mixed sale (valid cost + null cost + $0.00 cost)
        // 1*P1 ($23.20 total, $20.00 sub, $10.80 cost, $9.20 profit) + 1*P3 ($2.00, null cost) + 1*P4 ($15.00, $0 cost)
        // Total = $40.20, Profit = $9.20, SubWithCost = $20.00, WithoutCost = 2, P1 stock = 48
        _clock.SetLocal(Local(2026, 12, 5, 13, 0));
        Assert.True((await completeSale.HandleAsync(new CompleteSaleRequest(
            [new(p1TaxWholesale, 1m), new(p3NullCost, 1m), new(p4ZeroCost, 1m)],
            50m, 0m, 0m))).IsSuccess);

        // Dec 8 (Today): Expense + Purchase + Loss Sale + Negative-stock Sale + Cancelled Sale
        _clock.SetLocal(Local(2026, 12, 8, 9, 0));
        Assert.True((await saveExpense.HandleAsync(new SaveExpenseRequest(
            Id: null,
            Concept: "Bolsas y rollos",
            CategoryId: null,
            Amount: 85.50m,
            ExpenseDate: new DateOnly(2026, 12, 8),
            Frequency: ExpenseFrequency.OneTime,
            Notes: null))).IsSuccess);

        // Purchase 2 * P1 @ $10.80 => $21.60, P1 stock = 50 @ $10.80
        Assert.True((await savePurchase.HandleAsync(new SavePurchaseRequest(
            PurchaseId: null,
            SupplierId: null,
            Notes: null,
            AveragePurchasePrice: true,
            CompleteNow: true,
            Items: [new(p1TaxWholesale, 2m, 0m, false, 10.80m, 20.00m)]))).IsSuccess);

        // Sale A (loss): 2 * P5 (sale $20, cost $25) => Total $40.00, Profit -$10.00, SubWithCost $40.00, P5 stock = 8
        Assert.True((await completeSale.HandleAsync(new CompleteSaleRequest(
            [new(p5Loss, 2m)], 40m, 0m, 0m))).IsSuccess);

        // Sale B (pushes P5 negative + sells P2): 10 * P5 ($200, profit -$50, P5 stock = -2) + 1 * P2 ($120, cost $82.86, profit $37.14, P2 stock = 6.0)
        // Total = $320.00, Profit = -$12.86, SubWithCost = $320.00
        Assert.True((await completeSale.HandleAsync(new CompleteSaleRequest(
            [new(p5Loss, 10m), new(p2Bulk, 1m)], 320m, 0m, 0m))).IsSuccess);

        // Sale C (cancelled right after): 5 * P1 ($116.00) -> excluded, P1 stock restored to 50
        var cancelledRes = await completeSale.HandleAsync(new CompleteSaleRequest(
            [new(p1TaxWholesale, 5m)], 120m, 0m, 0m));
        Assert.True(cancelledRes.IsSuccess);
        Assert.True((await cancelSale.CancelTicketAsync(cancelledRes.Value.SaleId)).IsSuccess);

        // --- Reconcile all modules at 2026-12-08 18:00 -06:00 ---
        _clock.SetLocal(Local(2026, 12, 8, 18, 0));

        // Expected InventoryValueAtCost: P1 (50 * $10.80 = $540.00) + P2 (6.0 * $82.86 = $497.16) = $1,037.16
        // (P3 null, P4 $0, P5 stock -2 <= 0 ignored)
        const decimal expectedInventoryValue = 1037.16m;

        // 1) TODAY (2026-12-08)
        var dashToday = await dashboard.HandleAsync(DashboardPeriod.Today);
        var reportToday = await getSalesReport.HandleAsync(new SalesReportFilter(
            FromUtc: Local(2026, 12, 8, 0, 0).ToUniversalTime(),
            ToUtc: Local(2026, 12, 9, 0, 0).AddTicks(-1).ToUniversalTime()));
        var expToday = await getExpenses.HandleAsync(new ExpensesFilter(
            FromDate: new DateOnly(2026, 12, 8),
            ToDate: new DateOnly(2026, 12, 8)));

        Assert.Equal(360.00m, dashToday.SalesTotal);
        Assert.Equal(reportToday.Summary.TotalSold, dashToday.SalesTotal);
        Assert.Equal(2, dashToday.SalesTicketsCount);
        Assert.Equal(reportToday.Summary.ActiveTicketsCount, dashToday.SalesTicketsCount);
        Assert.Equal(-22.86m, dashToday.GrossProfitTotal);
        Assert.Equal(reportToday.Summary.TotalProfit, dashToday.GrossProfitTotal);
        Assert.Equal(-6.4m, dashToday.GrossMarginPercent); // -22.86 / 360.00 * 100
        Assert.Equal(reportToday.Summary.ItemsWithoutCostCount, dashToday.ItemsWithoutCostCount);
        Assert.Equal(0, dashToday.ItemsWithoutCostCount);
        Assert.Equal(85.50m, dashToday.ExpensesTotal);
        Assert.Equal(expToday.TotalAmount, dashToday.ExpensesTotal);
        Assert.Equal(21.60m, dashToday.PeriodPurchasesTotal);
        Assert.Equal(expectedInventoryValue, dashToday.InventoryValueAtCost);
        Assert.Equal(dashToday.SalesTotal, dashToday.CashFlowSeries.Sum(p => p.SalesTotal));
        Assert.Equal(dashToday.PeriodPurchasesTotal, dashToday.CashFlowSeries.Sum(p => p.PurchasesTotal));

        // 2) LAST 7 DAYS (2026-12-02 .. 2026-12-08)
        var dashWeek = await dashboard.HandleAsync(DashboardPeriod.Last7Days);
        var reportWeek = await getSalesReport.HandleAsync(new SalesReportFilter(
            FromUtc: Local(2026, 12, 2, 0, 0).ToUniversalTime(),
            ToUtc: Local(2026, 12, 9, 0, 0).AddTicks(-1).ToUniversalTime()));
        var expWeek = await getExpenses.HandleAsync(new ExpensesFilter(
            FromDate: new DateOnly(2026, 12, 2),
            ToDate: new DateOnly(2026, 12, 8)));

        Assert.Equal(400.20m, dashWeek.SalesTotal);
        Assert.Equal(reportWeek.Summary.TotalSold, dashWeek.SalesTotal);
        Assert.Equal(3, dashWeek.SalesTicketsCount);
        Assert.Equal(reportWeek.Summary.ActiveTicketsCount, dashWeek.SalesTicketsCount);
        Assert.Equal(-13.66m, dashWeek.GrossProfitTotal); // +9.20 - 22.86
        Assert.Equal(reportWeek.Summary.TotalProfit, dashWeek.GrossProfitTotal);
        Assert.Equal(-3.6m, dashWeek.GrossMarginPercent); // -13.66 / (20 + 360) * 100 = -3.5947 -> -3.6%
        Assert.Equal(2, dashWeek.ItemsWithoutCostCount); // P3 (null) + P4 ($0.00)
        Assert.Equal(reportWeek.Summary.ItemsWithoutCostCount, dashWeek.ItemsWithoutCostCount);
        Assert.Equal(85.50m, dashWeek.ExpensesTotal); // Excludes Dec 1 rent & Dec 15 future expense
        Assert.Equal(expWeek.TotalAmount, dashWeek.ExpensesTotal);
        Assert.Equal(201.60m, dashWeek.PeriodPurchasesTotal); // $180.00 + $21.60 (excludes $999 draft)
        Assert.Equal(expectedInventoryValue, dashWeek.InventoryValueAtCost);
        Assert.Equal(dashWeek.SalesTotal, dashWeek.CashFlowSeries.Sum(p => p.SalesTotal));
        Assert.Equal(dashWeek.PeriodPurchasesTotal, dashWeek.CashFlowSeries.Sum(p => p.PurchasesTotal));

        // 3) THIS MONTH (2026-12-01..2026-12-08 sales/purchases; 2026-12-01..2026-12-31 expenses!)
        var dashMonth = await dashboard.HandleAsync(DashboardPeriod.ThisMonth);
        var reportMonth = await getSalesReport.HandleAsync(new SalesReportFilter(
            FromUtc: Local(2026, 12, 1, 0, 0).ToUniversalTime(),
            ToUtc: Local(2026, 12, 9, 0, 0).AddTicks(-1).ToUniversalTime()));
        var expMonth = await getExpenses.HandleAsync(new ExpensesFilter(
            FromDate: new DateOnly(2026, 12, 1),
            ToDate: new DateOnly(2026, 12, 31)));

        Assert.Equal(400.20m, dashMonth.SalesTotal);
        Assert.Equal(reportMonth.Summary.TotalSold, dashMonth.SalesTotal);
        Assert.Equal(23.20m, dashMonth.PreviousPeriodSalesTotal); // Nov 5, 2026 ($23.20) in 1..8 nov 2026
        Assert.Equal(-13.66m, dashMonth.GrossProfitTotal);
        Assert.Equal(reportMonth.Summary.TotalProfit, dashMonth.GrossProfitTotal);
        Assert.Equal(2, dashMonth.ItemsWithoutCostCount);
        Assert.Equal(reportMonth.Summary.ItemsWithoutCostCount, dashMonth.ItemsWithoutCostCount);
        Assert.Equal(5585.50m, dashMonth.ExpensesTotal); // $4,000 + $1,500 + $85.50
        Assert.Equal(expMonth.TotalAmount, dashMonth.ExpensesTotal);
        Assert.Equal(3, dashMonth.ExpensesCount);
        Assert.Equal(201.60m, dashMonth.PeriodPurchasesTotal);
        Assert.Equal(expectedInventoryValue, dashMonth.InventoryValueAtCost);
        Assert.Equal(dashMonth.SalesTotal, dashMonth.CashFlowSeries.Sum(p => p.SalesTotal));
        Assert.Equal(dashMonth.PeriodPurchasesTotal, dashMonth.CashFlowSeries.Sum(p => p.PurchasesTotal));

        // 4) UTILIDAD MENSUAL (all 14 months reconciled newest-first)
        var monthly = await getMonthlyProfit.HandleAsync();
        Assert.Equal(14, monthly.Rows.Count);
        Assert.Equal("2026-12", monthly.Rows[0].YearMonthLabel);
        Assert.Equal("2025-11", monthly.Rows[^1].YearMonthLabel);

        var dec2026 = monthly.Rows[0];
        Assert.Equal(dashMonth.SalesTotal, dec2026.RevenueTotal);
        Assert.Equal(393.66m, dec2026.CostOfGoodsSold);
        Assert.Equal(dashMonth.GrossProfitTotal, dec2026.RegisteredGrossProfit);
        Assert.Equal(dashMonth.ExpensesTotal, dec2026.ExpensesTotal);
        Assert.Equal(dashMonth.ExpensesCount, dec2026.ExpensesCount);
        Assert.Equal(3.20m, dec2026.TaxTotal);
        Assert.Equal(SalePricingCalculator.RoundCurrency(dashMonth.GrossProfitTotal - dashMonth.ExpensesTotal), dec2026.NetProfit);
        Assert.Equal(dashMonth.ItemsWithoutCostCount, dec2026.ItemsWithoutCostCount);

        var dec2026ExpenseDetails = await getMonthlyExpenseDetails.HandleAsync(2026, 12);
        Assert.Equal(3, dec2026ExpenseDetails.Count);
        Assert.Equal(dashMonth.ExpensesTotal, dec2026ExpenseDetails.Sum(e => e.Amount));

        // Dec 31, 2025 23:30 -06:00 belongs to 2025-12 ($148.48), keeping 2026-01 at $69.60
        var dec2025 = monthly.Rows.Single(r => r.Year == 2025 && r.Month == 12);
        Assert.Equal(148.48m, dec2025.RevenueTotal);
        Assert.Equal(70.00m, dec2025.CostOfGoodsSold);
        Assert.Equal(20.48m, dec2025.TaxTotal);
        Assert.Equal(4000.00m, dec2025.ExpensesTotal);
        Assert.Equal(-3942.00m, dec2025.NetProfit);

        var jan2026 = monthly.Rows.Single(r => r.Year == 2026 && r.Month == 1);
        Assert.Equal(69.60m, jan2026.RevenueTotal);
        Assert.Equal(30.00m, jan2026.CostOfGoodsSold);
        Assert.Equal(-3970.00m, jan2026.NetProfit);

        // Expense-only months (Apr..Oct 2026) appear with $0 revenue and -$4,000 net profit
        for (var month = 4; month <= 10; month++)
        {
            var expOnly = monthly.Rows.Single(r => r.Year == 2026 && r.Month == month);
            Assert.Equal(0m, expOnly.RevenueTotal);
            Assert.Equal(4000.00m, expOnly.ExpensesTotal);
            Assert.Equal(-4000.00m, expOnly.NetProfit);
        }

        Assert.Equal(14, monthly.Summary.MonthsCount);
        Assert.Equal(monthly.Rows.Sum(r => r.RevenueTotal), monthly.Summary.RevenueTotal);
        Assert.Equal(monthly.Rows.Sum(r => r.CostOfGoodsSold), monthly.Summary.CostOfGoodsSold);
        Assert.Equal(monthly.Rows.Sum(r => r.ExpensesTotal), monthly.Summary.ExpensesTotal);
        Assert.Equal(monthly.Rows.Sum(r => r.TaxTotal), monthly.Summary.TaxTotal);
        Assert.Equal(monthly.Rows.Sum(r => r.NetProfit), monthly.Summary.NetProfit);
        Assert.Equal(monthly.Rows.Sum(r => r.ItemsWithoutCostCount), monthly.Summary.ItemsWithoutCostCount);
    }

    [Fact]
    public async Task CrossMonthReturnAndCancellation_AdjustsOriginalSaleMonthAndKeepsDashboardAndReportIdentical()
    {
        var completeSale = _services.GetRequiredService<CompleteSaleHandler>();
        var cancelSale = _services.GetRequiredService<CancelSaleHandler>();
        var returnSaleItem = _services.GetRequiredService<ReturnSaleItemHandler>();
        var getSaleDetail = _services.GetRequiredService<GetSaleDetailHandler>();
        var getSalesReport = _services.GetRequiredService<GetSalesReportHandler>();
        var getMonthlyProfit = _services.GetRequiredService<GetMonthlyProfitHandler>();
        var dashboard = _services.GetRequiredService<GetDashboardSummaryHandler>();

        _clock.SetLocal(Local(2026, 1, 1, 9, 0));
        var prodId = await CreateProductAsync("Aceite 1L", stock: 20m, purchasePrice: 30m, salePrice: 50m);

        // Jan 31, 2026: sell 4 ($200 total, $80 profit)
        _clock.SetLocal(Local(2026, 1, 31, 18, 0));
        var janSale = await completeSale.HandleAsync(new CompleteSaleRequest([new(prodId, 4m)], 200m, 0m, 0m));
        Assert.True(janSale.IsSuccess);

        // Feb 2, 2026: sell 1 ($50 total, $20 profit) AND return 1 from Jan's sale
        _clock.SetLocal(Local(2026, 2, 2, 11, 0));
        Assert.True((await completeSale.HandleAsync(new CompleteSaleRequest([new(prodId, 1m)], 50m, 0m, 0m))).IsSuccess);

        var janDetail = await getSaleDetail.HandleAsync(janSale.Value.SaleId);
        Assert.NotNull(janDetail);
        Assert.True((await returnSaleItem.HandleAsync(janSale.Value.SaleId, janDetail!.Items[0].Id, 1m)).IsSuccess);

        // Feb Dashboard: must remain strictly $50 sales / $20 profit (unaffected by Jan's return)
        var febDashAfterReturn = await dashboard.HandleAsync(DashboardPeriod.ThisMonth);
        Assert.Equal(50m, febDashAfterReturn.SalesTotal);
        Assert.Equal(20m, febDashAfterReturn.GrossProfitTotal);

        // Jan 31 Dashboard & Report: must reflect net $150 sales / $60 profit identically
        _clock.SetLocal(Local(2026, 1, 31, 22, 0));
        var janDashAfterReturn = await dashboard.HandleAsync(DashboardPeriod.ThisMonth);
        var janReportAfterReturn = await getSalesReport.HandleAsync(new SalesReportFilter(
            FromUtc: Local(2026, 1, 1, 0, 0).ToUniversalTime(),
            ToUtc: Local(2026, 2, 1, 0, 0).AddTicks(-1).ToUniversalTime()));
        Assert.Equal(150m, janDashAfterReturn.SalesTotal);
        Assert.Equal(60m, janDashAfterReturn.GrossProfitTotal);
        Assert.Equal(janReportAfterReturn.Summary.TotalSold, janDashAfterReturn.SalesTotal);
        Assert.Equal(janReportAfterReturn.Summary.TotalProfit, janDashAfterReturn.GrossProfitTotal);

        var monthlyAfterReturn = await getMonthlyProfit.HandleAsync();
        Assert.Equal(2, monthlyAfterReturn.Rows.Count);
        Assert.Equal(50m, monthlyAfterReturn.Rows[0].RevenueTotal);
        Assert.Equal(30m, monthlyAfterReturn.Rows[0].CostOfGoodsSold);
        Assert.Equal(20m, monthlyAfterReturn.Rows[0].NetProfit);
        Assert.Equal(150m, monthlyAfterReturn.Rows[1].RevenueTotal);
        Assert.Equal(90m, monthlyAfterReturn.Rows[1].CostOfGoodsSold);
        Assert.Equal(60m, monthlyAfterReturn.Rows[1].NetProfit);

        // Cancel remaining Jan sale on Feb 2: Jan drops to $0 while Feb remains $50
        _clock.SetLocal(Local(2026, 2, 2, 15, 0));
        Assert.True((await cancelSale.CancelTicketAsync(janSale.Value.SaleId)).IsSuccess);

        var febDashAfterCancel = await dashboard.HandleAsync(DashboardPeriod.ThisMonth);
        Assert.Equal(50m, febDashAfterCancel.SalesTotal);
        Assert.Equal(20m, febDashAfterCancel.GrossProfitTotal);

        _clock.SetLocal(Local(2026, 1, 31, 22, 0));
        var janDashAfterCancel = await dashboard.HandleAsync(DashboardPeriod.ThisMonth);
        Assert.Equal(0m, janDashAfterCancel.SalesTotal);
        Assert.Equal(0m, janDashAfterCancel.GrossProfitTotal);

        var monthlyAfterCancel = await getMonthlyProfit.HandleAsync();
        var onlyFeb = Assert.Single(monthlyAfterCancel.Rows);
        Assert.Equal("2026-02", onlyFeb.YearMonthLabel);
        Assert.Equal(50m, onlyFeb.RevenueTotal);
        Assert.Equal(30m, onlyFeb.CostOfGoodsSold);
        Assert.Equal(20m, onlyFeb.NetProfit);
    }

    [Fact]
    public async Task LocalMidnightUtcBoundary_SaleAt2330UtcMinus6_CountsInLocalDayNotNextUtcDay()
    {
        var completeSale = _services.GetRequiredService<CompleteSaleHandler>();
        var dashboard = _services.GetRequiredService<GetDashboardSummaryHandler>();

        _clock.SetLocal(Local(2026, 12, 8, 20, 0));
        var prodId = await CreateProductAsync("Pan dulce", stock: 10m, purchasePrice: 8m, salePrice: 15m);

        // Dec 8 23:30 -06:00 == Dec 9 05:30Z
        _clock.SetLocal(Local(2026, 12, 8, 23, 30));
        Assert.True((await completeSale.HandleAsync(new CompleteSaleRequest([new(prodId, 2m)], 30m, 0m, 0m))).IsSuccess);

        // At 23:45 local Dec 8: belongs to Today and bucket 23h
        _clock.SetLocal(Local(2026, 12, 8, 23, 45));
        var dec8Today = await dashboard.HandleAsync(DashboardPeriod.Today);
        Assert.Equal(30m, dec8Today.SalesTotal);
        Assert.Equal(30m, dec8Today.CashFlowSeries.Single(p => p.Label == "23h").SalesTotal);

        // At 08:00 local Dec 9: Today must be $0, PreviousPeriodSalesTotal must be $30
        _clock.SetLocal(Local(2026, 12, 9, 8, 0));
        var dec9Today = await dashboard.HandleAsync(DashboardPeriod.Today);
        Assert.Equal(0m, dec9Today.SalesTotal);
        Assert.Equal(30m, dec9Today.PreviousPeriodSalesTotal);
    }

    [Fact]
    public async Task ZeroCostAndNullCostItems_ExcludedFromGrossMarginAndCountedConsistentlyAfterPartialReturn()
    {
        var completeSale = _services.GetRequiredService<CompleteSaleHandler>();
        var cancelSale = _services.GetRequiredService<CancelSaleHandler>();
        var returnSaleItem = _services.GetRequiredService<ReturnSaleItemHandler>();
        var getSaleDetail = _services.GetRequiredService<GetSaleDetailHandler>();
        var getSalesReport = _services.GetRequiredService<GetSalesReportHandler>();
        var getMonthlyProfit = _services.GetRequiredService<GetMonthlyProfitHandler>();
        var dashboard = _services.GetRequiredService<GetDashboardSummaryHandler>();

        _clock.SetLocal(Local(2026, 12, 8, 9, 0));
        var pricedId = await CreateProductAsync("Galletas", stock: 10m, purchasePrice: 12m, salePrice: 20m);
        var zeroCostId = await CreateProductAsync("Muestra costo cero", stock: 10m, purchasePrice: 0m, salePrice: 10m);
        var nullCostId = await CreateProductAsync("Bolsa sin costo", stock: 10m, purchasePrice: null, salePrice: 5m);

        // Sell 2*priced ($40, cost $24, profit $16) + 1*zero ($10, profit null) + 1*null ($5, profit null) => Total $55
        var saleRes = await completeSale.HandleAsync(new CompleteSaleRequest(
            [new(pricedId, 2m), new(zeroCostId, 1m), new(nullCostId, 1m)],
            55m, 0m, 0m));
        Assert.True(saleRes.IsSuccess);

        var dashBefore = await dashboard.HandleAsync(DashboardPeriod.Today);
        var reportBefore = await getSalesReport.HandleAsync(new SalesReportFilter());
        Assert.Equal(55m, dashBefore.SalesTotal);
        Assert.Equal(16m, dashBefore.GrossProfitTotal);
        Assert.Equal(40.0m, dashBefore.GrossMarginPercent); // $16 / $40 = 40.0%
        Assert.Equal(2, dashBefore.ItemsWithoutCostCount);
        Assert.Equal(reportBefore.Summary.TotalProfit, dashBefore.GrossProfitTotal);
        Assert.Equal(reportBefore.Summary.ItemsWithoutCostCount, dashBefore.ItemsWithoutCostCount);

        var monthlyBefore = Assert.Single((await getMonthlyProfit.HandleAsync()).Rows);
        Assert.Equal(55m, monthlyBefore.RevenueTotal);
        Assert.Equal(24m, monthlyBefore.CostOfGoodsSold);
        Assert.Equal(16m, monthlyBefore.RegisteredGrossProfit);
        Assert.Equal(16m, monthlyBefore.NetProfit);
        Assert.Equal(2, monthlyBefore.ItemsWithoutCostCount);

        // Return the zero-cost item completely and 1 unit of priced item => 1*priced ($20, profit $8) + 1*null ($5)
        var detail = await getSaleDetail.HandleAsync(saleRes.Value.SaleId);
        Assert.NotNull(detail);
        var pricedLine = detail!.Items.Single(i => i.ProductName == "Galletas");
        var zeroLine = detail.Items.Single(i => i.ProductName == "Muestra costo cero");

        Assert.True((await returnSaleItem.HandleAsync(saleRes.Value.SaleId, zeroLine.Id, 1m)).IsSuccess);
        Assert.True((await returnSaleItem.HandleAsync(saleRes.Value.SaleId, pricedLine.Id, 1m)).IsSuccess);

        var dashAfter = await dashboard.HandleAsync(DashboardPeriod.Today);
        var reportAfter = await getSalesReport.HandleAsync(new SalesReportFilter());
        Assert.Equal(25m, dashAfter.SalesTotal);
        Assert.Equal(8m, dashAfter.GrossProfitTotal);
        Assert.Equal(40.0m, dashAfter.GrossMarginPercent); // $8 / $20 = 40.0%
        Assert.Equal(1, dashAfter.ItemsWithoutCostCount);
        Assert.Equal(reportAfter.Summary.TotalSold, dashAfter.SalesTotal);
        Assert.Equal(reportAfter.Summary.TotalProfit, dashAfter.GrossProfitTotal);
        Assert.Equal(reportAfter.Summary.ItemsWithoutCostCount, dashAfter.ItemsWithoutCostCount);

        var monthlyAfter = Assert.Single((await getMonthlyProfit.HandleAsync()).Rows);
        Assert.Equal(25m, monthlyAfter.RevenueTotal);
        Assert.Equal(12m, monthlyAfter.CostOfGoodsSold);
        Assert.Equal(8m, monthlyAfter.RegisteredGrossProfit);
        Assert.Equal(8m, monthlyAfter.NetProfit);
        Assert.Equal(1, monthlyAfter.ItemsWithoutCostCount);
    }

    [Fact]
    public async Task FullStoreMonth_SupplierPurchaseSalesAndOperatingExpenses_ReconcilesAllFourFinancialViewsToTheCent()
    {
        var saveSupplier = _services.GetRequiredService<SaveSupplierHandler>();
        var savePurchase = _services.GetRequiredService<SavePurchaseHandler>();
        var getPurchases = _services.GetRequiredService<GetPurchasesHandler>();
        var completeSale = _services.GetRequiredService<CompleteSaleHandler>();
        var returnSaleItem = _services.GetRequiredService<ReturnSaleItemHandler>();
        var getSaleDetail = _services.GetRequiredService<GetSaleDetailHandler>();
        var getExpenseCategories = _services.GetRequiredService<GetExpenseCategoriesHandler>();
        var saveExpense = _services.GetRequiredService<SaveExpenseHandler>();
        var getExpenses = _services.GetRequiredService<GetExpensesHandler>();
        var getSalesReport = _services.GetRequiredService<GetSalesReportHandler>();
        var getMonthlyProfit = _services.GetRequiredService<GetMonthlyProfitHandler>();
        var getMonthlyExpenseDetails = _services.GetRequiredService<GetMonthlyExpenseDetailsHandler>();
        var dashboard = _services.GetRequiredService<GetDashboardSummaryHandler>();

        _clock.SetLocal(Local(2026, 12, 1, 9, 0));

        // 1. Registered supplier & catalog products (with purchase & sale prices)
        var supplierRes = await saveSupplier.CreateAsync(new SaveSupplierRequest(
            Name: "Distribuidora Sabritas",
            ContactName: "Carlos Ruiz",
            Phone: "5512345678",
            Email: null,
            Notes: "Entrega semanal"));
        Assert.True(supplierRes.IsSuccess);

        var papasId = await CreateProductAsync("Papas 45g", stock: 10m, purchasePrice: 12.00m, salePrice: 20.00m);
        var refrescoId = await CreateProductAsync("Refresco 600ml", stock: 0m, purchasePrice: null, salePrice: 22.00m, taxRate: 16m);

        // 2. Dec 2: Completed supplier purchase ($760.00) -> updates stock & weighted-average cost without entering Gastos
        // Papas: ((10 * $12) + (30 * $16)) / 40 = $15.00, stock = 40
        // Refresco: initial $14.00, stock = 20
        _clock.SetLocal(Local(2026, 12, 2, 11, 0));
        var purchaseRes = await savePurchase.HandleAsync(new SavePurchaseRequest(
            PurchaseId: null,
            SupplierId: supplierRes.Value,
            Notes: "Factura S-104",
            AveragePurchasePrice: true,
            CompleteNow: true,
            Items:
            [
                new SavePurchaseItemRequest(papasId, 30m, 0m, false, 16.00m, 20.00m),
                new SavePurchaseItemRequest(refrescoId, 20m, 0m, false, 14.00m, 22.00m),
            ]));
        Assert.True(purchaseRes.IsSuccess);
        Assert.Equal(760.00m, purchaseRes.Value.Total);

        // 3. Operating expenses (Internet, Luz, Escaleras, Bolsas) = $2,089.50
        var categories = await getExpenseCategories.HandleAsync();
        var serviciosCat = categories.Single(c => c.Name == "Servicios").Id;
        var mantCat = categories.Single(c => c.Name == "Mantenimiento").Id;
        var insumosCat = categories.Single(c => c.Name == "Insumos y bolsas").Id;

        Assert.True((await saveExpense.HandleAsync(new SaveExpenseRequest(
            null, "Servicio de internet", serviciosCat, 499.00m, new DateOnly(2026, 12, 3), ExpenseFrequency.FixedMonthly, "Telmex"))).IsSuccess);
        Assert.True((await saveExpense.HandleAsync(new SaveExpenseRequest(
            null, "Pago de luz CFE", serviciosCat, 620.50m, new DateOnly(2026, 12, 5), ExpenseFrequency.VariableMonthly, null))).IsSuccess);
        Assert.True((await saveExpense.HandleAsync(new SaveExpenseRequest(
            null, "Compra de escaleras para tienda", mantCat, 850.00m, new DateOnly(2026, 12, 6), ExpenseFrequency.OneTime, "Ferretería"))).IsSuccess);
        Assert.True((await saveExpense.HandleAsync(new SaveExpenseRequest(
            null, "Bolsas de empaque", insumosCat, 120.00m, new DateOnly(2026, 12, 8), ExpenseFrequency.OneTime, null))).IsSuccess);

        // 4. Dec 4: Earlier-month ticket (#1): 3*Papas ($60, cost $45, profit $15) + 1*Refresco (sub $22, IVA $3.52, total $25.52, cost $14, profit $8)
        // Total = $85.52, Sub = $82.00, IVA = $3.52, Cost = $59.00, Profit = $23.00
        _clock.SetLocal(Local(2026, 12, 4, 15, 0));
        Assert.True((await completeSale.HandleAsync(new CompleteSaleRequest(
            [new(papasId, 3m), new(refrescoId, 1m)],
            CashAmount: 100m,
            CardAmount: 0m,
            TransferAmount: 0m))).IsSuccess);

        // 5. Dec 10 ("Hoy"): Two tickets + partial return (reproduces Today vs Month difference cleanly)
        // Ticket #2 (11:00): 4*Papas w/ 10% line discount ($80 - $8 = $72 sub, cost $60, profit $12) + 2*Refresco ($44 sub, IVA $7.04, total $51.04, cost $28, profit $16)
        // => Sub $116.00, IVA $7.04, Total $123.04, Cost $88.00, Profit $28.00
        _clock.SetLocal(Local(2026, 12, 10, 11, 0));
        Assert.True((await completeSale.HandleAsync(new CompleteSaleRequest(
            [new(papasId, 4m, DiscountPercent: 10m), new(refrescoId, 2m)],
            CashAmount: 150m,
            CardAmount: 0m,
            TransferAmount: 0m))).IsSuccess);

        // Ticket #3 (13:00, Card): 2*Papas ($40) -> partial return 1*Papas => net 1*Papas ($20, cost $15, profit $5)
        _clock.SetLocal(Local(2026, 12, 10, 13, 0));
        var sale3Res = await completeSale.HandleAsync(new CompleteSaleRequest(
            [new(papasId, 2m)],
            CashAmount: 0m,
            CardAmount: 40m,
            TransferAmount: 0m));
        Assert.True(sale3Res.IsSuccess);
        var sale3Detail = await getSaleDetail.HandleAsync(sale3Res.Value.SaleId);
        Assert.NotNull(sale3Detail);
        Assert.True((await returnSaleItem.HandleAsync(sale3Res.Value.SaleId, sale3Detail!.Items[0].Id, 1m)).IsSuccess);

        // 6. Reconcile Today vs ThisMonth across Dashboard, SalesReport, Expenses, Purchases & MonthlyProfit at Dec 10 18:00
        _clock.SetLocal(Local(2026, 12, 10, 18, 0));

        var dashToday = await dashboard.HandleAsync(DashboardPeriod.Today);
        var reportToday = await getSalesReport.HandleAsync(new SalesReportFilter(
            FromUtc: Local(2026, 12, 10, 0, 0).ToUniversalTime(),
            ToUtc: Local(2026, 12, 11, 0, 0).AddTicks(-1).ToUniversalTime()));

        Assert.Equal(2, dashToday.SalesTicketsCount);
        Assert.Equal(143.04m, dashToday.SalesTotal);
        Assert.Equal(33.00m, dashToday.GrossProfitTotal);
        Assert.Equal(24.3m, dashToday.GrossMarginPercent); // 33 / (116 + 20) * 100
        Assert.Equal(reportToday.Summary.ActiveTicketsCount, dashToday.SalesTicketsCount);
        Assert.Equal(reportToday.Summary.TotalSold, dashToday.SalesTotal);
        Assert.Equal(reportToday.Summary.TotalProfit, dashToday.GrossProfitTotal);

        var dashMonth = await dashboard.HandleAsync(DashboardPeriod.ThisMonth);
        var reportMonth = await getSalesReport.HandleAsync(new SalesReportFilter(
            FromUtc: Local(2026, 12, 1, 0, 0).ToUniversalTime(),
            ToUtc: Local(2026, 12, 11, 0, 0).AddTicks(-1).ToUniversalTime()));
        var expMonth = await getExpenses.HandleAsync(new ExpensesFilter(
            FromDate: new DateOnly(2026, 12, 1),
            ToDate: new DateOnly(2026, 12, 31)));
        var completedPurchases = await getPurchases.GetCompletedAsync();
        var monthly = await getMonthlyProfit.HandleAsync();
        var decRow = Assert.Single(monthly.Rows);

        // Exact month expectations: Sales $228.56, Cost $162.00, Tax $10.56, GrossProfit $56.00 (25.7%), Expenses $2,089.50, NetProfit -$2,033.50
        Assert.Equal(3, dashMonth.SalesTicketsCount);
        Assert.Equal(228.56m, dashMonth.SalesTotal);
        Assert.Equal(56.00m, dashMonth.GrossProfitTotal);
        Assert.Equal(25.7m, dashMonth.GrossMarginPercent); // 56 / 218 * 100 = 25.688% -> 25.7%
        Assert.Equal(760.00m, dashMonth.PeriodPurchasesTotal);
        Assert.Equal(760.00m, Assert.Single(completedPurchases).Total);
        Assert.Equal(2089.50m, dashMonth.ExpensesTotal);
        Assert.Equal(4, dashMonth.ExpensesCount);

        Assert.Equal(dashMonth.SalesTicketsCount, reportMonth.Summary.ActiveTicketsCount);
        Assert.Equal(dashMonth.SalesTotal, reportMonth.Summary.TotalSold);
        Assert.Equal(dashMonth.GrossProfitTotal, reportMonth.Summary.TotalProfit);
        Assert.Equal(10.56m, reportMonth.Summary.TaxTotal);

        Assert.Equal(dashMonth.ExpensesTotal, expMonth.TotalAmount);
        Assert.Equal(dashMonth.ExpensesCount, expMonth.Count);

        // Monthly Profit row matches Dashboard, SalesReport & Expenses identically
        Assert.Equal("2026-12", decRow.YearMonthLabel);
        Assert.Equal(228.56m, decRow.RevenueTotal);
        Assert.Equal(162.00m, decRow.CostOfGoodsSold);
        Assert.Equal(10.56m, decRow.TaxTotal);
        Assert.Equal(56.00m, decRow.RegisteredGrossProfit);
        Assert.Equal(2089.50m, decRow.ExpensesTotal);
        Assert.Equal(4, decRow.ExpensesCount);
        Assert.Equal(-2033.50m, decRow.NetProfit);
        Assert.Equal(0, decRow.ItemsWithoutCostCount);
        Assert.Equal(
            decRow.NetProfit,
            SalePricingCalculator.RoundCurrency(decRow.RevenueTotal - decRow.CostOfGoodsSold - decRow.TaxTotal - decRow.ExpensesTotal));

        // Expense breakdown eye modal for Dec 2026
        var details = await getMonthlyExpenseDetails.HandleAsync(2026, 12);
        Assert.Equal(4, details.Count);
        Assert.Equal(decRow.ExpensesTotal, details.Sum(d => d.Amount));
        Assert.Contains(details, d => d.Concept == "Servicio de internet" && d.CategoryName == "Servicios" && d.Amount == 499.00m);
        Assert.Contains(details, d => d.Concept == "Pago de luz CFE" && d.CategoryName == "Servicios" && d.Amount == 620.50m);
        Assert.Contains(details, d => d.Concept == "Compra de escaleras para tienda" && d.CategoryName == "Mantenimiento" && d.Amount == 850.00m);
        Assert.Contains(details, d => d.Concept == "Bolsas de empaque" && d.CategoryName == "Insumos y bolsas" && d.Amount == 120.00m);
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
