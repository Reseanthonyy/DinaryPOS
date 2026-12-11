using DinaryPOS.Application;
using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Abstractions.Security;
using DinaryPOS.Application.Features.Dashboard.GetDashboardSummary;
using DinaryPOS.Application.Features.Inventory.GetProducts;
using DinaryPOS.Application.Features.Inventory.QuickCreateLookup;
using DinaryPOS.Application.Features.Inventory.SaveProduct;
using DinaryPOS.Application.Features.Inventory.SetProductActive;
using DinaryPOS.Application.Features.InventoryCounts.DeleteInventoryCountDraft;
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
            RememberSession: false));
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
}
