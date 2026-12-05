using DinaryPOS.Application;
using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Features.Inventory.GetProductById;
using DinaryPOS.Application.Features.Inventory.SaveProduct;
using DinaryPOS.Application.Features.Reports.GetSalesReport;
using DinaryPOS.Application.Features.Sales.CompleteSale;
using DinaryPOS.Application.Features.Sales.GetPosCatalog;
using DinaryPOS.Application.Features.Sales.PosCustomers;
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
            TicketDiscountAmount: 2m,
            TipAmount: 3m,
            BankCommissionAmount: 1.50m,
            CustomerId: customer.Value.Id,
            Notes: "Cliente frecuente"));

        Assert.True(saleResult.IsSuccess);
        // 2 * $18 = $36 - 10% ($3.60) = $32.40 - $2 ticket discount + $3 tip + $1.50 comm = $34.90
        Assert.Equal(34.90m, saleResult.Value.Total);
        Assert.Equal(5.10m, saleResult.Value.ChangeAmount);

        await using var db = await dbFactory.CreateDbContextAsync();
        var saved = await db.Sales.Include(s => s.Items).SingleAsync(s => s.Id == saleResult.Value.SaleId);
        Assert.Equal(customer.Value.Id, saved.CustomerId);
        Assert.Equal("Carlos Méndez", saved.CustomerNameSnapshot);
        Assert.Equal("Cliente frecuente", saved.Notes);
        Assert.Equal(5.60m, saved.DiscountTotal);
        Assert.Equal(1.50m, saved.BankCommissionAmount);
        Assert.Equal(3.00m, saved.TipAmount);

        // Verify Sales Report query + Detail query
        var reportHandler = _services.GetRequiredService<GetSalesReportHandler>();
        var reportRows = await reportHandler.HandleAsync(new SalesReportFilter(SearchText: "Carlos"));
        var row = Assert.Single(reportRows);
        Assert.Equal(34.90m, row.Total);
        Assert.Equal("Carlos Méndez", row.CustomerName);

        var detail = await reportHandler.GetDetailAsync(row.Id);
        Assert.NotNull(detail);
        Assert.Single(detail.Items);
        Assert.Equal("Jabón Zote", detail.Items[0].ProductName);
    }
}
