using DinaryPOS.Application;
using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Abstractions.Security;
using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Application.Features.Dashboard.GetDashboardSummary;
using DinaryPOS.Application.Features.Inventory.GetProducts;
using DinaryPOS.Application.Features.Inventory.QuickCreateLookup;
using DinaryPOS.Application.Features.Inventory.SaveProduct;
using DinaryPOS.Application.Features.Inventory.SetProductActive;
using DinaryPOS.Application.Features.InventoryCounts.CompleteInventoryCountDraft;
using DinaryPOS.Application.Features.InventoryCounts.DeleteInventoryCountDraft;
using DinaryPOS.Application.Features.InventoryCounts.GetInventoryCountCatalog;
using DinaryPOS.Application.Features.InventoryCounts.GetInventoryCountDetail;
using DinaryPOS.Application.Features.InventoryCounts.GetInventoryCounts;
using DinaryPOS.Application.Features.InventoryCounts.SaveInventoryCount;
using DinaryPOS.Application.Features.Reports.GetMonthlyProfit;
using DinaryPOS.Application.Features.Reports.GetSalesReport;
using DinaryPOS.Application.Features.Sales.CompleteSale;
using DinaryPOS.Application.Features.Users;
using DinaryPOS.Domain.InventoryCounts;
using DinaryPOS.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DinaryPOS.Infrastructure.Tests;

public sealed class InventoryCountIntegrationTests : IAsyncLifetime
{
    private readonly string _tempDir;
    private readonly ServiceProvider _services;

