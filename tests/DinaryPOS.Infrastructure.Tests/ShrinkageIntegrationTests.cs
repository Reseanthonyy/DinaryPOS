using DinaryPOS.Application;
using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Features.Inventory.GetProductById;
using DinaryPOS.Application.Features.Inventory.SaveProduct;
using DinaryPOS.Application.Features.Inventory.SetProductActive;
using DinaryPOS.Application.Features.Purchases.SavePurchase;
using DinaryPOS.Application.Features.Sales.CompleteSale;
using DinaryPOS.Application.Features.Shrinkage.DeleteShrinkageDraft;
using DinaryPOS.Application.Features.Shrinkage.GetShrinkages;
using DinaryPOS.Application.Features.Shrinkage.SaveShrinkage;
using DinaryPOS.Application.Features.Suppliers.SaveSupplier;
using DinaryPOS.Domain.Shrinkage;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DinaryPOS.Infrastructure.Tests;

public sealed class ShrinkageIntegrationTests : IAsyncLifetime
{
    private readonly string _tempDir;
    private readonly ServiceProvider _services;

    public ShrinkageIntegrationTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"dinarypos-shrinkage-tests-{Guid.NewGuid():N}");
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
    public async Task DraftLifecycle_EditAndComplete_ShouldFloorStockAtZeroAndFreezeCostSnapshot()
    {
        var saveSupplier = _services.GetRequiredService<SaveSupplierHandler>();
        var supplier = await saveSupplier.CreateAsync(new SaveSupplierRequest("Lala", "Ana", "555", null, null));
        Assert.True(supplier.IsSuccess);

        var p1 = await CreateProductAsync("Leche entera", 2m, 18.50m, 26.00m, supplier.Value);
        var p2 = await CreateProductAsync("Crema ácida", 10m, 25.00m, 34.00m, supplier.Value);

        var saveShrinkage = _services.GetRequiredService<SaveShrinkageHandler>();
        var getShrinkages = _services.GetRequiredService<GetShrinkagesHandler>();
        var getProduct = _services.GetRequiredService<GetProductByIdHandler>();

        // 1. Save draft (does NOT touch stock)
        var draftResult = await saveShrinkage.HandleAsync(new SaveShrinkageRequest(
            ShrinkageId: null,
            CompleteNow: false,
            Items: [new SaveShrinkageItemRequest(p1, 1m)]));

        Assert.True(draftResult.IsSuccess);
        Assert.Equal(ShrinkageStatus.Draft, draftResult.Value.Status);
        Assert.Equal("#M00001", draftResult.Value.FolioDisplay);
        Assert.Equal(2m, (await getProduct.HandleAsync(p1))!.CurrentStock);

        // 2. Edit draft and complete (p1 loses 3 units when stock is 2 -> floors at 0; p2 loses 2 -> stock 8)
        var completeResult = await saveShrinkage.HandleAsync(new SaveShrinkageRequest(
            ShrinkageId: draftResult.Value.ShrinkageId,
            CompleteNow: true,
            Items:
            [
                new SaveShrinkageItemRequest(p1, 3m),
                new SaveShrinkageItemRequest(p2, 2m),
            ]));

        Assert.True(completeResult.IsSuccess);
        Assert.Equal(ShrinkageStatus.Completed, completeResult.Value.Status);
        Assert.Equal(5m, completeResult.Value.TotalUnits);
        Assert.Equal(105.50m, completeResult.Value.TotalCostLoss); // (3 * 18.50) + (2 * 25.00)

        var p1After = await getProduct.HandleAsync(p1);
        var p2After = await getProduct.HandleAsync(p2);
        Assert.Equal(0m, p1After!.CurrentStock);
        Assert.Equal(8m, p2After!.CurrentStock);

        var detail = await getShrinkages.GetDetailAsync(completeResult.Value.ShrinkageId);
        Assert.NotNull(detail);
        var item1 = detail!.Items.First(i => i.ProductId == p1);
        Assert.Equal(2m, item1.PreviousStockSnapshot);
        Assert.Equal(2m, item1.ActualStockDeducted);
        Assert.Equal("Lala", item1.SupplierNameSnapshot);
        Assert.Equal(55.50m, item1.TotalCostLoss);

        // Drafts list should now be empty; completed list has #M00001
        Assert.Empty(await getShrinkages.GetDraftsAsync());
        Assert.Single(await getShrinkages.GetCompletedAsync());
    }

    [Fact]
    public async Task SoftDeletedProductInDraft_ShouldBlockCompletionAndDeleteDraftWorks()
    {
        var p1 = await CreateProductAsync("Pan dulce", 5m, 8m, 14m);
        var saveShrinkage = _services.GetRequiredService<SaveShrinkageHandler>();
        var setActive = _services.GetRequiredService<SetProductActiveHandler>();
        var deleteDraft = _services.GetRequiredService<DeleteShrinkageDraftHandler>();

        var draft = await saveShrinkage.HandleAsync(new SaveShrinkageRequest(
            ShrinkageId: null,
            CompleteNow: false,
            Items: [new SaveShrinkageItemRequest(p1, 2m)]));
        Assert.True(draft.IsSuccess);

        await setActive.HandleAsync(p1, isActive: false);

        var blocked = await saveShrinkage.HandleAsync(new SaveShrinkageRequest(
            ShrinkageId: draft.Value.ShrinkageId,
            CompleteNow: true,
            Items: [new SaveShrinkageItemRequest(p1, 2m)]));
        Assert.True(blocked.IsFailure);
        Assert.Equal("Shrinkage.InactiveProduct", blocked.Error.Code);

        var deleted = await deleteDraft.HandleAsync(draft.Value.ShrinkageId);
        Assert.True(deleted.IsSuccess);
    }

    [Fact]
    public async Task InterleavedPosSaleAndPurchaseDuringDraftShrinkage_ShouldApplyZeroFloorAndFreezeLiveCost()
    {
        // P1 starts with stock 5 @ $10.00; draft shrinkage for 3 units.
        // While draft is open: POS sells 4 (stock -> 1), Purchase buys 10 @ $20 with averaging (stock -> 11, avg cost -> (1*10 + 10*20)/11 = 19.09), then POS sells 10 (stock -> 1).
        // Completing shrinkage of 3 floors stock at 0 (ActualStockDeducted = 1) and freezes UnitCost = $19.09!
        var p1 = await CreateProductAsync("Queso panela", 5m, 10m, 25m);
        var p2 = await CreateProductAsync("Galletas", 1m, 8m, 14m);

        var saveShrinkage = _services.GetRequiredService<SaveShrinkageHandler>();
        var completeSale = _services.GetRequiredService<CompleteSaleHandler>();
        var savePurchase = _services.GetRequiredService<SavePurchaseHandler>();
        var getShrinkages = _services.GetRequiredService<GetShrinkagesHandler>();
        var getProduct = _services.GetRequiredService<GetProductByIdHandler>();
        var deleteDraft = _services.GetRequiredService<DeleteShrinkageDraftHandler>();

        var draft = await saveShrinkage.HandleAsync(new SaveShrinkageRequest(
            null,
            CompleteNow: false,
            Items: [new SaveShrinkageItemRequest(p1, 3m)]));
        Assert.True(draft.IsSuccess);

        // Interleaved POS sale pushes p1 down to 1 and p2 into negative (-2)
        var sale1 = await completeSale.HandleAsync(new CompleteSaleRequest(
            Items: [new CompleteSaleItemRequest(p1, 4m), new CompleteSaleItemRequest(p2, 3m)],
            CashAmount: 150m,
            CardAmount: 0m,
            TransferAmount: 0m));
        Assert.True(sale1.IsSuccess);

        // Interleaved purchase updates p1 cost to weighted average: ((1*10)+(10*20))/11 = 19.09
        var purchase = await savePurchase.HandleAsync(new SavePurchaseRequest(
            null,
            null,
            null,
            AveragePurchasePrice: true,
            CompleteNow: true,
            Items: [new SavePurchaseItemRequest(p1, 10m, 0m, true, 20m, 28m)]));
        Assert.True(purchase.IsSuccess);

        // Another POS sale brings p1 back down to 1 before shrinkage completes
        var sale2 = await completeSale.HandleAsync(new CompleteSaleRequest(
            Items: [new CompleteSaleItemRequest(p1, 10m)],
            CashAmount: 280m,
            CardAmount: 0m,
            TransferAmount: 0m));
        Assert.True(sale2.IsSuccess);
        Assert.Equal(1m, (await getProduct.HandleAsync(p1))!.CurrentStock);
        Assert.Equal(-2m, (await getProduct.HandleAsync(p2))!.CurrentStock);

        // Complete shrinkage including p1 (3 units, stock 1) and p2 (2 units, stock -2)
        var completed = await saveShrinkage.HandleAsync(new SaveShrinkageRequest(
            draft.Value.ShrinkageId,
            CompleteNow: true,
            Items:
            [
                new SaveShrinkageItemRequest(p1, 3m),
                new SaveShrinkageItemRequest(p2, 2m),
            ]));
        Assert.True(completed.IsSuccess);
        Assert.Equal("#M00001", completed.Value.FolioDisplay);

        // Verify p1 floored to 0, p2 stayed at -2 (no phantom stock added!)
        Assert.Equal(0m, (await getProduct.HandleAsync(p1))!.CurrentStock);
        Assert.Equal(-2m, (await getProduct.HandleAsync(p2))!.CurrentStock);

        var detail = await getShrinkages.GetDetailAsync(completed.Value.ShrinkageId);
        Assert.NotNull(detail);
        var p1Item = detail!.Items.First(i => i.ProductId == p1);
        var p2Item = detail.Items.First(i => i.ProductId == p2);
        Assert.Equal(19.09m, p1Item.UnitCostSnapshot);
        Assert.Equal(1m, p1Item.ActualStockDeducted);
        Assert.Equal(-2m, p2Item.PreviousStockSnapshot);
        Assert.Equal(0m, p2Item.ActualStockDeducted);

        // Completed shrinkage cannot be deleted
        var cannotDelete = await deleteDraft.HandleAsync(completed.Value.ShrinkageId);
        Assert.True(cannotDelete.IsFailure);
        Assert.Equal("Shrinkage.CannotDeleteCompleted", cannotDelete.Error.Code);

        // Search and inverted range checks
        Assert.Single(await getShrinkages.GetCompletedAsync(searchText: "panela"));
        Assert.Empty(await getShrinkages.GetCompletedAsync(
            fromUtc: DateTimeOffset.UtcNow.AddDays(1),
            toUtc: DateTimeOffset.UtcNow.AddDays(-1)));
    }
}
