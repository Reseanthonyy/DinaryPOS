using DinaryPOS.Application;
using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Application.Features.Inventory.GetProducts;
using DinaryPOS.Application.Features.Inventory.SaveProduct;
using DinaryPOS.Application.Features.Inventory.SetProductActive;
using DinaryPOS.Application.Features.Reports.CancelSale;
using DinaryPOS.Application.Features.Reports.GetSaleDetail;
using DinaryPOS.Application.Features.Reports.GetSalesReport;
using DinaryPOS.Application.Features.Reports.ReturnSaleItem;
using DinaryPOS.Application.Features.Sales.CompleteSale;
using DinaryPOS.Application.Features.Sales.GetPosCatalog;
using DinaryPOS.Application.Features.Sales.PosCustomers;
using DinaryPOS.Domain.Sales;
using DinaryPOS.Infrastructure;
using DinaryPOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace DinaryPOS.Infrastructure.Tests;

public sealed class SalesFinancialAndReportTests : IAsyncLifetime
{
    private readonly string _tempDir;
    private readonly ManualTimeProvider _clock;
    private readonly ServiceProvider _services;

    public SalesFinancialAndReportTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"dinarypos-finance-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        var dbPath = Path.Combine(_tempDir, "test.db");

        _clock = new ManualTimeProvider(new DateTimeOffset(2026, 12, 5, 18, 0, 0, TimeSpan.Zero));

        var collection = new ServiceCollection();
        collection
            .AddApplication()
            .AddInfrastructure(
                sqliteConnectionString: $"Data Source={dbPath}",
                dataDirectory: _tempDir);

        // Replace system TimeProvider with deterministic clock for exact date-boundary testing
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

    private async Task<Guid> CreateProductAsync(
        string name,
        decimal salePrice,
        decimal? purchasePrice,
        decimal stock = 20m,
        decimal? taxRate = null,
        string? barcode = null)
    {
        var saveProduct = _services.GetRequiredService<SaveProductHandler>();
        var res = await saveProduct.CreateAsync(new SaveProductRequest(
            Name: name,
            Description: null,
            LocationReference: null,
            Barcode: barcode,
            CurrentStock: stock,
            MinStock: null,
            MaxStock: null,
            UnitOfMeasureId: Guid.Empty,
            CategoryId: null,
            SupplierId: null,
            PurchasePrice: purchasePrice,
            SalePrice: salePrice,
            WholesaleMinQuantity: null,
            WholesalePrice: null,
            TaxRate: taxRate,
            SourceImageFilePath: null,
            RemoveExistingImage: false,
            SalesGroupIds: []));

        Assert.True(res.IsSuccess, res.IsFailure ? res.Error.Message : string.Empty);
        return res.Value;
    }