    public InventoryCountIntegrationTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"dinarypos-counts-{Guid.NewGuid():N}");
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
        await _services.GetRequiredService<IDatabaseInitializer>().InitializeAsync();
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
    public async Task PhysicalCountLifecycle_ShouldUpdateOnlyStockAndDashboardInventoryValueWithoutAffectingSalesOrMonthlyProfit()
    {
        var setupAdmin = _services.GetRequiredService<SetupInitialAdminHandler>();
        var adminRes = await setupAdmin.HandleAsync(new SetupInitialAdminRequest(
            FullName: "Rosa Admin",
            Username: "rosa",
            Email: null,
            Password: "Password1!",
            RememberUsername: false));
        Assert.True(adminRes.IsSuccess);

        var quickCreate = _services.GetRequiredService<QuickCreateLookupHandler>();
        var saveProduct = _services.GetRequiredService<SaveProductHandler>();
        var getProducts = _services.GetRequiredService<GetProductsHandler>();
        var completeSale = _services.GetRequiredService<CompleteSaleHandler>();
        var saveCount = _services.GetRequiredService<SaveInventoryCountHandler>();
        var getCounts = _services.GetRequiredService<GetInventoryCountsHandler>();
        var deleteDraft = _services.GetRequiredService<DeleteInventoryCountDraftHandler>();
        var dashboard = _services.GetRequiredService<GetDashboardSummaryHandler>();
        var salesReport = _services.GetRequiredService<GetSalesReportHandler>();
        var monthlyProfit = _services.GetRequiredService<GetMonthlyProfitHandler>();

        var supplier = (await quickCreate.CreateSupplierAsync("Coca-Cola")).Value;

        var p1 = (await saveProduct.CreateAsync(new SaveProductRequest(
            Name: "Coca 600ml",
            Description: null,
            LocationReference: null,
            Barcode: "750105530001",
            CurrentStock: 15m,
            MinStock: 3m,
            MaxStock: null,
            UnitOfMeasureId: Guid.Empty,
            CategoryId: null,
            SupplierId: supplier.Id,
            PurchasePrice: 12m,
            SalePrice: 20m,
            WholesaleMinQuantity: null,
            WholesalePrice: null,
            TaxRate: null,
            SourceImageFilePath: null,
            RemoveExistingImage: false,
            SalesGroupIds: []))).Value;

        var p2 = (await saveProduct.CreateAsync(new SaveProductRequest(
            Name: "Galletas",
            Description: null,
            LocationReference: null,
            Barcode: "750105530002",
            CurrentStock: 5m,
            MinStock: 1m,
            MaxStock: null,
            UnitOfMeasureId: Guid.Empty,
            CategoryId: null,
            SupplierId: supplier.Id,
            PurchasePrice: 10m,
            SalePrice: 18m,
            WholesaleMinQuantity: null,
            WholesalePrice: null,
            TaxRate: null,
            SourceImageFilePath: null,
            RemoveExistingImage: false,
            SalesGroupIds: []))).Value;

        var p3 = (await saveProduct.CreateAsync(new SaveProductRequest(
            Name: "Sin Contar",
            Description: null,
            LocationReference: null,
            Barcode: "750105530003",
            CurrentStock: 8m,
            MinStock: 1m,
            MaxStock: null,
            UnitOfMeasureId: Guid.Empty,
            CategoryId: null,
            SupplierId: null,
            PurchasePrice: 25m,
            SalePrice: 35m,
            WholesaleMinQuantity: null,
            WholesalePrice: null,
            TaxRate: null,
            SourceImageFilePath: null,
            RemoveExistingImage: false,
            SalesGroupIds: []))).Value;

        // Baseline sale (1 Coca -> stock drops to 14; Revenue=$20, Cost=$12, Profit=$8)
        var saleRes = await completeSale.HandleAsync(new CompleteSaleRequest(
            [new(p1, 1m)], 20m, 0m, 0m));
        Assert.True(saleRes.IsSuccess);

        var beforeSalesReport = await salesReport.HandleAsync(new SalesReportFilter());
        var beforeMonthly = await monthlyProfit.HandleAsync();
        var beforeDashboard = await dashboard.HandleAsync(DashboardPeriod.ThisMonth);

        // Inventory before count: Coca 14*$12 ($168) + Galletas 5*$10 ($50) + Sin Contar 8*$25 ($200) = $418
        Assert.Equal(418.00m, beforeDashboard.InventoryValueAtCost);

        // 1. Save a draft (without modifying stock)
        var draftSave = await saveCount.HandleAsync(new SaveInventoryCountRequest(
            InventoryCountId: null,
            Notes: "Conteo refrigerador",
            CompleteNow: false,
            Items: [new SaveInventoryCountItemRequest(p1, 13m)]));
        Assert.True(draftSave.IsSuccess);
        Assert.Equal("#I00001", draftSave.Value.FolioDisplay);
        Assert.Equal(InventoryCountStatus.Draft, draftSave.Value.Status);
        Assert.Single(await getCounts.GetDraftsAsync());

        // Stock must remain 14 while still a draft
        var cocaAfterDraft = (await getProducts.HandleAsync(new ProductFilter(SearchText: "Coca 600ml"))).Single();
        Assert.Equal(14m, cocaAfterDraft.CurrentStock);

        // 2. Complete draft updating p1 -> 13 (-1u = -$12), p2 -> 0 (-5u = -$50), and omitting p3 (stays 8)
        var completeRes = await saveCount.HandleAsync(new SaveInventoryCountRequest(
            InventoryCountId: draftSave.Value.InventoryCountId,
            Notes: "Conteo final bebidas",
            CompleteNow: true,
            Items:
            [
                new SaveInventoryCountItemRequest(p1, 13m),
                new SaveInventoryCountItemRequest(p2, 0m),
            ]));
        Assert.True(completeRes.IsSuccess);
        Assert.Equal(InventoryCountStatus.Completed, completeRes.Value.Status);
        Assert.Equal(-6m, completeRes.Value.NetUnitDifference);
        Assert.Equal(-62.00m, completeRes.Value.TotalCostDifference);

        var afterProducts = (await getProducts.HandleAsync(new ProductFilter())).ToDictionary(p => p.Id);
        Assert.Equal(13m, afterProducts[p1].CurrentStock);
        Assert.Equal(0m, afterProducts[p2].CurrentStock);
        Assert.Equal(8m, afterProducts[p3].CurrentStock); // Untouched!

        // Dashboard Inventory Value updates: 13*$12 ($156) + 0*$10 ($0) + 8*$25 ($200) = $356
        var afterDashboard = await dashboard.HandleAsync(DashboardPeriod.ThisMonth);
        Assert.Equal(356.00m, afterDashboard.InventoryValueAtCost);

        // Sales Report & Monthly Profit remain 100% unchanged
        var afterSalesReport = await salesReport.HandleAsync(new SalesReportFilter());
        var afterMonthly = await monthlyProfit.HandleAsync();
        Assert.Equal(beforeSalesReport.Summary.TotalSold, afterSalesReport.Summary.TotalSold);
        Assert.Equal(beforeSalesReport.Summary.TotalProfit, afterSalesReport.Summary.TotalProfit);
        Assert.Equal(beforeMonthly.Summary.RevenueTotal, afterMonthly.Summary.RevenueTotal);
        Assert.Equal(beforeMonthly.Summary.CostOfGoodsSold, afterMonthly.Summary.CostOfGoodsSold);
        Assert.Equal(beforeMonthly.Summary.NetProfit, afterMonthly.Summary.NetProfit);

        Assert.Empty(await getCounts.GetDraftsAsync());
        var completedSummary = Assert.Single(await getCounts.GetCompletedAsync("bebidas"));
        Assert.Equal(-62.00m, completedSummary.TotalCostDifference);
        Assert.Equal("Rosa Admin", completedSummary.UserName);

        // Verify DeleteDraft blocks completed inventory count
        var deleteCompleted = await deleteDraft.HandleAsync(completedSummary.Id);
        Assert.True(deleteCompleted.IsFailure);
        Assert.Equal("InventoryCount.CannotDeleteCompleted", deleteCompleted.Error.Code);

        // Verify Completed detail remains frozen even after product stock & purchase price change later (e.g. stock -> 20, cost -> $18)
        var p1BeforeChange = (await getProducts.HandleAsync(new ProductFilter(SearchText: "Coca 600ml"))).Single();
        var getById = _services.GetRequiredService<DinaryPOS.Application.Features.Inventory.GetProductById.GetProductByIdHandler>();
        var p1Entity = await getById.HandleAsync(p1BeforeChange.Id);
        Assert.True((await saveProduct.UpdateAsync(p1, new SaveProductRequest(
            Name: p1Entity!.Name,
            Description: null,
            LocationReference: null,
            Barcode: p1Entity.Barcode,
            CurrentStock: 20m,
            MinStock: 3m,
            MaxStock: null,
            UnitOfMeasureId: p1Entity.UnitOfMeasureId,
            CategoryId: null,
            SupplierId: supplier.Id,
            PurchasePrice: 18m,
            SalePrice: 22m,
            WholesaleMinQuantity: null,
            WholesalePrice: null,
            TaxRate: null,
            SourceImageFilePath: null,
            RemoveExistingImage: false,
            SalesGroupIds: []))).IsSuccess);

        var getCountDetail = _services.GetRequiredService<GetInventoryCountDetailHandler>();
        var completedDetailAfterLaterChanges = await getCountDetail.HandleAsync(completedSummary.Id);
        Assert.NotNull(completedDetailAfterLaterChanges);
        var frozenCoca = Assert.Single(completedDetailAfterLaterChanges!.Items, i => i.ProductId == p1);
        Assert.Equal(14m, frozenCoca.PreviousStockSnapshot); // Was 14 at completion (after selling 1 from 15), NOT 20!
        Assert.Equal(13m, frozenCoca.CountedQuantity);
        Assert.Equal(-1m, frozenCoca.Difference);
        Assert.Equal(12.00m, frozenCoca.UnitCostSnapshot);   // Was $12 at completion, NOT $18!
        Assert.Equal(-12.00m, frozenCoca.CostDifference);
    }

    [Fact]
    public async Task DraftDetail_ShouldReflectLiveCatalogAndCompleteDraftHandlerShouldApplyDirectly()
    {
        var saveProduct = _services.GetRequiredService<SaveProductHandler>();
        var getById = _services.GetRequiredService<DinaryPOS.Application.Features.Inventory.GetProductById.GetProductByIdHandler>();
        var saveCount = _services.GetRequiredService<SaveInventoryCountHandler>();
        var getCounts = _services.GetRequiredService<GetInventoryCountsHandler>();
        var completeDraft = _services.GetRequiredService<CompleteInventoryCountDraftHandler>();
        var getProducts = _services.GetRequiredService<GetProductsHandler>();

        var p1 = (await saveProduct.CreateAsync(new SaveProductRequest(
            Name: "Churrumais",
            Description: null,
            LocationReference: null,
            Barcode: "750999",
            CurrentStock: 7m,
            MinStock: 2m,
            MaxStock: null,
            UnitOfMeasureId: Guid.Empty,
            CategoryId: null,
            SupplierId: null,
            PurchasePrice: 15.41m,
            SalePrice: 22m,
            WholesaleMinQuantity: null,
            WholesalePrice: null,
            TaxRate: null,
            SourceImageFilePath: null,
            RemoveExistingImage: false,
            SalesGroupIds: []))).Value;

        var draftRes = await saveCount.HandleAsync(new SaveInventoryCountRequest(
            InventoryCountId: null,
            Notes: "Conteo botanas",
            CompleteNow: false,
            Items: [new SaveInventoryCountItemRequest(p1, 3m)]));
        Assert.True(draftRes.IsSuccess);

        // Live catalog changes while still in Draft: stock -> 10, cost -> $16.00
        var existing = await getById.HandleAsync(p1);
        Assert.True((await saveProduct.UpdateAsync(p1, new SaveProductRequest(
            Name: existing!.Name,
            Description: null,
            LocationReference: null,
            Barcode: existing.Barcode,
            CurrentStock: 10m,
            MinStock: 2m,
            MaxStock: null,
            UnitOfMeasureId: existing.UnitOfMeasureId,
            CategoryId: null,
            SupplierId: null,
            PurchasePrice: 16.00m,
            SalePrice: 22m,
            WholesaleMinQuantity: null,
            WholesalePrice: null,
            TaxRate: null,
            SourceImageFilePath: null,
            RemoveExistingImage: false,
            SalesGroupIds: []))).IsSuccess);

        // Opening draft detail should calculate live difference against 10 and $16.00
        var getCountDetail = _services.GetRequiredService<GetInventoryCountDetailHandler>();
        var liveDraftDetail = await getCountDetail.HandleAsync(draftRes.Value.InventoryCountId);
        Assert.NotNull(liveDraftDetail);
        var liveLine = Assert.Single(liveDraftDetail!.Items);
        Assert.Equal(10m, liveLine.PreviousStockSnapshot);
        Assert.Equal(-7m, liveLine.Difference);
        Assert.Equal(16.00m, liveLine.UnitCostSnapshot);
        Assert.Equal(-112.00m, liveLine.CostDifference);
        Assert.Equal(-112.00m, liveDraftDetail.TotalCostDifference);

        // Complete directly via CompleteInventoryCountDraftHandler
        var completeRes = await completeDraft.HandleAsync(draftRes.Value.InventoryCountId);
        Assert.True(completeRes.IsSuccess);
        Assert.Equal(InventoryCountStatus.Completed, completeRes.Value.Status);
        Assert.Equal(-7m, completeRes.Value.NetUnitDifference);
        Assert.Equal(-112.00m, completeRes.Value.TotalCostDifference);

        var updatedProduct = (await getProducts.HandleAsync(new ProductFilter(SearchText: "Churrumais"))).Single();
        Assert.Equal(3m, updatedProduct.CurrentStock);
    }

    [Fact]
    public async Task CompleteCount_WhenCountedProductWasSoftDeleted_ShouldBlockCompletion()
    {
        var saveProduct = _services.GetRequiredService<SaveProductHandler>();
        var setActive = _services.GetRequiredService<SetProductActiveHandler>();
        var saveCount = _services.GetRequiredService<SaveInventoryCountHandler>();
        var deleteDraft = _services.GetRequiredService<DeleteInventoryCountDraftHandler>();

        var p1 = (await saveProduct.CreateAsync(new SaveProductRequest(
            Name: "Producto Baja",
            Description: null,
            LocationReference: null,
            Barcode: null,
            CurrentStock: 10m,
            MinStock: null,
            MaxStock: null,
            UnitOfMeasureId: Guid.Empty,
            CategoryId: null,
            SupplierId: null,
            PurchasePrice: 5m,
            SalePrice: 10m,
            WholesaleMinQuantity: null,
            WholesalePrice: null,
            TaxRate: null,
            SourceImageFilePath: null,
            RemoveExistingImage: false,
            SalesGroupIds: []))).Value;

        var draft = await saveCount.HandleAsync(new SaveInventoryCountRequest(
            InventoryCountId: null,
            Notes: null,
            CompleteNow: false,
            Items: [new SaveInventoryCountItemRequest(p1, 7m)]));
        Assert.True(draft.IsSuccess);

        Assert.True((await setActive.HandleAsync(p1, false)).IsSuccess);

        var complete = await saveCount.HandleAsync(new SaveInventoryCountRequest(
            InventoryCountId: draft.Value.InventoryCountId,
            Notes: null,
            CompleteNow: true,
            Items: [new SaveInventoryCountItemRequest(p1, 7m)]));
        Assert.True(complete.IsFailure);
        Assert.Equal("InventoryCount.InactiveProduct", complete.Error.Code);

        Assert.True((await deleteDraft.HandleAsync(draft.Value.InventoryCountId)).IsSuccess);
    }

    [Fact]
    public async Task GetInventoryCountCatalog_PaginationSupplierFiltersSearchBarcodeAndLookupByIds_ShouldQuerySqliteCleanly()
    {
        var quickCreate = _services.GetRequiredService<QuickCreateLookupHandler>();
        var saveProduct = _services.GetRequiredService<SaveProductHandler>();
        var setActive = _services.GetRequiredService<SetProductActiveHandler>();

        var supplierA = (await quickCreate.CreateSupplierAsync("Proveedor Alfa")).Value;

        async Task<Guid> CreateProductAsync(string name, string? barcode, Guid? supplierId = null)
        {
            var res = await saveProduct.CreateAsync(new SaveProductRequest(
                Name: name,
                Description: null,
                LocationReference: null,
                Barcode: barcode,
                CurrentStock: 10m,
                MinStock: 2m,
                MaxStock: null,
                UnitOfMeasureId: Guid.Empty,
                CategoryId: null,
                SupplierId: supplierId,
                PurchasePrice: 12m,
                SalePrice: 20m,
                WholesaleMinQuantity: null,
                WholesalePrice: null,
                TaxRate: null,
                SourceImageFilePath: null,
                RemoveExistingImage: false,
                SalesGroupIds: []));
            Assert.True(res.IsSuccess);
            return res.Value;
        }

        var azucar = await CreateProductAsync("Azúcar Morena", "7501-CNT", supplierA.Id);
        var cafe = await CreateProductAsync("Café Molido", "75020001", supplierA.Id);
        var sinProv = await CreateProductAsync("Leche Sin Prov", "75030001", supplierId: null);
        var inactivo = await CreateProductAsync("Inactivo", "75099999", supplierA.Id);
        Assert.True((await setActive.HandleAsync(inactivo, isActive: false)).IsSuccess);

        var getCatalog = _services.GetRequiredService<GetInventoryCountCatalogHandler>();

        // 1. Paging (PageSize = 2 across 3 active products)
        var page1 = await getCatalog.GetPageAsync(new InventoryCountCatalogFilter(), new PageRequest(1, 2));
        Assert.Equal(3, page1.TotalCount);
        Assert.Equal(2, page1.TotalPages);
        Assert.Equal(["Azúcar Morena", "Café Molido"], page1.Items.Select(i => i.Name).ToArray());

        var page2 = await getCatalog.GetPageAsync(new InventoryCountCatalogFilter(), new PageRequest(2, 2));
        Assert.Equal(["Leche Sin Prov"], page2.Items.Select(i => i.Name).ToArray());

        // 2. SupplierId filter & WithoutSupplierOnly filter
        var bySupplier = await getCatalog.GetPageAsync(new InventoryCountCatalogFilter(SupplierId: supplierA.Id), new PageRequest(1, 25));
        Assert.Equal(2, bySupplier.TotalCount);

        var withoutSupplier = await getCatalog.GetPageAsync(new InventoryCountCatalogFilter(WithoutSupplierOnly: true), new PageRequest(1, 25));
        Assert.Equal(sinProv, Assert.Single(withoutSupplier.Items).Id);

        // 3. Accent-insensitive search
        var search = await getCatalog.GetPageAsync(new InventoryCountCatalogFilter(SearchText: "azucar"), new PageRequest(1, 25));
        Assert.Equal(azucar, Assert.Single(search.Items).Id);

        // 4. Barcode lookup (exact, case-insensitive, ignores inactive)
        var exact = await getCatalog.FindByBarcodeAsync("7501-CNT");
        Assert.NotNull(exact);
        Assert.Equal(azucar, exact.Id);

        var caseInsensitive = await getCatalog.FindByBarcodeAsync("7501-cnt");
        Assert.NotNull(caseInsensitive);
        Assert.Equal(azucar, caseInsensitive.Id);

        Assert.Null(await getCatalog.FindByBarcodeAsync("75099999"));

        // 5. GetByIdsAsync returns only active products
        var byIds = await getCatalog.GetByIdsAsync([azucar, cafe, sinProv, inactivo]);
        Assert.Equal(3, byIds.Count);
        Assert.True(byIds.ContainsKey(azucar));
        Assert.True(byIds.ContainsKey(cafe));
        Assert.True(byIds.ContainsKey(sinProv));
        Assert.False(byIds.ContainsKey(inactivo));
    }

    [Fact]
    public async Task GetCompletedPage_SqlAggregatesPaginationAndAccentInsensitiveSearch_ShouldQuerySqliteCleanly()
    {
        var saveProduct = _services.GetRequiredService<SaveProductHandler>();
        var saveCount = _services.GetRequiredService<SaveInventoryCountHandler>();
        var getCounts = _services.GetRequiredService<GetInventoryCountsHandler>();

        async Task<Guid> MakeProdAsync(string name, decimal stock)
            => (await saveProduct.CreateAsync(new SaveProductRequest(
                Name: name,
                Description: null,
                LocationReference: null,
                Barcode: null,
                CurrentStock: stock,
                MinStock: 1m,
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
                SalesGroupIds: []))).Value;

        var prodA = await MakeProdAsync("Arroz", 5m);
        var prodB = await MakeProdAsync("Frijol", 10m);

        // #I00001: prodA adjusted (5 -> 7), prodB unchanged (10 -> 10) => ItemsCount = 2, AdjustedItemsCount = 1
        Assert.True((await saveCount.HandleAsync(new SaveInventoryCountRequest(
            null,
            "Pasillo lácteos",
            CompleteNow: true,
            [
                new SaveInventoryCountItemRequest(prodA, 7m),
                new SaveInventoryCountItemRequest(prodB, 10m),
            ]))).IsSuccess);

        // #I00002 & #I00003
        Assert.True((await saveCount.HandleAsync(new SaveInventoryCountRequest(
            null, "Conteo almacén", CompleteNow: true, [new SaveInventoryCountItemRequest(prodA, 7m)]))).IsSuccess);
        Assert.True((await saveCount.HandleAsync(new SaveInventoryCountRequest(
            null, "Cierre viernes", CompleteNow: true, [new SaveInventoryCountItemRequest(prodB, 12m)]))).IsSuccess);

        var page1 = await getCounts.GetCompletedPageAsync(new PageRequest(1, 2));
        Assert.Equal(3, page1.TotalCount);
        Assert.Equal(["#I00003", "#I00002"], page1.Items.Select(x => x.FolioDisplay).ToArray());

        var page2 = await getCounts.GetCompletedPageAsync(new PageRequest(2, 2));
        var firstCount = Assert.Single(page2.Items);
        Assert.Equal("#I00001", firstCount.FolioDisplay);
        Assert.Equal(2, firstCount.ItemsCount);
        Assert.Equal(1, firstCount.AdjustedItemsCount);

        var searchLacteos = await getCounts.GetCompletedPageAsync(new PageRequest(1, 10), searchText: "lacteos");
        Assert.Equal("#I00001", Assert.Single(searchLacteos.Items).FolioDisplay);

        var searchAlmacen = await getCounts.GetCompletedPageAsync(new PageRequest(1, 10), searchText: "almacen");
        Assert.Equal("#I00002", Assert.Single(searchAlmacen.Items).FolioDisplay);
    }
}
