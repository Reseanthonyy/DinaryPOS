using DinaryPOS.Application;
using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Application.Features.Inventory.GetProductById;
using DinaryPOS.Application.Features.Inventory.SaveProduct;
using DinaryPOS.Application.Features.Inventory.SetProductActive;
using DinaryPOS.Application.Features.Purchases.DeletePurchaseDraft;
using DinaryPOS.Application.Features.Purchases.GetPurchaseCatalog;
using DinaryPOS.Application.Features.Purchases.GetPurchaseDetail;
using DinaryPOS.Application.Features.Purchases.GetPurchases;
using DinaryPOS.Application.Features.Purchases.SavePurchase;
using DinaryPOS.Application.Features.Sales.CompleteSale;
using DinaryPOS.Application.Features.Suppliers.SaveSupplier;
using DinaryPOS.Domain.Purchases;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DinaryPOS.Infrastructure.Tests;

public sealed class PurchasesIntegrationTests : IAsyncLifetime
{
    private readonly string _tempDir;
    private readonly ServiceProvider _services;

    public PurchasesIntegrationTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"dinarypos-purchases-tests-{Guid.NewGuid():N}");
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
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    private async Task<Guid> CreateProductAsync(
        string name,
        decimal initialStock,
        decimal? purchasePrice,
        decimal salePrice,
        Guid? supplierId = null)
    {
        var save = _services.GetRequiredService<SaveProductHandler>();
        var result = await save.CreateAsync(new SaveProductRequest(
            Name: name,
            Description: null,
            LocationReference: null,
            Barcode: null,
            CurrentStock: initialStock,
            MinStock: null,
            MaxStock: null,
            UnitOfMeasureId: Guid.Empty,
            CategoryId: null,
            SupplierId: supplierId,
            PurchasePrice: purchasePrice,
            SalePrice: salePrice,
            WholesaleMinQuantity: null,
            WholesalePrice: null,
            TaxRate: null,
            SourceImageFilePath: null,
            RemoveExistingImage: false,
            SalesGroupIds: []));

        Assert.True(result.IsSuccess);
        return result.Value;
    }

    [Fact]
    public async Task DraftLifecycle_SaveEditAndCompleteWithAveragingBonusAndEdgeCases_ShouldUpdateSqliteAtomically()
    {
        var saveSupplier = _services.GetRequiredService<SaveSupplierHandler>();
        var supplier = await saveSupplier.CreateAsync(new SaveSupplierRequest("Barcel", "Juan", "555", null, null));
        Assert.True(supplier.IsSuccess);

        // Product A: positive stock 10 @ $10.00 -> incoming 10 @ $14.00 => weighted avg $12.00, stock 20
        var prodA = await CreateProductAsync("Papas 45g", initialStock: 10m, purchasePrice: 10m, salePrice: 18m, supplierId: supplier.Value);
        // Product B: negative stock -2 @ $20.00 -> incoming 5 @ $26.00 => direct $26.00, stock 3
        var prodB = await CreateProductAsync("Refresco 3L", initialStock: -2m, purchasePrice: 20m, salePrice: 35m);
        // Product C: zero stock, no cost -> buy 4 @ $15.00 + 1 bonus (prorated) => effective $12.00, stock 5, new SalePrice $24.00
        var prodC = await CreateProductAsync("Galletas", initialStock: 0m, purchasePrice: null, salePrice: 22m);

        var savePurchase = _services.GetRequiredService<SavePurchaseHandler>();
        var getPurchases = _services.GetRequiredService<GetPurchasesHandler>();
        var getPurchaseDetail = _services.GetRequiredService<GetPurchaseDetailHandler>();
        var getProductById = _services.GetRequiredService<GetProductByIdHandler>();

        // 1. Save as draft -> catalog stock & prices must stay untouched
        var draftResult = await savePurchase.HandleAsync(new SavePurchaseRequest(
            PurchaseId: null,
            SupplierId: supplier.Value,
            Notes: "Factura 501",
            AveragePurchasePrice: true,
            CompleteNow: false,
            Items:
            [
                new SavePurchaseItemRequest(prodA, Quantity: 5m, BonusQuantity: 0m, ProrateBonusIntoCost: true, UnitCost: 14m, SalePrice: 18m),
                new SavePurchaseItemRequest(prodB, Quantity: 5m, BonusQuantity: 0m, ProrateBonusIntoCost: true, UnitCost: 26m, SalePrice: 35m),
            ]));

        Assert.True(draftResult.IsSuccess);
        Assert.Equal("#C00001", draftResult.Value.FolioDisplay);
        Assert.Equal(PurchaseStatus.Draft, draftResult.Value.Status);
        Assert.Equal(10m, (await getProductById.HandleAsync(prodA))!.CurrentStock);

        // 2. Edit existing draft (change prodA qty to 10, replace/add prodC with 4 + 1 bonus prorated)
        var editResult = await savePurchase.HandleAsync(new SavePurchaseRequest(
            PurchaseId: draftResult.Value.PurchaseId,
            SupplierId: supplier.Value,
            Notes: "Factura 501-B",
            AveragePurchasePrice: true,
            CompleteNow: false,
            Items:
            [
                new SavePurchaseItemRequest(prodA, Quantity: 10m, BonusQuantity: 0m, ProrateBonusIntoCost: true, UnitCost: 14m, SalePrice: 18m),
                new SavePurchaseItemRequest(prodB, Quantity: 5m, BonusQuantity: 0m, ProrateBonusIntoCost: true, UnitCost: 26m, SalePrice: 35m),
                new SavePurchaseItemRequest(prodC, Quantity: 4m, BonusQuantity: 1m, ProrateBonusIntoCost: true, UnitCost: 15m, SalePrice: 24m),
            ]));

        Assert.True(editResult.IsSuccess);
        Assert.Equal("#C00001", editResult.Value.FolioDisplay);
        // 10*14 + 5*26 + 4*15 = 140 + 130 + 60 = 330
        Assert.Equal(330.00m, editResult.Value.Total);
        Assert.Single(await getPurchases.GetDraftsAsync());
        Assert.Empty(await getPurchases.GetCompletedAsync());

        // 3. Complete draft ("Guardar y agregar stock")
        var completeResult = await savePurchase.HandleAsync(new SavePurchaseRequest(
            PurchaseId: draftResult.Value.PurchaseId,
            SupplierId: supplier.Value,
            Notes: "Factura 501-B",
            AveragePurchasePrice: true,
            CompleteNow: true,
            Items:
            [
                new SavePurchaseItemRequest(prodA, Quantity: 10m, BonusQuantity: 0m, ProrateBonusIntoCost: true, UnitCost: 14m, SalePrice: 18m),
                new SavePurchaseItemRequest(prodB, Quantity: 5m, BonusQuantity: 0m, ProrateBonusIntoCost: true, UnitCost: 26m, SalePrice: 35m),
                new SavePurchaseItemRequest(prodC, Quantity: 4m, BonusQuantity: 1m, ProrateBonusIntoCost: true, UnitCost: 15m, SalePrice: 24m),
            ]));

        Assert.True(completeResult.IsSuccess);
        Assert.Equal(PurchaseStatus.Completed, completeResult.Value.Status);
        Assert.Empty(await getPurchases.GetDraftsAsync());
        var completedSummary = Assert.Single(await getPurchases.GetCompletedAsync("501-B"));
        Assert.Equal(3, completedSummary.ItemsCount);
        Assert.Equal(20m, completedSummary.TotalUnitsReceived); // 10 + 5 + (4 + 1)
        Assert.Equal(330.00m, completedSummary.Total);

        var updatedA = await getProductById.HandleAsync(prodA);
        var updatedB = await getProductById.HandleAsync(prodB);
        var updatedC = await getProductById.HandleAsync(prodC);
        Assert.Equal(20m, updatedA!.CurrentStock);
        Assert.Equal(12.00m, updatedA.PurchasePrice);
        Assert.Equal(3m, updatedB!.CurrentStock);
        Assert.Equal(26.00m, updatedB.PurchasePrice);
        Assert.Equal(5m, updatedC!.CurrentStock);
        Assert.Equal(12.00m, updatedC.PurchasePrice);
        Assert.Equal(24.00m, updatedC.SalePrice);

        var detail = await getPurchaseDetail.HandleAsync(completeResult.Value.PurchaseId);
        Assert.NotNull(detail);
        Assert.Equal(12.00m, detail.Items.Single(i => i.ProductId == prodC).EffectiveUnitCost);
        Assert.Equal(12.00m, detail.Items.Single(i => i.ProductId == prodA).AppliedPurchasePrice);
    }

    [Fact]
    public async Task CompletePurchase_WhenDraftContainsSoftDeletedProduct_ShouldBlockAndKeepStockUntouched()
    {
        var activeProd = await CreateProductAsync("Producto Vivo", initialStock: 5m, purchasePrice: 10m, salePrice: 15m);
        var deletedProd = await CreateProductAsync("Producto Eliminado", initialStock: 2m, purchasePrice: 10m, salePrice: 15m);

        var savePurchase = _services.GetRequiredService<SavePurchaseHandler>();
        var setActive = _services.GetRequiredService<SetProductActiveHandler>();
        var getProductById = _services.GetRequiredService<GetProductByIdHandler>();

        var draft = await savePurchase.HandleAsync(new SavePurchaseRequest(
            PurchaseId: null,
            SupplierId: null,
            Notes: null,
            AveragePurchasePrice: true,
            CompleteNow: false,
            Items:
            [
                new SavePurchaseItemRequest(activeProd, 5m, 0m, true, 10m, 15m),
                new SavePurchaseItemRequest(deletedProd, 3m, 0m, true, 10m, 15m),
            ]));
        Assert.True(draft.IsSuccess);

        // Soft-delete one product before completing
        Assert.True((await setActive.HandleAsync(deletedProd, false)).IsSuccess);

        var completeAttempt = await savePurchase.HandleAsync(new SavePurchaseRequest(
            PurchaseId: draft.Value.PurchaseId,
            SupplierId: null,
            Notes: null,
            AveragePurchasePrice: true,
            CompleteNow: true,
            Items:
            [
                new SavePurchaseItemRequest(activeProd, 5m, 0m, true, 10m, 15m),
                new SavePurchaseItemRequest(deletedProd, 3m, 0m, true, 10m, 15m),
            ]));

        Assert.True(completeAttempt.IsFailure);
        Assert.Equal("Purchase.InactiveProduct", completeAttempt.Error.Code);

        // Neither product received stock
        Assert.Equal(5m, (await getProductById.HandleAsync(activeProd))!.CurrentStock);
        Assert.Equal(2m, (await getProductById.HandleAsync(deletedProd))!.CurrentStock);
    }

    [Fact]
    public async Task DeleteDraft_ShouldRemoveDraftOnlyAndRejectCompletedPurchase()
    {
        var prod = await CreateProductAsync("Café", initialStock: 0m, purchasePrice: 50m, salePrice: 80m);
        var savePurchase = _services.GetRequiredService<SavePurchaseHandler>();
        var deleteDraft = _services.GetRequiredService<DeletePurchaseDraftHandler>();
        var getPurchases = _services.GetRequiredService<GetPurchasesHandler>();

        var draft = await savePurchase.HandleAsync(new SavePurchaseRequest(
            null, null, null, true, CompleteNow: false,
            [new SavePurchaseItemRequest(prod, 2m, 0m, true, 50m, 80m)]));
        Assert.True(draft.IsSuccess);

        Assert.True((await deleteDraft.HandleAsync(draft.Value.PurchaseId)).IsSuccess);
        Assert.Empty(await getPurchases.GetDraftsAsync());

        var completed = await savePurchase.HandleAsync(new SavePurchaseRequest(
            null, null, null, true, CompleteNow: true,
            [new SavePurchaseItemRequest(prod, 2m, 0m, true, 50m, 80m)]));
        Assert.True(completed.IsSuccess);

        var deleteCompleted = await deleteDraft.HandleAsync(completed.Value.PurchaseId);
        Assert.True(deleteCompleted.IsFailure);
        Assert.Equal("Purchase.CannotDeleteCompleted", deleteCompleted.Error.Code);
    }

    [Fact]
    public async Task InterleavedPosSaleDuringDraftPurchase_ShouldComputeFinalStockAndWeightedAverageFromLiveStock()
    {
        // Stock 10 @ $10.00 -> open draft purchase +10 @ $14.00 -> sell 4 in POS (live stock 6) -> complete purchase
        // Final stock must be 6 + 10 = 16; weighted avg cost = ((6 * 10) + (10 * 14)) / 16 = $12.50
        var prod = await CreateProductAsync("Refresco 3L", initialStock: 10m, purchasePrice: 10m, salePrice: 20m);
        var savePurchase = _services.GetRequiredService<SavePurchaseHandler>();
        var completeSale = _services.GetRequiredService<CompleteSaleHandler>();
        var getProductById = _services.GetRequiredService<GetProductByIdHandler>();

        var draft = await savePurchase.HandleAsync(new SavePurchaseRequest(
            PurchaseId: null,
            SupplierId: null,
            Notes: "Mientras atiendo caja",
            AveragePurchasePrice: true,
            CompleteNow: false,
            Items: [new SavePurchaseItemRequest(prod, 10m, 0m, true, 14m, 20m)]));
        Assert.True(draft.IsSuccess);

        var posSale = await completeSale.HandleAsync(new CompleteSaleRequest(
            Items: [new CompleteSaleItemRequest(prod, 4m)],
            CashAmount: 80m,
            CardAmount: 0m,
            TransferAmount: 0m));
        Assert.True(posSale.IsSuccess);
        Assert.Equal(6m, (await getProductById.HandleAsync(prod))!.CurrentStock);

        var completed = await savePurchase.HandleAsync(new SavePurchaseRequest(
            PurchaseId: draft.Value.PurchaseId,
            SupplierId: null,
            Notes: "Mientras atiendo caja",
            AveragePurchasePrice: true,
            CompleteNow: true,
            Items: [new SavePurchaseItemRequest(prod, 10m, 0m, true, 14m, 20m)]));
        Assert.True(completed.IsSuccess);

        var finalProduct = await getProductById.HandleAsync(prod);
        Assert.Equal(16m, finalProduct!.CurrentStock);
        Assert.Equal(12.50m, finalProduct.PurchasePrice);
    }

    [Fact]
    public async Task GetPurchaseCatalog_PaginationSupplierFilterSearchBarcodeAndLookupByIds_ShouldQuerySqliteCleanly()
    {
        var saveSupplier = _services.GetRequiredService<SaveSupplierHandler>();
        var supplierA = await saveSupplier.CreateAsync(new SaveSupplierRequest("Proveedor Alfa", null, null, null, null));
        Assert.True(supplierA.IsSuccess);

        var saveProduct = _services.GetRequiredService<SaveProductHandler>();
        async Task<Guid> CreateWithBarcodeAsync(string name, string? barcode, Guid? supplierId = null)
        {
            var res = await saveProduct.CreateAsync(new SaveProductRequest(
                Name: name,
                Description: null,
                LocationReference: null,
                Barcode: barcode,
                CurrentStock: 5m,
                MinStock: 2m,
                MaxStock: null,
                UnitOfMeasureId: Guid.Empty,
                CategoryId: null,
                SupplierId: supplierId,
                PurchasePrice: 10m,
                SalePrice: 15m,
                WholesaleMinQuantity: null,
                WholesalePrice: null,
                TaxRate: null,
                SourceImageFilePath: null,
                RemoveExistingImage: false,
                SalesGroupIds: []));
            Assert.True(res.IsSuccess);
            return res.Value;
        }

        var azucar = await CreateWithBarcodeAsync("Azúcar Morena", "7501-ABC", supplierA.Value);
        var cafe = await CreateWithBarcodeAsync("Café Molido", "75020001", supplierA.Value);
        var leche = await CreateWithBarcodeAsync("Leche Entera", "75030001");
        var inactivo = await CreateWithBarcodeAsync("Producto Inactivo", "75099999");

        var setActive = _services.GetRequiredService<SetProductActiveHandler>();
        await setActive.HandleAsync(inactivo, isActive: false);

        var getCatalog = _services.GetRequiredService<GetPurchaseCatalogHandler>();

        // 1. Deterministic paging (PageSize = 2 across 3 active products)
        var page1 = await getCatalog.GetPageAsync(new PurchaseCatalogFilter(), new PageRequest(1, 2));
        Assert.Equal(3, page1.TotalCount);
        Assert.Equal(2, page1.TotalPages);
        Assert.Equal(["Azúcar Morena", "Café Molido"], page1.Items.Select(i => i.Name).ToArray());

        var page2 = await getCatalog.GetPageAsync(new PurchaseCatalogFilter(), new PageRequest(2, 2));
        Assert.Equal(["Leche Entera"], page2.Items.Select(i => i.Name).ToArray());

        // 2. Supplier filter
        var bySupplier = await getCatalog.GetPageAsync(new PurchaseCatalogFilter(SupplierId: supplierA.Value), new PageRequest(1, 25));
        Assert.Equal(2, bySupplier.TotalCount);
        Assert.All(bySupplier.Items, item => Assert.Equal("Proveedor Alfa", item.SupplierName));

        // 3. Accent-insensitive search
        var search = await getCatalog.GetPageAsync(new PurchaseCatalogFilter(SearchText: "azucar"), new PageRequest(1, 25));
        var sugarItem = Assert.Single(search.Items);
        Assert.Equal(azucar, sugarItem.Id);

        // 4. Barcode lookup (exact, case-insensitive, ignores inactive)
        var exact = await getCatalog.FindByBarcodeAsync("7501-ABC");
        Assert.NotNull(exact);
        Assert.Equal(azucar, exact.Id);

        var caseInsensitive = await getCatalog.FindByBarcodeAsync("7501-abc");
        Assert.NotNull(caseInsensitive);
        Assert.Equal(azucar, caseInsensitive.Id);

        var inactiveBarcode = await getCatalog.FindByBarcodeAsync("75099999");
        Assert.Null(inactiveBarcode);

        // 5. GetByIdsAsync returns only active products
        var byIds = await getCatalog.GetByIdsAsync([azucar, cafe, leche, inactivo]);
        Assert.Equal(3, byIds.Count);
        Assert.True(byIds.ContainsKey(azucar));
        Assert.True(byIds.ContainsKey(cafe));
        Assert.True(byIds.ContainsKey(leche));
        Assert.False(byIds.ContainsKey(inactivo));
    }

    [Fact]
    public async Task GetCompletedPage_SqlAggregatesPaginationAndAccentInsensitiveSearch_ShouldQuerySqliteCleanly()
    {
        var saveSupplier = _services.GetRequiredService<SaveSupplierHandler>();
        var supplier = await saveSupplier.CreateAsync(new SaveSupplierRequest("Distribuidora León", null, null, null, null));
        Assert.True(supplier.IsSuccess);

        var prodA = await CreateProductAsync("Producto A", 0m, 10m, 15m);
        var prodB = await CreateProductAsync("Producto B", 0m, 20m, 30m);

        var savePurchase = _services.GetRequiredService<SavePurchaseHandler>();
        var getPurchases = _services.GetRequiredService<GetPurchasesHandler>();

        for (var i = 1; i <= 3; i++)
        {
            var res = await savePurchase.HandleAsync(new SavePurchaseRequest(
                PurchaseId: null,
                SupplierId: i <= 2 ? supplier.Value : null,
                Notes: i == 1 ? "Entrega rápida" : $"Pedido {i}",
                AveragePurchasePrice: true,
                CompleteNow: true,
                Items:
                [
                    new SavePurchaseItemRequest(prodA, Quantity: i, BonusQuantity: 1m, ProrateBonusIntoCost: true, UnitCost: 10m, SalePrice: 15m),
                    new SavePurchaseItemRequest(prodB, Quantity: 2m, BonusQuantity: 0m, ProrateBonusIntoCost: true, UnitCost: 20m, SalePrice: 30m),
                ]));
            Assert.True(res.IsSuccess);
        }

        var page1 = await getPurchases.GetCompletedPageAsync(new PageRequest(1, 2));
        Assert.Equal(3, page1.TotalCount);
        Assert.Equal(2, page1.Items.Count);
        Assert.Equal(["#C00003", "#C00002"], page1.Items.Select(x => x.FolioDisplay).ToArray());
        Assert.Equal(2, page1.Items[0].ItemsCount);
        Assert.Equal(6m, page1.Items[0].TotalUnitsReceived); // (3 + 1) + 2

        var page2 = await getPurchases.GetCompletedPageAsync(new PageRequest(2, 2));
        var lastRow = Assert.Single(page2.Items);
        Assert.Equal("#C00001", lastRow.FolioDisplay);
        Assert.Equal(4m, lastRow.TotalUnitsReceived); // (1 + 1) + 2

        var searchLeon = await getPurchases.GetCompletedPageAsync(new PageRequest(1, 10), searchText: "leon");
        Assert.Equal(2, searchLeon.TotalCount);
        Assert.Equal(["#C00002", "#C00001"], searchLeon.Items.Select(x => x.FolioDisplay).ToArray());

        var searchNote = await getPurchases.GetCompletedPageAsync(new PageRequest(1, 10), searchText: "rapida");
        Assert.Equal("#C00001", Assert.Single(searchNote.Items).FolioDisplay);
    }
}