    [Fact]
    public async Task HistoricalSnapshot_AfterProductPriceEditAndSoftDelete_ShouldNeverAlterPastSalesAndBlockNewSales()
    {
        var saveProduct = _services.GetRequiredService<SaveProductHandler>();
        var setActive = _services.GetRequiredService<SetProductActiveHandler>();
        var getProducts = _services.GetRequiredService<GetProductsHandler>();
        var posCatalog = _services.GetRequiredService<GetPosCatalogHandler>();
        var completeSale = _services.GetRequiredService<CompleteSaleHandler>();
        var reportHandler = _services.GetRequiredService<GetSalesReportHandler>();
        var getSaleDetail = _services.GetRequiredService<GetSaleDetailHandler>();

        var productId = await CreateProductAsync("Coca 600ml", salePrice: 20m, purchasePrice: 10m, stock: 15m, barcode: "750111222");

        // Sell 2 units at $20 (cost $10) => Total $40, Profit $20
        var saleRes = await completeSale.HandleAsync(new CompleteSaleRequest(
            Items: [new CompleteSaleItemRequest(productId, 2m)],
            CashAmount: 50m,
            CardAmount: 0m,
            TransferAmount: 0m));
        Assert.True(saleRes.IsSuccess);

        // Next day: raise prices drastically and then soft-delete the product
        _clock.SetUtcNow(_clock.GetUtcNow().AddDays(1));
        var editRes = await saveProduct.UpdateAsync(productId, new SaveProductRequest(
            Name: "Coca 600ml RENOMBRADA",
            Description: null,
            LocationReference: null,
            Barcode: "750111222",
            CurrentStock: 13m,
            MinStock: null,
            MaxStock: null,
            UnitOfMeasureId: Guid.Empty,
            CategoryId: null,
            SupplierId: null,
            PurchasePrice: 18m,
            SalePrice: 35m,
            WholesaleMinQuantity: null,
            WholesalePrice: null,
            TaxRate: 16m,
            SourceImageFilePath: null,
            RemoveExistingImage: false,
            SalesGroupIds: []));
        Assert.True(editRes.IsSuccess);
        Assert.True((await setActive.HandleAsync(productId, false)).IsSuccess);

        // Soft-deleted product is hidden from Productos, POS search, barcode lookup, and new sales
        Assert.Empty(await getProducts.HandleAsync(new ProductFilter(Status: ProductStatusFilter.ActiveOnly)));
        Assert.Empty(await posCatalog.SearchAsync("Coca"));
        Assert.Null(await posCatalog.FindByBarcodeAsync("750111222"));

        var blockedSale = await completeSale.HandleAsync(new CompleteSaleRequest(
            Items: [new CompleteSaleItemRequest(productId, 1m)],
            CashAmount: 50m,
            CardAmount: 0m,
            TransferAmount: 0m));
        Assert.True(blockedSale.IsFailure);
        Assert.Equal("Sale.InactiveProduct", blockedSale.Error.Code);

        // Past ticket & financial report MUST preserve exact original snapshot
        var report = await reportHandler.HandleAsync(new SalesReportFilter());
        Assert.Equal(40m, report.Summary.TotalSold);
        Assert.Equal(20m, report.Summary.TotalProfit);

        var detail = await getSaleDetail.HandleAsync(saleRes.Value.SaleId);
        Assert.NotNull(detail);
        Assert.Equal("Coca 600ml", detail.Items[0].ProductName);
        Assert.Equal(20m, detail.Items[0].UnitPrice);
        Assert.Equal(20m, detail.TotalProfit);
    }

    [Fact]
    public async Task ReturnSoftDeletedProduct_FromPastTicket_ShouldSucceedRestoreStockAndKeepProductInactive()
    {
        var setActive = _services.GetRequiredService<SetProductActiveHandler>();
        var completeSale = _services.GetRequiredService<CompleteSaleHandler>();
        var getSaleDetail = _services.GetRequiredService<GetSaleDetailHandler>();
        var returnSaleItem = _services.GetRequiredService<ReturnSaleItemHandler>();
        var dbFactory = _services.GetRequiredService<IDbContextFactory<DinaryPosDbContext>>();

        var productId = await CreateProductAsync("Galleta Descontinuada", salePrice: 15m, purchasePrice: 9m, stock: 10m);

        var saleRes = await completeSale.HandleAsync(new CompleteSaleRequest(
            Items: [new CompleteSaleItemRequest(productId, 3m)],
            CashAmount: 50m,
            CardAmount: 0m,
            TransferAmount: 0m));
        Assert.True(saleRes.IsSuccess); // stock 10 -> 7, Total $45, Profit $18

        // Soft-delete product after sale
        Assert.True((await setActive.HandleAsync(productId, false)).IsSuccess);

        var detailBefore = await getSaleDetail.HandleAsync(saleRes.Value.SaleId);
        var lineId = detailBefore!.Items[0].Id;

        // Return 1 of 3 units on the soft-deleted product
        var returnRes = await returnSaleItem.HandleAsync(saleRes.Value.SaleId, lineId, quantityToReturn: 1m);
        Assert.True(returnRes.IsSuccess);
        Assert.False(returnRes.Value);

        // Verify ticket recalculated ($30 total, $12 profit, $15 refunded)
        var detailAfter = await getSaleDetail.HandleAsync(saleRes.Value.SaleId);
        Assert.NotNull(detailAfter);
        Assert.Equal(30m, detailAfter.Total);
        Assert.Equal(12m, detailAfter.TotalProfit);
        Assert.Equal(15m, detailAfter.RefundedAmount);
        Assert.Equal(1m, detailAfter.Items[0].ReturnedQuantity);

        // Verify stock restored 7 -> 8 AND product remains IsActive == false (still hidden!)
        await using var db = await dbFactory.CreateDbContextAsync();
        var product = await db.Products.SingleAsync(p => p.Id == productId);
        Assert.Equal(8m, product.CurrentStock);
        Assert.False(product.IsActive);
    }

