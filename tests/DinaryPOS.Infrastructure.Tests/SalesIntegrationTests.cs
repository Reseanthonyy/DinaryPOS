using DinaryPOS.Application;
using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Features.Inventory.GetProductById;
using DinaryPOS.Application.Features.Inventory.QuickCreateLookup;
using DinaryPOS.Application.Features.Inventory.SaveProduct;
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
using Xunit;

namespace DinaryPOS.Infrastructure.Tests;

public sealed class SalesIntegrationTests : IAsyncLifetime
{
    private readonly string _tempDir;
    private readonly ServiceProvider _services;

    public SalesIntegrationTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"dinarypos-sales-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        var dbPath = Path.Combine(_tempDir, "test.db");

        var collection = new ServiceCollection();
        collection
            .AddApplication()
            .AddInfrastructure(
                sqliteConnectionString: $"Data Source={dbPath}",
                dataDirectory: _tempDir);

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
                // Ignore transient cleanup locks
            }
        }
    }

    [Fact]
    public async Task CompleteSale_ShouldDeductStockAssignConsecutiveFoliosAndPreserveHistoricalSnapshot()
    {
        var saveProduct = _services.GetRequiredService<SaveProductHandler>();
        var getProductById = _services.GetRequiredService<GetProductByIdHandler>();
        var getCatalog = _services.GetRequiredService<GetPosCatalogHandler>();
        var completeSale = _services.GetRequiredService<CompleteSaleHandler>();
        var dbFactory = _services.GetRequiredService<IDbContextFactory<DinaryPosDbContext>>();

        var created = await saveProduct.CreateAsync(new SaveProductRequest(
            Name: "Coca Cola 3L",
            Description: null,
            LocationReference: "Refri 1",
            Barcode: "7501055300099",
            CurrentStock: 10m,
            MinStock: 2m,
            MaxStock: 30m,
            UnitOfMeasureId: Guid.Empty,
            CategoryId: null,
            SupplierId: null,
            PurchasePrice: 28.00m,
            SalePrice: 38.00m,
            WholesaleMinQuantity: 6m,
            WholesalePrice: 35.00m,
            TaxRate: null,
            SourceImageFilePath: null,
            RemoveExistingImage: false,
            SalesGroupIds: []));

        Assert.True(created.IsSuccess);
        var productId = created.Value;

        // Verify barcode lookup for POS scanner
        var scanned = await getCatalog.FindByBarcodeAsync("7501055300099");
        Assert.NotNull(scanned);
        Assert.Equal("Coca Cola 3L", scanned.Name);

        // Complete sale #1: 2 units, paid with $100 bill => total $76, change $24
        var sale1 = await completeSale.HandleAsync(new CompleteSaleRequest(
            Items: [new CompleteSaleItemRequest(productId, 2m)],
            CashAmount: 100m,
            CardAmount: 0m,
            TransferAmount: 0m));

        Assert.True(sale1.IsSuccess);
        Assert.Equal(1, sale1.Value.Folio);
        Assert.Equal("#000001", sale1.Value.FolioDisplay);
        Assert.Equal(76.00m, sale1.Value.Total);
        Assert.Equal(24.00m, sale1.Value.ChangeAmount);

        // Stock must have been deducted atomically from 10 to 8
        var afterSale1 = await getProductById.HandleAsync(productId);
        Assert.NotNull(afterSale1);
        Assert.Equal(8m, afterSale1.CurrentStock);

        // Now change product cost & price (next day price hike)
        var priceUpdate = await saveProduct.UpdateAsync(productId, new SaveProductRequest(
            Name: "Coca Cola 3L Nueva",
            Description: null,
            LocationReference: "Refri 1",
            Barcode: "7501055300099",
            CurrentStock: 8m,
            MinStock: 2m,
            MaxStock: 30m,
            UnitOfMeasureId: afterSale1.UnitOfMeasureId,
            CategoryId: null,
            SupplierId: null,
            PurchasePrice: 32.00m,
            SalePrice: 42.00m,
            WholesaleMinQuantity: 6m,
            WholesalePrice: 39.00m,
            TaxRate: null,
            SourceImageFilePath: null,
            RemoveExistingImage: false,
            SalesGroupIds: []));
        Assert.True(priceUpdate.IsSuccess);

        // Complete sale #2 (wholesale qty 6): folio must be #2 and use updated wholesale price $39
        var sale2 = await completeSale.HandleAsync(new CompleteSaleRequest(
            Items: [new CompleteSaleItemRequest(productId, 6m)],
            CashAmount: 234m,
            CardAmount: 0m,
            TransferAmount: 0m));

        Assert.True(sale2.IsSuccess);
        Assert.Equal(2, sale2.Value.Folio);
        Assert.Equal(234.00m, sale2.Value.Total);

        // Verify Sale #1 historical snapshot was NOT mutated by the price update
        await using var db = await dbFactory.CreateDbContextAsync();
        var persistedSale1 = await db.Sales
            .Include(s => s.Items)
            .SingleAsync(s => s.Folio == 1);

        var line1 = Assert.Single(persistedSale1.Items);
        Assert.Equal("Coca Cola 3L", line1.ProductName);
        Assert.Equal(28.00m, line1.PurchasePriceSnapshot);
        Assert.Equal(38.00m, line1.UnitPrice);
        Assert.Equal(20.00m, line1.Profit);
        Assert.Equal(20.00m, persistedSale1.TotalProfit);
    }

    [Fact]
    public async Task CompleteSale_WithCustomerCustomPriceDiscountCommissionAndNotes_ShouldPersistAllFields()
    {
        var saveProduct = _services.GetRequiredService<SaveProductHandler>();
        var customersHandler = _services.GetRequiredService<PosCustomersHandler>();
        var completeSale = _services.GetRequiredService<CompleteSaleHandler>();
        var dbFactory = _services.GetRequiredService<IDbContextFactory<DinaryPosDbContext>>();

        var customer = await customersHandler.CreateAsync(new QuickCreateCustomerRequest("Carlos Méndez", "55-2222-3333", null));
        Assert.True(customer.IsSuccess);

        var dupCustomer = await customersHandler.CreateAsync(new QuickCreateCustomerRequest("carlos mendez", null, null));
        Assert.True(dupCustomer.IsFailure);
        Assert.Equal("Customer.Duplicate", dupCustomer.Error.Code);

        var product = await saveProduct.CreateAsync(new SaveProductRequest(
            Name: "Jabón Zote",
            Description: null,
            LocationReference: null,
            Barcode: null,
            CurrentStock: 20m,
            MinStock: null,
            MaxStock: null,
            UnitOfMeasureId: Guid.Empty,
            CategoryId: null,
            SupplierId: null,
            PurchasePrice: 12m,
            SalePrice: 20m,
            WholesaleMinQuantity: null,
            WholesalePrice: null,
            TaxRate: null,
            SourceImageFilePath: null,
            RemoveExistingImage: false,
            SalesGroupIds: []));
        Assert.True(product.IsSuccess);

        var saleResult = await completeSale.HandleAsync(new CompleteSaleRequest(
            Items: [new CompleteSaleItemRequest(product.Value, 2m, CustomUnitPrice: 18m, DiscountPercent: 10m)],
            CashAmount: 40m,
            CardAmount: 0m,
            TransferAmount: 0m,
            CustomerId: customer.Value.Id,
            Notes: "Cliente frecuente"));

        Assert.True(saleResult.IsSuccess);
        // 2 * $18 = $36 - 10% ($3.60) = $32.40
        Assert.Equal(32.40m, saleResult.Value.Total);
        Assert.Equal(7.60m, saleResult.Value.ChangeAmount);

        await using var db = await dbFactory.CreateDbContextAsync();
        var saved = await db.Sales.Include(s => s.Items).SingleAsync(s => s.Id == saleResult.Value.SaleId);
        Assert.Equal(customer.Value.Id, saved.CustomerId);
        Assert.Equal("Carlos Méndez", saved.CustomerNameSnapshot);
        Assert.Equal("Cliente frecuente", saved.Notes);
        Assert.Equal(3.60m, saved.DiscountTotal);

        // Verify Sales Report query + Summary + Detail query + SQLite native UTC range filter
        var reportHandler = _services.GetRequiredService<GetSalesReportHandler>();
        var getSaleDetail = _services.GetRequiredService<GetSaleDetailHandler>();
        var nowUtc = DateTimeOffset.UtcNow;
        var report = await reportHandler.HandleAsync(new SalesReportFilter(
            SearchText: "Carlos",
            FromUtc: nowUtc.AddMinutes(-5),
            ToUtc: nowUtc.AddMinutes(5)));
        var row = Assert.Single(report.Rows);
        Assert.Equal(32.40m, row.Total);
        Assert.Equal("Carlos Méndez", row.CustomerName);
        Assert.Equal(1, report.Summary.ActiveTicketsCount);
        Assert.Equal(32.40m, report.Summary.TotalSold);
        Assert.Equal(0, report.Summary.ItemsWithoutCostCount);

        var outOfRange = await reportHandler.HandleAsync(new SalesReportFilter(
            FromUtc: nowUtc.AddDays(1),
            ToUtc: nowUtc.AddDays(2)));
        Assert.Empty(outOfRange.Rows);
        Assert.Equal(0, outOfRange.Summary.ActiveTicketsCount);

        var detail = await getSaleDetail.HandleAsync(row.Id);
        Assert.NotNull(detail);
        Assert.Single(detail.Items);
        Assert.Equal("Jabón Zote", detail.Items[0].ProductName);
    }

    [Fact]
    public async Task CancelSale_PartialReturnAndFullCancel_RestoresStockWithoutDoubleRestoring()
    {
        var saveProduct = _services.GetRequiredService<SaveProductHandler>();
        var completeSale = _services.GetRequiredService<CompleteSaleHandler>();
        var getSaleDetail = _services.GetRequiredService<GetSaleDetailHandler>();
        var cancelSale = _services.GetRequiredService<CancelSaleHandler>();
        var returnSaleItem = _services.GetRequiredService<ReturnSaleItemHandler>();
        var dbFactory = _services.GetRequiredService<IDbContextFactory<DinaryPosDbContext>>();

        var p1 = await saveProduct.CreateAsync(new SaveProductRequest(
            Name: "Refresco 600ml",
            Description: null,
            LocationReference: null,
            Barcode: null,
            CurrentStock: 10m,
            MinStock: null,
            MaxStock: null,
            UnitOfMeasureId: Guid.Empty,
            CategoryId: null,
            SupplierId: null,
            PurchasePrice: 10m,
            SalePrice: 20m,
            WholesaleMinQuantity: null,
            WholesalePrice: null,
            TaxRate: null,
            SourceImageFilePath: null,
            RemoveExistingImage: false,
            SalesGroupIds: []));
        var p2 = await saveProduct.CreateAsync(new SaveProductRequest(
            Name: "Papas 45g",
            Description: null,
            LocationReference: null,
            Barcode: null,
            CurrentStock: 8m,
            MinStock: null,
            MaxStock: null,
            UnitOfMeasureId: Guid.Empty,
            CategoryId: null,
            SupplierId: null,
            PurchasePrice: 8m,
            SalePrice: 15m,
            WholesaleMinQuantity: null,
            WholesalePrice: null,
            TaxRate: null,
            SourceImageFilePath: null,
            RemoveExistingImage: false,
            SalesGroupIds: []));

        var saleResult = await completeSale.HandleAsync(new CompleteSaleRequest(
            Items:
            [
                new CompleteSaleItemRequest(p1.Value, 2m),
                new CompleteSaleItemRequest(p2.Value, 3m),
            ],
            CashAmount: 100m,
            CardAmount: 0m,
            TransferAmount: 0m));
        Assert.True(saleResult.IsSuccess);
        // 2*20 + 3*15 = 85
        Assert.Equal(85m, saleResult.Value.Total);

        var detailBefore = await getSaleDetail.HandleAsync(saleResult.Value.SaleId);
        Assert.NotNull(detailBefore);
        var p1ItemId = detailBefore.Items.Single(i => i.ProductName == "Refresco 600ml").Id;

        // 1) Partial return of p1 (2 units): stock of p1 goes 8 -> 10, ticket stays Completed with Total = 45
        var returnRes = await returnSaleItem.HandleAsync(saleResult.Value.SaleId, p1ItemId);
        Assert.True(returnRes.IsSuccess);
        Assert.False(returnRes.Value);

        var detailMid = await getSaleDetail.HandleAsync(saleResult.Value.SaleId);
        Assert.NotNull(detailMid);
        Assert.Equal(SaleStatus.Completed, detailMid.Status);
        Assert.Equal(45m, detailMid.Total);
        Assert.Equal(40m, detailMid.RefundedAmount);
        Assert.True(detailMid.Items.Single(i => i.Id == p1ItemId).IsReturned);

        // 2) Cancel remaining ticket: only p2 (3 units) is restored (5 -> 8), p1 stays at 10 (no double restore)
        var cancelRes = await cancelSale.CancelTicketAsync(saleResult.Value.SaleId);
        Assert.True(cancelRes.IsSuccess);

        var detailAfterCancel = await getSaleDetail.HandleAsync(saleResult.Value.SaleId);
        Assert.NotNull(detailAfterCancel);
        Assert.Equal(SaleStatus.Cancelled, detailAfterCancel.Status);
        Assert.Equal(85m, detailAfterCancel.RefundedAmount);

        var secondCancel = await cancelSale.CancelTicketAsync(saleResult.Value.SaleId);
        Assert.True(secondCancel.IsFailure);

        await using var db = await dbFactory.CreateDbContextAsync();
        var prod1 = await db.Products.SingleAsync(p => p.Id == p1.Value);
        var prod2 = await db.Products.SingleAsync(p => p.Id == p2.Value);
        Assert.Equal(10m, prod1.CurrentStock);
        Assert.Equal(8m, prod2.CurrentStock);
    }

    [Fact]
    public async Task CompleteSale_QuickPayExact_UsesLivePriceAndTracksItemsWithoutCost()
    {
        var saveProduct = _services.GetRequiredService<SaveProductHandler>();
        var completeSale = _services.GetRequiredService<CompleteSaleHandler>();
        var reportHandler = _services.GetRequiredService<GetSalesReportHandler>();

        var prod = await saveProduct.CreateAsync(new SaveProductRequest(
            Name: "Pan dulce sin costo",
            Description: null,
            LocationReference: null,
            Barcode: null,
            CurrentStock: 10m,
            MinStock: null,
            MaxStock: null,
            UnitOfMeasureId: Guid.Empty,
            CategoryId: null,
            SupplierId: null,
            PurchasePrice: null,
            SalePrice: 12m,
            WholesaleMinQuantity: null,
            WholesalePrice: null,
            TaxRate: null,
            SourceImageFilePath: null,
            RemoveExistingImage: false,
            SalesGroupIds: []));
        Assert.True(prod.IsSuccess);

        // Even with CashAmount = 0, IsQuickPayExact calculates live exact total in DB transaction
        var sale = await completeSale.HandleAsync(new CompleteSaleRequest(
            Items: [new CompleteSaleItemRequest(prod.Value, 3m)],
            CashAmount: 0m,
            CardAmount: 0m,
            TransferAmount: 0m,
            IsQuickPayExact: true));
        Assert.True(sale.IsSuccess);
        Assert.Equal(36m, sale.Value.Total);
        Assert.Equal(0m, sale.Value.ChangeAmount);

        var report = await reportHandler.HandleAsync(new SalesReportFilter());
        Assert.Equal(1, report.Summary.ItemsWithoutCostCount);
        Assert.Equal(0m, report.Summary.TotalProfit);
    }

    [Fact]
    public async Task PosSearchAsync_FindsBySqlLikeAndAccentInsensitiveFallbackWithLimit()
    {
        var saveProduct = _services.GetRequiredService<SaveProductHandler>();
        var posCatalog = _services.GetRequiredService<GetPosCatalogHandler>();

        var p1 = await saveProduct.CreateAsync(new SaveProductRequest(
            Name: "Jabón Líquido 1L",
            Description: null,
            LocationReference: null,
            Barcode: "7509990001",
            CurrentStock: 5m,
            MinStock: null,
            MaxStock: null,
            UnitOfMeasureId: Guid.Empty,
            CategoryId: null,
            SupplierId: null,
            PurchasePrice: 20m,
            SalePrice: 35m,
            WholesaleMinQuantity: null,
            WholesalePrice: null,
            TaxRate: null,
            SourceImageFilePath: null,
            RemoveExistingImage: false,
            SalesGroupIds: []));
        Assert.True(p1.IsSuccess);

        // Accent-insensitive search ("jabon" matches "Jabón Líquido 1L")
        var byName = await posCatalog.SearchAsync("jabon", limit: 12);
        var found = Assert.Single(byName);
        Assert.Equal(p1.Value, found.Id);

        // Partial barcode match via SQLite LIKE fast path
        var byBarcode = await posCatalog.SearchAsync("999000", limit: 12);
        Assert.Single(byBarcode);
    }

    [Fact]
    public async Task GetPosCatalog_DefaultToFirstGroupAndCaseInsensitiveBarcode_ShouldFilterAndSortNoCase()
    {
        var quickCreate = _services.GetRequiredService<QuickCreateLookupHandler>();
        var saveProduct = _services.GetRequiredService<SaveProductHandler>();
        var posCatalog = _services.GetRequiredService<GetPosCatalogHandler>();

        var initial = await posCatalog.HandleAsync(defaultToFirstGroup: true);
        Assert.NotEmpty(initial.SalesGroups);
        var firstGroupId = initial.SalesGroups[0].Id;

        var secondGroup = await quickCreate.CreateSalesGroupAsync("Botanas");
        Assert.True(secondGroup.IsSuccess);

        var refresco = await saveProduct.CreateAsync(new SaveProductRequest(
            Name: "Refresco Naranja",
            Description: null,
            LocationReference: null,
            Barcode: "AbC-001",
            CurrentStock: 10m,
            MinStock: null,
            MaxStock: null,
            UnitOfMeasureId: Guid.Empty,
            CategoryId: null,
            SupplierId: null,
            PurchasePrice: 10m,
            SalePrice: 18m,
            WholesaleMinQuantity: null,
            WholesalePrice: null,
            TaxRate: null,
            SourceImageFilePath: null,
            RemoveExistingImage: false,
            SalesGroupIds: [firstGroupId]));
        Assert.True(refresco.IsSuccess);

        var aguaLowercase = await saveProduct.CreateAsync(new SaveProductRequest(
            Name: "agua mineral 600ml",
            Description: null,
            LocationReference: null,
            Barcode: "750900001",
            CurrentStock: 12m,
            MinStock: null,
            MaxStock: null,
            UnitOfMeasureId: Guid.Empty,
            CategoryId: null,
            SupplierId: null,
            PurchasePrice: 8m,
            SalePrice: 14m,
            WholesaleMinQuantity: null,
            WholesalePrice: null,
            TaxRate: null,
            SourceImageFilePath: null,
            RemoveExistingImage: false,
            SalesGroupIds: [firstGroupId]));
        Assert.True(aguaLowercase.IsSuccess);

        var otherGroupProd = await saveProduct.CreateAsync(new SaveProductRequest(
            Name: "Papas Saladas",
            Description: null,
            LocationReference: null,
            Barcode: "750900002",
            CurrentStock: 15m,
            MinStock: null,
            MaxStock: null,
            UnitOfMeasureId: Guid.Empty,
            CategoryId: null,
            SupplierId: null,
            PurchasePrice: 9m,
            SalePrice: 16m,
            WholesaleMinQuantity: null,
            WholesalePrice: null,
            TaxRate: null,
            SourceImageFilePath: null,
            RemoveExistingImage: false,
            SalesGroupIds: [secondGroup.Value.Id]));
        Assert.True(otherGroupProd.IsSuccess);

        var catalog = await posCatalog.HandleAsync(defaultToFirstGroup: true);
        Assert.Equal(firstGroupId, catalog.SelectedSalesGroupId);
        Assert.Equal(["agua mineral 600ml", "Refresco Naranja"], catalog.Products.Select(p => p.Name).ToArray());

        var scannedUpper = await posCatalog.FindByBarcodeAsync("abc-001");
        Assert.NotNull(scannedUpper);
        Assert.Equal(refresco.Value, scannedUpper.Id);
    }

    [Fact]
    public async Task PosCustomers_SearchAsync_ShouldRespectLimitSortNoCaseAndMatchAccents()
    {
        var customersHandler = _services.GetRequiredService<PosCustomersHandler>();

        Assert.True((await customersHandler.CreateAsync(new QuickCreateCustomerRequest("Zaira López", "55-3000-0001", null))).IsSuccess);
        Assert.True((await customersHandler.CreateAsync(new QuickCreateCustomerRequest("andrés Pérez", "55-3000-0002", null))).IsSuccess);
        Assert.True((await customersHandler.CreateAsync(new QuickCreateCustomerRequest("Beatriz Gómez", "55-3000-0003", null))).IsSuccess);

        var limited = await customersHandler.SearchAsync(limit: 2);
        Assert.Equal(2, limited.Count);
        Assert.Equal(["andrés Pérez", "Beatriz Gómez"], limited.Select(c => c.Name).ToArray());

        var accentMatch = await customersHandler.SearchAsync("andres", limit: 10);
        var matched = Assert.Single(accentMatch);
        Assert.Equal("andrés Pérez", matched.Name);
    }
}
