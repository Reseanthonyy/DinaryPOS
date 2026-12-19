using System.Text;
using DinaryPOS.Application;
using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Abstractions.Printing;
using DinaryPOS.Application.Abstractions.Storage;
using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Application.Features.Inventory.SaveProduct;
using DinaryPOS.Application.Features.Inventory.SetProductActive;
using DinaryPOS.Application.Features.Printing;
using DinaryPOS.Application.Features.Quotations;
using DinaryPOS.Application.Features.Quotations.DeleteQuotation;
using DinaryPOS.Application.Features.Quotations.GetQuotationDetail;
using DinaryPOS.Application.Features.Quotations.GetQuotationForPos;
using DinaryPOS.Application.Features.Quotations.GetQuotations;
using DinaryPOS.Application.Features.Quotations.SaveQuotation;
using DinaryPOS.Application.Features.Reports.GetMonthlyProfit;
using DinaryPOS.Application.Features.Reports.GetSalesReport;
using DinaryPOS.Application.Features.Sales.CompleteSale;
using DinaryPOS.Domain.Quotations;
using DinaryPOS.Infrastructure;
using DinaryPOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DinaryPOS.Infrastructure.Tests;

public sealed class QuotationIntegrationTests : IAsyncLifetime
{
    private readonly string _tempDir;
    private readonly ServiceProvider _services;