    [Fact]
    public async Task SalesReportSummary_WithLossSaleUncostedItemTaxAndCancelledTicket_ShouldComputeRealNetProfit()
    {
        var completeSale = _services.GetRequiredService<CompleteSaleHandler>();
        var cancelSale = _services.GetRequiredService<CancelSaleHandler>();
        var reportHandler = _services.GetRequiredService<GetSalesReportHandler>();

        var pNormal = await CreateProductAsync("Café", salePrice: 35m, purchasePrice: 10m);
        var pClearance = await CreateProductAsync("Remate", salePrice: 15m, purchasePrice: 20m); // -$5 loss per unit
        var pUncostedTaxed = await CreateProductAsync("Artículo IVA sin costo", salePrice: 50m, purchasePrice: null, taxRate: 16m);
        var pCancelled = await CreateProductAsync("Cancelado", salePrice: 200m, purchasePrice: 100m);

        // Sale 1: 2 * $35 = $70, Profit = +$50
        Assert.True((await completeSale.HandleAsync(new CompleteSaleRequest([new(pNormal, 2m)], 70m, 0m, 0m))).IsSuccess);

        // Sale 2: 1 * $15 (cost $20) = $15, Profit = -$5 (loss)
        Assert.True((await completeSale.HandleAsync(new CompleteSaleRequest([new(pClearance, 1m)], 15m, 0m, 0m))).IsSuccess);

        // Sale 3: 1 * $50 + 16% IVA ($8) = $58, Profit = null (1 item without cost)
        Assert.True((await completeSale.HandleAsync(new CompleteSaleRequest([new(pUncostedTaxed, 1m)], 60m, 0m, 0m))).IsSuccess);

        // Sale 4: $200, Profit $100 -> Cancelled!
        var s4 = await completeSale.HandleAsync(new CompleteSaleRequest([new(pCancelled, 1m)], 200m, 0m, 0m));
        Assert.True(s4.IsSuccess);
        Assert.True((await cancelSale.CancelTicketAsync(s4.Value.SaleId)).IsSuccess);

        var report = await reportHandler.HandleAsync(new SalesReportFilter());

        // All 4 rows remain visible for audit, but summary excludes cancelled ticket and nets the -$5 loss
        Assert.Equal(4, report.Rows.Count);
        Assert.Equal(3, report.Summary.ActiveTicketsCount);
        Assert.Equal(1, report.Summary.CancelledTicketsCount);
        Assert.Equal(143.00m, report.Summary.TotalSold); // 70 + 15 + 58
        Assert.Equal(8.00m, report.Summary.TaxTotal);
        Assert.Equal(45.00m, report.Summary.TotalProfit); // +50 - 5
        Assert.Equal(1, report.Summary.ItemsWithoutCostCount);
    }

