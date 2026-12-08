using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Features.Inventory.GetProducts;
using DinaryPOS.Application.Features.Shrinkage.DeleteShrinkageDraft;
using DinaryPOS.Application.Features.Shrinkage.GetShrinkages;
using DinaryPOS.Application.Features.Shrinkage.SaveShrinkage;
using DinaryPOS.Application.Features.Suppliers.GetSuppliers;
using DinaryPOS.Desktop.Features.Shrinkage;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Inventory;
using DinaryPOS.Domain.Shrinkage;
using Xunit;

namespace DinaryPOS.Desktop.Tests;

public sealed class ShrinkageHubViewModelTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 18, 0, 0, TimeSpan.Zero);

    private sealed class FakeShrinkageRepository : IShrinkageRepository
    {
        private readonly FakeInventoryRepository _inventory;
        private long _nextFolio = 1;
        public List<Shrinkage> StoredShrinkages { get; } = [];

        public FakeShrinkageRepository(FakeInventoryRepository inventory)
        {
            _inventory = inventory;
        }

        public Task<IReadOnlyList<ShrinkageSummaryDto>> GetShrinkagesAsync(
            ShrinkageStatus status,
            DateTimeOffset? fromUtc = null,
            DateTimeOffset? toUtc = null,
            string? searchText = null,
            CancellationToken cancellationToken = default)
        {
            var rows = StoredShrinkages
                .Where(s => s.Status == status)
                .Select(s => new ShrinkageSummaryDto(
                    s.Id,
                    s.Folio,
                    s.FolioDisplay,
                    s.Status,
                    s.CreatedAtUtc,
                    s.UpdatedAtUtc,
                    s.CompletedAtUtc,
                    s.Items.Count,
                    s.TotalUnits,
                    s.TotalCostLoss,
                    s.TotalSaleValueLoss))
                .ToList();

            return Task.FromResult<IReadOnlyList<ShrinkageSummaryDto>>(rows);
        }

        public Task<ShrinkageDetailDto?> GetShrinkageDetailAsync(Guid shrinkageId, CancellationToken cancellationToken = default)
        {
            var s = StoredShrinkages.FirstOrDefault(x => x.Id == shrinkageId);
            if (s is null)
            {
                return Task.FromResult<ShrinkageDetailDto?>(null);
            }

            var items = s.Items.Select(i => new ShrinkageDetailItemDto(
                i.Id,
                i.ProductId,
                i.ProductName,
                i.BarcodeSnapshot,
                i.SupplierNameSnapshot,
                i.UnitSymbol,
                i.Quantity,
                i.UnitCostSnapshot,
                i.UnitSalePriceSnapshot,
                i.TotalCostLoss,
                i.TotalSaleValueLoss,
                i.PreviousStockSnapshot,
                i.ActualStockDeducted,
                IsProductActive: true)).ToList();

            return Task.FromResult<ShrinkageDetailDto?>(new ShrinkageDetailDto(
                s.Id,
                s.Folio,
                s.FolioDisplay,
                s.Status,
                s.CreatedAtUtc,
                s.UpdatedAtUtc,
                s.CompletedAtUtc,
                s.TotalUnits,
                s.TotalCostLoss,
                s.TotalSaleValueLoss,
                items));
        }

        public Task<Result<SavedShrinkageDto>> SaveShrinkageAsync(
            SaveShrinkageRequest request,
            DateTimeOffset utcNow,
            CancellationToken cancellationToken = default)
        {
            var drafts = new List<ShrinkageItemDraft>();
            foreach (var item in request.Items)
            {
                var product = _inventory.Products.First(p => p.Id == item.ProductId);
                drafts.Add(new ShrinkageItemDraft(
                    product.Id,
                    product.Name,
                    product.Barcode,
                    null,
                    "pz",
                    item.Quantity,
                    product.PurchasePrice ?? 0m,
                    product.SalePrice));
            }

            Shrinkage target;
            if (request.ShrinkageId.HasValue)
            {
                target = StoredShrinkages.First(s => s.Id == request.ShrinkageId.Value);
                target.UpdateDraft(drafts, utcNow);
            }
            else
            {
                target = Shrinkage.CreateDraft(_nextFolio++, drafts, utcNow).Value;
                StoredShrinkages.Add(target);
            }

            if (request.CompleteNow)
            {
                foreach (var item in target.Items)
                {
                    var product = _inventory.Products.First(p => p.Id == item.ProductId);
                    var prev = product.CurrentStock;
                    var deduction = ShrinkageStockCalculator.ComputeStockDeduction(prev, item.Quantity);
                    item.ApplyCompletionSnapshot(prev, deduction, product.PurchasePrice ?? 0m, product.SalePrice);
                    if (deduction > 0m)
                    {
                        product.AdjustStockBy(-deduction, utcNow);
                    }
                }

                target.Complete(utcNow);
            }

            return Task.FromResult(Result.Success(new SavedShrinkageDto(
                target.Id,
                target.Folio,
                target.FolioDisplay,
                target.Status,
                target.TotalUnits,
                target.TotalCostLoss)));
        }

        public Task<Result> DeleteDraftAsync(Guid shrinkageId, CancellationToken cancellationToken = default)
        {
            StoredShrinkages.RemoveAll(s => s.Id == shrinkageId && s.Status == ShrinkageStatus.Draft);
            return Task.FromResult(Result.Success());
        }
    }

    private static Product MakeProduct(
        string name,
        string? barcode,
        decimal stock,
        decimal cost,
        decimal price,
        Guid? supplierId = null)
        => Product.Create(
            new ProductData(
                Name: name,
                Description: null,
                LocationReference: null,
                Barcode: barcode,
                CurrentStock: stock,
                MinStock: 2m,
                MaxStock: null,
                UnitOfMeasureId: FakeInventoryRepository.DefaultUnitId,
                CategoryId: null,
                SupplierId: supplierId,
                PurchasePrice: cost,
                SalePrice: price,
                WholesaleMinQuantity: null,
                WholesalePrice: null,
                TaxRate: null,
                ImagePath: null),
            Now).Value;

    private static (
        ShrinkageHubViewModel Hub,
        ShrinkageCreateViewModel Create,
        FakeInventoryRepository Inventory,
        FakeSupplierRepository Suppliers,
        FakeShrinkageRepository Repo,
        FakeToastService Toast) CreateHarness()
    {
        var inventory = new FakeInventoryRepository();
        var suppliers = new FakeSupplierRepository();
        var repo = new FakeShrinkageRepository(inventory);
        var toast = new FakeToastService();

        var getProducts = new GetProductsHandler(inventory, new FakeProductImageStorage());
        var getSuppliers = new GetSuppliersHandler(suppliers);
        var getShrinkages = new GetShrinkagesHandler(repo);
        var saveShrinkage = new SaveShrinkageHandler(repo, TimeProvider.System);
        var deleteDraft = new DeleteShrinkageDraftHandler(repo);

        var drafts = new ShrinkageDraftsViewModel(getShrinkages, deleteDraft, toast);
        var create = new ShrinkageCreateViewModel(getProducts, getSuppliers, getShrinkages, saveShrinkage, toast);
        var completed = new CompletedShrinkagesViewModel(getShrinkages, TimeProvider.System, toast);
        var hub = new ShrinkageHubViewModel(drafts, create, completed);

        return (hub, create, inventory, suppliers, repo, toast);
    }

    [Fact]
    public async Task BarcodeScan_ShouldIncrementQuantityByOneAndClearSearchBox()
    {
        var (_, create, inventory, _, _, _) = CreateHarness();
        var p1 = MakeProduct("Leche Lala", "75010203", 10m, 20m, 28m);
        inventory.Products.Add(p1);

        await create.LoadNewAsync();
        create.SearchText = "75010203";

        var scanned = create.TryProcessBarcodeScan();

        Assert.True(scanned);
        Assert.Equal(string.Empty, create.SearchText);
        var row = Assert.Single(create.VisibleRows);
        Assert.Equal(1m, row.ParsedQuantityOrZero);
        Assert.True(row.IsQuantityModified);
        Assert.True(create.HasUnsavedChanges);

        // Repeated scans increment 1 -> 2 -> 3; unknown barcode returns false
        create.SearchText = "75010203";
        Assert.True(create.TryProcessBarcodeScan());
        create.SearchText = "75010203";
        Assert.True(create.TryProcessBarcodeScan());
        Assert.Equal(3m, row.ParsedQuantityOrZero);

        create.SearchText = "NO-EXISTE";
        Assert.False(create.TryProcessBarcodeScan());
    }

    [Fact]
    public async Task LiveSyncOnReturnAndSilentAutoSaveOnClose_ShouldPreserveEditsAndSaveDraft()
    {
        var (hub, create, inventory, _, repo, _) = CreateHarness();
        var p1 = MakeProduct("Yogurt", "111", 8m, 12m, 18m);
        var p2 = MakeProduct("Jugo", "222", 5m, 15m, 22m);
        inventory.Products.Add(p1);
        inventory.Products.Add(p2);

        await create.LoadNewAsync();
        create.SearchText = "111";
        Assert.True(create.TryProcessBarcodeScan());

        // Simulate switching to Create mode in hub and selling 3 units in POS while away
        hub.IsCreatingShrinkage = true;
        p1.AdjustStockBy(-3m, Now);

        // Returning to Shrinkage refreshes catalog stock in-place without losing captured qty
        hub.OnNavigatedTo();
        await Task.Delay(30);

        var p1Row = Assert.Single(create.VisibleRows, r => r.ProductId == p1.Id);
        Assert.Equal("5 pz", p1Row.StockDisplay);
        Assert.Equal(1m, p1Row.ParsedQuantityOrZero);

        // Closing window triggers silent auto-save draft
        Assert.True(hub.HasPendingAutoSaveDraft);
        await hub.AutoSavePendingDraftAsync();

        var saved = Assert.Single(repo.StoredShrinkages);
        Assert.Equal(ShrinkageStatus.Draft, saved.Status);
        Assert.False(create.HasUnsavedChanges);

        // Editing saved draft should default ShowOnlyCaptured = true
        await create.LoadDraftAsync(saved.Id);
        Assert.True(create.ShowOnlyCaptured);
        var editedRow = Assert.Single(create.VisibleRows);
        Assert.Equal(p1.Id, editedRow.ProductId);
    }

    [Fact]
    public async Task GoBack_WithUnsavedChanges_ShouldPromptAndRespectDiscardOrSave()
    {
        var (_, create, inventory, _, repo, _) = CreateHarness();
        var p1 = MakeProduct("Refresco", "999", 6m, 10m, 16m);
        inventory.Products.Add(p1);

        var returned = false;
        create.BackRequested += (_, _) => returned = true;

        await create.LoadNewAsync();
        create.VisibleRows.Single().QuantityText = "2";

        create.GoBackCommand.Execute(null);
        Assert.True(create.IsUnsavedBackConfirmOpen);
        Assert.False(returned);

        create.DiscardAndGoBackCommand.Execute(null);
        Assert.False(create.IsUnsavedBackConfirmOpen);
        Assert.True(returned);
        Assert.Empty(repo.StoredShrinkages);
    }

    [Fact]
    public async Task CompleteShrinkage_ExceedingStockOrZeroCost_ShouldPromptPreventivelyAndAllowCancelOrConfirm()
    {
        var (_, create, inventory, _, repo, _) = CreateHarness();
        var pExceed = MakeProduct("Yogurt", "101", stock: 5m, cost: 15m, price: 22m);
        var pFree = MakeProduct("Muestra", "102", stock: 10m, cost: 0m, price: 10m);
        inventory.Products.Add(pExceed);
        inventory.Products.Add(pFree);

        await create.LoadNewAsync();
        create.VisibleRows.First(r => r.ProductId == pExceed.Id).QuantityText = "20";
        create.VisibleRows.First(r => r.ProductId == pFree.Id).QuantityText = "1";

        await create.CompleteShrinkageCommand.ExecuteAsync(null);

        Assert.True(create.IsCompleteWarningOpen);
        Assert.Contains("supera existencias", create.CompleteWarningMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("$0.00", create.CompleteWarningMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(repo.StoredShrinkages);

        // Cancel allows review/correction
        create.CancelCompleteWarningCommand.Execute(null);
        Assert.False(create.IsCompleteWarningOpen);
        Assert.Empty(repo.StoredShrinkages);

        // Confirm completes and moves stock to floor 0
        await create.ConfirmCompleteWithWarningCommand.ExecuteAsync(null);
        Assert.False(create.IsCompleteWarningOpen);
        Assert.Single(repo.StoredShrinkages);
        Assert.Equal(0m, pExceed.CurrentStock);
        Assert.Equal(9m, pFree.CurrentStock);
    }

    [Fact]
    public async Task BarcodeScanWithActiveSupplierFilter_ShouldResetToAllSuppliersAndShowRow()
    {
        var (_, create, inventory, suppliers, _, _) = CreateHarness();
        var lala = new SupplierListItemDto(Guid.CreateVersion7(), "Lala", null, null, null, null, 1);
        var bimbo = new SupplierListItemDto(Guid.CreateVersion7(), "Bimbo", null, null, null, null, 1);
        suppliers.Suppliers.Add(lala);
        suppliers.Suppliers.Add(bimbo);

        var pLala = MakeProduct("Leche", "111", 5m, 18m, 25m, lala.Id);
        var pBimbo = MakeProduct("Mantecadas", "222", 6m, 14m, 22m, bimbo.Id);
        inventory.Products.Add(pLala);
        inventory.Products.Add(pBimbo);

        await create.LoadNewAsync();

        // Filter by Lala -> only Leche is visible
        create.SelectedSupplierFilter = create.SupplierFilterOptions.First(o => o.Id == lala.Id);
        Assert.Single(create.VisibleRows);

        // Scan Bimbo barcode -> increments +1 AND switches supplier filter to "Todos los proveedores" so it's visible
        create.SearchText = "222";
        Assert.True(create.TryProcessBarcodeScan());
        Assert.Null(create.SelectedSupplierFilter?.Id);
        Assert.Equal(2, create.VisibleRows.Count);
        Assert.Equal(1m, create.VisibleRows.First(r => r.ProductId == pBimbo.Id).ParsedQuantityOrZero);
    }

    [Fact]
    public async Task InvalidInputBulkDecimalsAndSoftDeletedProduct_ShouldValidateProperly()
    {
        var (hub, create, inventory, _, repo, toast) = CreateHarness();
        var p1 = MakeProduct("Queso granel", "333", 4m, 90m, 130m);
        inventory.Products.Add(p1);

        await create.LoadNewAsync();
        hub.IsCreatingShrinkage = true;
        var row = create.VisibleRows.Single();

        // Invalid text & negative number block save cleanly
        row.QuantityText = "abc";
        await create.SaveDraftCommand.ExecuteAsync(null);
        Assert.True(toast.IsError);
        Assert.Empty(repo.StoredShrinkages);

        row.QuantityText = "-2";
        await create.SaveDraftCommand.ExecuteAsync(null);
        Assert.True(toast.IsError);
        Assert.Empty(repo.StoredShrinkages);

        // Bulk decimal succeeds on SaveDraft, then soft-delete blocks Complete until set to 0
        row.QuantityText = "0.75";
        Assert.Equal(67.50m, row.EstimatedCostLoss);

        p1.Deactivate(Now.AddMinutes(5));
        hub.OnNavigatedTo();
        await Task.Delay(30);

        Assert.True(row.IsDeletedProduct);
        await create.CompleteShrinkageCommand.ExecuteAsync(null);
        Assert.True(toast.IsError);
        Assert.False(create.IsCompleteWarningOpen);
        Assert.Empty(repo.StoredShrinkages);
    }
}