    public QuotationIntegrationTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"dinarypos-quotations-{Guid.NewGuid():N}");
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
            }
        }
    }

    [Fact]
    public async Task PendingQuotation_DoesNotAffectStockOrSalesOrMonthlyProfit()
    {
        var eggId = await CreateProductAsync("Huevo", "750101", salePrice: 48m, purchasePrice: 35m, stock: 10m);
        var saveHandler = _services.GetRequiredService<SaveQuotationHandler>();
        var salesReport = _services.GetRequiredService<GetSalesReportHandler>();
        var monthlyProfit = _services.GetRequiredService<GetMonthlyProfitHandler>();
        var dbFactory = _services.GetRequiredService<IDbContextFactory<DinaryPosDbContext>>();

        var saved = await saveHandler.HandleAsync(new SaveQuotationRequest(
            Items: [new SaveQuotationItemRequest(eggId, 2m)],
            Notes: "Cotización sin afectar finanzas"));

        Assert.True(saved.IsSuccess);
        Assert.Equal("#COT0001", saved.Value.FolioDisplay);
        Assert.Equal(96m, saved.Value.Total);

        await using var db = await dbFactory.CreateDbContextAsync();
        var egg = await db.Products.FindAsync(eggId);
        Assert.Equal(10m, egg!.CurrentStock);

        var report = await salesReport.HandleAsync(new SalesReportFilter(), new PageRequest(1, 25));
        Assert.Equal(0, report.Summary.ActiveTicketsCount);

        var profit = await monthlyProfit.HandleAsync();
        Assert.Empty(profit.Rows);
    }

    [Fact]
    public async Task SaveUpdateLoadForPosAndConvertToSale_WorksAtomicallyAndDetectsPriceChangesAndDeletedProducts()
    {
        var eggId = await CreateProductAsync("Huevo", "750101", salePrice: 48m, purchasePrice: 35m, stock: 10m);
        var tortillasId = await CreateProductAsync("Tortillas", "750102", salePrice: 24m, purchasePrice: 15m, stock: 20m);
        var deletedId = await CreateProductAsync("Pan dulce", "750103", salePrice: 10m, purchasePrice: 6m, stock: 5m);

        var saveQuotation = _services.GetRequiredService<SaveQuotationHandler>();
        var getForPos = _services.GetRequiredService<GetQuotationForPosHandler>();
        var getQuotations = _services.GetRequiredService<GetQuotationsHandler>();
        var deleteQuotation = _services.GetRequiredService<DeleteQuotationHandler>();
        var setActive = _services.GetRequiredService<SetProductActiveHandler>();
        var saveProduct = _services.GetRequiredService<SaveProductHandler>();
        var completeSale = _services.GetRequiredService<CompleteSaleHandler>();
        var dbFactory = _services.GetRequiredService<IDbContextFactory<DinaryPosDbContext>>();

        var created = await saveQuotation.HandleAsync(new SaveQuotationRequest(
            Items:
            [
                new SaveQuotationItemRequest(eggId, 1m),
                new SaveQuotationItemRequest(tortillasId, 1m, CustomUnitPrice: 20m), // manual custom price
                new SaveQuotationItemRequest(deletedId, 2m),
            ],
            Notes: "Inicial"));
        Assert.True(created.IsSuccess);

        // Update same folio preserving #COT0001
        var updated = await saveQuotation.HandleAsync(new SaveQuotationRequest(
            Items:
            [
                new SaveQuotationItemRequest(eggId, 2m),
                new SaveQuotationItemRequest(tortillasId, 1m, CustomUnitPrice: 20m),
                new SaveQuotationItemRequest(deletedId, 2m),
            ],
            QuotationId: created.Value.Id,
            Notes: "Actualizada"));
        Assert.True(updated.IsSuccess);
        Assert.True(updated.Value.IsUpdate);
        Assert.Equal("#COT0001", updated.Value.FolioDisplay);

        // Change egg catalog price 48 -> 55 and soft-delete Pan dulce
        await UpdateProductPriceAsync(saveProduct, dbFactory, eggId, 55m);
        await setActive.HandleAsync(deletedId, isActive: false);

        var forPos = await getForPos.HandleAsync(created.Value.Id);
        Assert.NotNull(forPos);
        Assert.Single(forPos!.InactiveProductNames, "Pan dulce");
        Assert.Equal(2, forPos.ActiveLines.Count);
        var eggLine = Assert.Single(forPos.ActiveLines, l => l.Product.Id == eggId);
        Assert.Equal(55m, eggLine.Product.SalePrice);
        Assert.Null(eggLine.CustomUnitPrice);
        var tortillaLine = Assert.Single(forPos.ActiveLines, l => l.Product.Id == tortillasId);
        Assert.Equal(20m, tortillaLine.CustomUnitPrice);

        // Convert to Sale atomically
        var saleResult = await completeSale.HandleAsync(new CompleteSaleRequest(
            Items:
            [
                new CompleteSaleItemRequest(eggId, 2m),
                new CompleteSaleItemRequest(tortillasId, 1m, CustomUnitPrice: 20m),
            ],
            CashAmount: 130m,
            CardAmount: 0m,
            TransferAmount: 0m,
            IsQuickPayExact: true,
            SourceQuotationId: created.Value.Id));

        Assert.True(saleResult.IsSuccess);
        Assert.Equal(130m, saleResult.Value.Total);

        // Stock deducted
        await using (var db = await dbFactory.CreateDbContextAsync())
        {
            Assert.Equal(8m, (await db.Products.FindAsync(eggId))!.CurrentStock);
            Assert.Equal(19m, (await db.Products.FindAsync(tortillasId))!.CurrentStock);
        }

        // Quotation moved from Pending -> Completed
        var pendingPage = await getQuotations.HandleAsync(QuotationStatus.Pending, new PageRequest(1, 25));
        Assert.Equal(0, pendingPage.TotalCount);
        var completedPage = await getQuotations.HandleAsync(QuotationStatus.Completed, new PageRequest(1, 25));
        var completedRow = Assert.Single(completedPage.Items);
        Assert.Equal(saleResult.Value.SaleId, completedRow.ConvertedSaleId);
        Assert.Equal(saleResult.Value.FolioDisplay, completedRow.ConvertedSaleFolio);

        // Double-charging or deleting completed quotation is blocked
        var secondCharge = await completeSale.HandleAsync(new CompleteSaleRequest(
            Items: [new CompleteSaleItemRequest(eggId, 1m)],
            CashAmount: 55m,
            CardAmount: 0m,
            TransferAmount: 0m,
            IsQuickPayExact: true,
            SourceQuotationId: created.Value.Id));
        Assert.True(secondCharge.IsFailure);

        var deleteCompleted = await deleteQuotation.HandleAsync(created.Value.Id);
        Assert.True(deleteCompleted.IsFailure);
    }

    [Fact]
    public async Task QuotationReceipt_FormatsProperlyInEscPosAndQuestPdf()
    {
        var eggId = await CreateProductAsync("Huevo blanco", "750111", salePrice: 50m, purchasePrice: 35m, stock: 10m);
        var saveQuotation = _services.GetRequiredService<SaveQuotationHandler>();
        var buildDocs = _services.GetRequiredService<BuildReceiptDocumentsHandler>();
        var formatter = _services.GetRequiredService<IReceiptFormatter>();
        var pdfExporter = _services.GetRequiredService<IReceiptPdfExporter>();

        var saved = await saveQuotation.HandleAsync(new SaveQuotationRequest(
            Items: [new SaveQuotationItemRequest(eggId, 2m)],
            Notes: "Pasa a las 5pm"));
        Assert.True(saved.IsSuccess);

        var doc = await buildDocs.BuildQuotationReceiptAsync(saved.Value.Id);
        Assert.NotNull(doc);

        var formatted = formatter.Format(doc!, TicketPaperWidth.Width80Mm, autoCut: true);
        Assert.Contains("COTIZACIÓN", formatted.PlainTextPreview, StringComparison.Ordinal);
        Assert.Contains("NO ES COMPROBANTE DE PAGO", formatted.PlainTextPreview, StringComparison.Ordinal);
        Assert.Contains("#COT0001", formatted.PlainTextPreview, StringComparison.Ordinal);

        var pdfPath = Path.Combine(_tempDir, "quotation_80.pdf");
        await pdfExporter.ExportAsync(doc!, TicketPaperWidth.Width80Mm, pdfPath);
        Assert.True(File.Exists(pdfPath));
        var pdfBytes = await File.ReadAllBytesAsync(pdfPath);
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(pdfBytes, 0, 5));
    }

    private async Task<Guid> CreateProductAsync(
        string name,
        string barcode,
        decimal salePrice,
        decimal purchasePrice,
        decimal stock)
    {
        var dbFactory = _services.GetRequiredService<IDbContextFactory<DinaryPosDbContext>>();
        await using var db = await dbFactory.CreateDbContextAsync();
        var unitId = await db.UnitsOfMeasure.AsNoTracking().Select(u => u.Id).FirstAsync();

        var saveProduct = _services.GetRequiredService<SaveProductHandler>();
        var result = await saveProduct.CreateAsync(new SaveProductRequest(
            Name: name,
            Description: null,
            LocationReference: null,
            Barcode: barcode,
            CurrentStock: stock,
            MinStock: null,
            MaxStock: null,
            UnitOfMeasureId: unitId,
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

        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Message : string.Empty);
        return result.Value;
    }

    private static async Task UpdateProductPriceAsync(
        SaveProductHandler saveProduct,
        IDbContextFactory<DinaryPosDbContext> dbFactory,
        Guid productId,
        decimal newSalePrice)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var product = await db.Products.AsNoTracking().FirstAsync(p => p.Id == productId);
        var result = await saveProduct.UpdateAsync(
            product.Id,
            new SaveProductRequest(
                Name: product.Name,
                Description: product.Description,
                LocationReference: product.LocationReference,
                Barcode: product.Barcode,
                CurrentStock: product.CurrentStock,
                MinStock: product.MinStock,
                MaxStock: product.MaxStock,
                UnitOfMeasureId: product.UnitOfMeasureId,
                CategoryId: product.CategoryId,
                SupplierId: product.SupplierId,
                PurchasePrice: product.PurchasePrice,
                SalePrice: newSalePrice,
                WholesaleMinQuantity: product.WholesaleMinQuantity,
                WholesalePrice: product.WholesalePrice,
                TaxRate: product.TaxRate,
                SourceImageFilePath: null,
                RemoveExistingImage: false,
                SalesGroupIds: []));
        Assert.True(result.IsSuccess);
    }
}