    [Fact]
    public async Task SalesReport_DateFiltersAndLocalMidnightCrossingUtc_ShouldFilterAccuratelyInSqlite()
    {
        var completeSale = _services.GetRequiredService<CompleteSaleHandler>();
        var reportHandler = _services.GetRequiredService<GetSalesReportHandler>();
        var getSaleDetail = _services.GetRequiredService<GetSaleDetailHandler>();
        var prodId = await CreateProductAsync("Producto Fecha", salePrice: 10m, purchasePrice: 5m, stock: 50m);

        var mexicoOffset = TimeSpan.FromHours(-6);

        // Sale A: Nov 28 23:00 local (outside 7-day window for Dec 5)
        _clock.SetUtcNow(new DateTimeOffset(2026, 11, 28, 23, 0, 0, mexicoOffset).ToUniversalTime());
        var sA = (await completeSale.HandleAsync(new CompleteSaleRequest([new(prodId, 1m)], 10m, 0m, 0m))).Value;

        // Sale B: Nov 29 00:05 local (first day of 7-day window Nov 29..Dec 5)
        _clock.SetUtcNow(new DateTimeOffset(2026, 11, 29, 0, 5, 0, mexicoOffset).ToUniversalTime());
        var sB = (await completeSale.HandleAsync(new CompleteSaleRequest([new(prodId, 1m)], 10m, 0m, 0m))).Value;

        // Sale C: Dec 1 10:00 local (first day of current month)
        _clock.SetUtcNow(new DateTimeOffset(2026, 12, 1, 10, 0, 0, mexicoOffset).ToUniversalTime());
        var sC = (await completeSale.HandleAsync(new CompleteSaleRequest([new(prodId, 1m)], 10m, 0m, 0m))).Value;

        // Sale D: Dec 5 00:01 local (start of "Hoy")
        _clock.SetUtcNow(new DateTimeOffset(2026, 12, 5, 0, 1, 0, mexicoOffset).ToUniversalTime());
        var sD = (await completeSale.HandleAsync(new CompleteSaleRequest([new(prodId, 1m)], 10m, 0m, 0m))).Value;

        // Sale E: Dec 5 23:59:30 local -> Dec 6 05:59:30 UTC! Must still belong to Dec 5 ("Hoy")
        _clock.SetUtcNow(new DateTimeOffset(2026, 12, 5, 23, 59, 30, mexicoOffset).ToUniversalTime());
        var sE = (await completeSale.HandleAsync(new CompleteSaleRequest([new(prodId, 1m)], 10m, 0m, 0m))).Value;

        // 1) "Hoy" (Dec 5 local 00:00 -> 23:59:59.9999999)
        var todayStart = new DateTimeOffset(2026, 12, 5, 0, 0, 0, mexicoOffset).ToUniversalTime();
        var todayEnd = new DateTimeOffset(2026, 12, 5, 0, 0, 0, mexicoOffset).AddDays(1).AddTicks(-1).ToUniversalTime();
        var todayReport = await reportHandler.HandleAsync(new SalesReportFilter(FromUtc: todayStart, ToUtc: todayEnd));
        Assert.Equal([sD.SaleId, sE.SaleId], todayReport.Rows.Select(r => r.Id).ToArray());
        Assert.Equal(20m, todayReport.Summary.TotalSold);

        // 2) "7 días" (Nov 29 local 00:00 -> open)
        var weekStart = new DateTimeOffset(2026, 11, 29, 0, 0, 0, mexicoOffset).ToUniversalTime();
        var weekReport = await reportHandler.HandleAsync(new SalesReportFilter(FromUtc: weekStart));
        Assert.Equal([sB.SaleId, sC.SaleId, sD.SaleId, sE.SaleId], weekReport.Rows.Select(r => r.Id).ToArray());
        Assert.Equal(40m, weekReport.Summary.TotalSold);

        // 3) "Este mes" (Dec 1 local 00:00 -> open)
        var monthStart = new DateTimeOffset(2026, 12, 1, 0, 0, 0, mexicoOffset).ToUniversalTime();
        var monthReport = await reportHandler.HandleAsync(new SalesReportFilter(FromUtc: monthStart));
        Assert.Equal([sC.SaleId, sD.SaleId, sE.SaleId], monthReport.Rows.Select(r => r.Id).ToArray());
        Assert.Equal(30m, monthReport.Summary.TotalSold);

        // 4) "Personalizada" (Nov 29 -> Dec 1 inclusive)
        var customEnd = new DateTimeOffset(2026, 12, 1, 0, 0, 0, mexicoOffset).AddDays(1).AddTicks(-1).ToUniversalTime();
        var customReport = await reportHandler.HandleAsync(new SalesReportFilter(FromUtc: weekStart, ToUtc: customEnd));
        Assert.Equal([sB.SaleId, sC.SaleId], customReport.Rows.Select(r => r.Id).ToArray());

        // 5) Inverted custom range (Dec 10 -> Dec 5) returns empty cleanly
        var invertedStart = new DateTimeOffset(2026, 12, 10, 0, 0, 0, mexicoOffset).ToUniversalTime();
        var invertedReport = await reportHandler.HandleAsync(new SalesReportFilter(FromUtc: invertedStart, ToUtc: todayEnd));
        Assert.Empty(invertedReport.Rows);
        Assert.Equal(0, invertedReport.Summary.ActiveTicketsCount);
        Assert.Equal(0m, invertedReport.Summary.TotalSold);
    }

    [Fact]
    public async Task SalesReport_SearchFilterAndFractionalTaxedReturn_ShouldReconcileSummaryAndStock()
    {
        var customers = _services.GetRequiredService<PosCustomersHandler>();
        var completeSale = _services.GetRequiredService<CompleteSaleHandler>();
        var getSaleDetail = _services.GetRequiredService<GetSaleDetailHandler>();
        var returnSaleItem = _services.GetRequiredService<ReturnSaleItemHandler>();
        var reportHandler = _services.GetRequiredService<GetSalesReportHandler>();
        var dbFactory = _services.GetRequiredService<IDbContextFactory<DinaryPosDbContext>>();

        var carlos = (await customers.CreateAsync(new QuickCreateCustomerRequest("Carlos", null, null))).Value;
        var ana = (await customers.CreateAsync(new QuickCreateCustomerRequest("Ana", null, null))).Value;
        var cheeseId = await CreateProductAsync("Queso Oaxaca", salePrice: 120m, purchasePrice: 80m, stock: 5m, taxRate: 16m);

        // Carlos buys 1.5 kg -> Subtotal $180, Tax $28.80, Total $208.80, Profit $60
        var sCarlos = (await completeSale.HandleAsync(new CompleteSaleRequest(
            Items: [new(cheeseId, 1.5m)],
            CashAmount: 250m,
            CardAmount: 0m,
            TransferAmount: 0m,
            CustomerId: carlos.Id))).Value;

        // Ana buys 0.5 kg -> Subtotal $60, Tax $9.60, Total $69.60, Profit $20
        Assert.True((await completeSale.HandleAsync(new CompleteSaleRequest(
            Items: [new(cheeseId, 0.5m)],
            CashAmount: 100m,
            CardAmount: 0m,
            TransferAmount: 0m,
            CustomerId: ana.Id))).IsSuccess);

        // Carlos returns 0.5 kg -> remaining 1.0 kg: Subtotal $120, Tax $19.20, Total $139.20, Profit $40, Refunded $69.60
        var detailBefore = await getSaleDetail.HandleAsync(sCarlos.SaleId);
        Assert.True((await returnSaleItem.HandleAsync(sCarlos.SaleId, detailBefore!.Items[0].Id, 0.5m)).IsSuccess);

        // Search filter "Carlos" must summarize ONLY Carlos's updated ticket
        var carlosReport = await reportHandler.HandleAsync(new SalesReportFilter(SearchText: "Carlos"));
        Assert.Single(carlosReport.Rows);
        Assert.Equal(1, carlosReport.Summary.ActiveTicketsCount);
        Assert.Equal(139.20m, carlosReport.Summary.TotalSold);
        Assert.Equal(19.20m, carlosReport.Summary.TaxTotal);
        Assert.Equal(40.00m, carlosReport.Summary.TotalProfit);

        // Stock check: 5.0 - 1.5 - 0.5 + 0.5 = 3.5 kg
        await using var db = await dbFactory.CreateDbContextAsync();
        var cheese = await db.Products.SingleAsync(p => p.Id == cheeseId);
        Assert.Equal(3.5m, cheese.CurrentStock);
    }

    [Fact]
    public async Task SalesReport_PaginationSqlSortingFullSummaryAndAccentInsensitiveSearch_ShouldQuerySqliteCleanly()
    {
        var customers = _services.GetRequiredService<PosCustomersHandler>();
        var completeSale = _services.GetRequiredService<CompleteSaleHandler>();
        var cancelSale = _services.GetRequiredService<CancelSaleHandler>();
        var reportHandler = _services.GetRequiredService<GetSalesReportHandler>();

        var jose = (await customers.CreateAsync(new QuickCreateCustomerRequest("José Álvarez", null, null))).Value;
        var pricedId = await CreateProductAsync("Refresco 600ml", salePrice: 20m, purchasePrice: 10m, stock: 50m);
        var uncostedId = await CreateProductAsync("Bolsa sin costo", salePrice: 15m, purchasePrice: null, stock: 50m);

        // Ticket 1: $20 (profit $10), José
        Assert.True((await completeSale.HandleAsync(new CompleteSaleRequest([new(pricedId, 1m)], 20m, 0m, 0m, CustomerId: jose.Id))).IsSuccess);
        // Ticket 2: $100 (profit $50), no customer
        Assert.True((await completeSale.HandleAsync(new CompleteSaleRequest([new(pricedId, 5m)], 100m, 0m, 0m))).IsSuccess);
        // Ticket 3: $40 (profit $20) -> Cancelled!
        var s3 = await completeSale.HandleAsync(new CompleteSaleRequest([new(pricedId, 2m)], 40m, 0m, 0m));
        Assert.True(s3.IsSuccess);
        Assert.True((await cancelSale.CancelTicketAsync(s3.Value.SaleId)).IsSuccess);
        // Ticket 4: $15 (no cost -> ItemsWithoutCostCount = 1), José
        Assert.True((await completeSale.HandleAsync(new CompleteSaleRequest([new(uncostedId, 1m)], 15m, 0m, 0m, CustomerId: jose.Id))).IsSuccess);

        // Page 1 sorted by total descending (size 2) -> #000002 ($100), #000003 ($40 cancelled); Summary spans ALL 4 tickets
        var page1 = await reportHandler.HandleAsync(
            new SalesReportFilter(),
            new PageRequest(1, 2, "total", SortDirection.Descending));

        Assert.Equal(4, page1.TotalCount);
        Assert.Equal(2, page1.Rows.Count);
        Assert.Equal(["#000002", "#000003"], page1.Rows.Select(r => r.FolioDisplay).ToArray());
        Assert.Equal(3, page1.Summary.ActiveTicketsCount);
        Assert.Equal(1, page1.Summary.CancelledTicketsCount);
        Assert.Equal(135.00m, page1.Summary.TotalSold); // 20 + 100 + 15
        Assert.Equal(60.00m, page1.Summary.TotalProfit); // 10 + 50
        Assert.Equal(1, page1.Summary.ItemsWithoutCostCount);

        // Page 2 sorted by customer ascending (José Álvarez x2, Público en general x2)
        var page2ByCustomer = await reportHandler.HandleAsync(
            new SalesReportFilter(),
            new PageRequest(2, 2, "customer", SortDirection.Ascending));
        Assert.Equal(2, page2ByCustomer.Rows.Count);
        Assert.All(page2ByCustomer.Rows, r => Assert.Null(r.CustomerName));

        // Accent-insensitive search across pages ("jose alvarez")
        var searchPage1 = await reportHandler.HandleAsync(
            new SalesReportFilter(SearchText: "jose alvarez"),
            new PageRequest(1, 1, "folio", SortDirection.Descending));
        Assert.Equal(2, searchPage1.TotalCount);
        Assert.Equal("#000004", Assert.Single(searchPage1.Rows).FolioDisplay);
        Assert.Equal(35.00m, searchPage1.Summary.TotalSold);
        Assert.Equal(10.00m, searchPage1.Summary.TotalProfit);
        Assert.Equal(1, searchPage1.Summary.ItemsWithoutCostCount);
    }

    private sealed class ManualTimeProvider : TimeProvider
    {
        private DateTimeOffset _utcNow;

        public ManualTimeProvider(DateTimeOffset initialUtcNow)
        {
            _utcNow = initialUtcNow.ToUniversalTime();
        }

        public void SetUtcNow(DateTimeOffset utcNow) => _utcNow = utcNow.ToUniversalTime();

        public override DateTimeOffset GetUtcNow() => _utcNow;
    }
}
