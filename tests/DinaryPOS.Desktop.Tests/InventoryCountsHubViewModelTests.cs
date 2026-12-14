using DinaryPOS.Application.Features.Inventory.GetProducts;
using DinaryPOS.Application.Features.InventoryCounts.CompleteInventoryCountDraft;
using DinaryPOS.Application.Features.InventoryCounts.DeleteInventoryCountDraft;
using DinaryPOS.Application.Features.InventoryCounts.GetInventoryCountCatalog;
using DinaryPOS.Application.Features.InventoryCounts.GetInventoryCountDetail;
using DinaryPOS.Application.Features.InventoryCounts.GetInventoryCounts;
using DinaryPOS.Application.Features.InventoryCounts.SaveInventoryCount;
using DinaryPOS.Application.Features.Suppliers.GetSuppliers;
using DinaryPOS.Desktop.Features.InventoryCounts;
using DinaryPOS.Domain.Inventory;
using Xunit;

namespace DinaryPOS.Desktop.Tests;

public sealed class InventoryCountsHubViewModelTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 15, 0, 0, TimeSpan.Zero);

    private static Product MakeProduct(
        string name,
        string? barcode,
        decimal stock,
        decimal? purchasePrice,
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
                PurchasePrice: purchasePrice,
                SalePrice: 20m,
                WholesaleMinQuantity: null,
                WholesalePrice: null,
                TaxRate: null,
                ImagePath: null),
            Now).Value;

    private static (
        InventoryCountsHubViewModel Hub,
        InventoryCountDraftsViewModel Drafts,
        InventoryCountCreateViewModel Create,
        CompletedInventoryCountsViewModel Completed,
        FakeInventoryRepository InventoryRepo,
        FakeSupplierRepository SupplierRepo,
        FakeInventoryCountRepository CountRepo,
        FakeToastService Toast) CreateHarness()
    {
        var inventoryRepo = new FakeInventoryRepository();
        var supplierRepo = new FakeSupplierRepository();
        var countRepo = new FakeInventoryCountRepository(inventoryRepo);
        var toast = new FakeToastService();

        var getCatalog = new GetInventoryCountCatalogHandler(countRepo);
        var getSuppliers = new GetSuppliersHandler(supplierRepo);
        var getCounts = new GetInventoryCountsHandler(countRepo);
        var getCountDetail = new GetInventoryCountDetailHandler(countRepo);
        var saveCount = new SaveInventoryCountHandler(countRepo, TimeProvider.System);
        var completeDraft = new CompleteInventoryCountDraftHandler(countRepo, TimeProvider.System);
        var deleteDraft = new DeleteInventoryCountDraftHandler(countRepo);

        var drafts = new InventoryCountDraftsViewModel(getCounts, getCountDetail, completeDraft, deleteDraft, toast);
        var create = new InventoryCountCreateViewModel(getCatalog, getSuppliers, getCountDetail, saveCount, toast);
        var completed = new CompletedInventoryCountsViewModel(getCounts, getCountDetail);
        var hub = new InventoryCountsHubViewModel(drafts, create, completed);

        return (hub, drafts, create, completed, inventoryRepo, supplierRepo, countRepo, toast);
    }

    [Fact]
    public async Task Create_PaginationSupplierFilterBarcodeScanAndLiveSync_ShouldPreserveCountsAcrossPages()
    {
        var (hub, drafts, create, _, inventoryRepo, supplierRepo, countRepo, toast) = CreateHarness();

        var bimboId = Guid.CreateVersion7();
        supplierRepo.Suppliers.Add(new SupplierListItemDto(bimboId, "Bimbo", null, null, null, null, 30));

        for (var i = 1; i <= 30; i++)
        {
            inventoryRepo.Products.Add(MakeProduct(
                $"Pan {i:00}",
                $"75020{i:0000}",
                stock: 10m,
                purchasePrice: 12m,
                supplierId: i <= 28 ? bimboId : null));
        }

        drafts.NewCountCommand.Execute(null);
        await create.LoadNewAsync();

        Assert.True(hub.IsCreatingCount);
        Assert.False(hub.ShowTabStrip);
        Assert.Equal(25, create.VisibleRows.Count);
        Assert.Equal(2, create.Pagination.TotalPages);

        // Count row 1 explicitly to 0 and scan row 30 (originally on page 2!) -> shows ONLY Pan 30 without toast
        create.VisibleRows[0].CountText = "0";
        Assert.True(create.VisibleRows[0].IsCounted);
        Assert.Equal("-10", create.VisibleRows[0].DifferenceText);

        create.ToggleSearchModeCommand.Execute(null);
        Assert.True(create.IsBarcodeScannerMode);
        await create.SubmitScannedBarcodeAsync("750200030");
        Assert.Null(toast.Message);
        Assert.True(create.IsScannerFocusedView);
        Assert.False(create.HasPaginationResults);

        var pan30 = Assert.Single(create.VisibleRows);
        Assert.Equal("Pan 30", pan30.Name);
        Assert.True(pan30.IsLastScanned);
        Assert.Equal("1", pan30.CountText);
        Assert.Equal("-9", pan30.DifferenceText);

        // Return to Lupa -> restores catalog on page 1 in alphabetical order, and page 2 keeps Pan 30's count
        create.ToggleSearchModeCommand.Execute(null);
        Assert.False(create.IsScannerFocusedView);
        Assert.Equal(25, create.VisibleRows.Count);
        Assert.Equal("Pan 01", create.VisibleRows[0].Name);

        create.Pagination.NextPageCommand.Execute(null);
        var page2Pan30 = Assert.Single(create.VisibleRows, r => r.Name == "Pan 30");
        Assert.Equal("1", page2Pan30.CountText);
        Assert.True(page2Pan30.IsLastScanned);

        // Filter by "Sin proveedor" (only Pan 29 & 30) and then "Solo contados" (Pan 01 & Pan 30)
        create.SelectedSupplierFilter = create.SupplierFilterOptions.Single(o => o.WithoutSupplierOnly);
        Assert.Equal(2, create.VisibleRows.Count);

        create.SelectedSupplierFilter = create.SupplierFilterOptions[0]; // Todos
        create.ToggleOnlyCountedCommand.Execute(null);
        Assert.Equal(2, create.VisibleRows.Count);

        // Debounced search while in "Solo contados" finds Pan 30
        create.SearchText = "Pan 30";
        await Task.Delay(250);
        Assert.Equal("Pan 30", Assert.Single(create.VisibleRows).Name);
        create.SearchText = string.Empty;
        await Task.Delay(250);
        Assert.Equal(2, create.VisibleRows.Count);

        // Simulate a sale while paused (Pan 01 stock drops from 10 to 8) -> RefreshCatalogPreservingEditsAsync
        inventoryRepo.Products.Single(p => p.Name == "Pan 01").AdjustStockBy(-2m, Now.AddMinutes(3));
        await create.RefreshCatalogPreservingEditsAsync();

        var refreshedPan01 = Assert.Single(create.VisibleRows, r => r.Name == "Pan 01");
        Assert.Equal("0", refreshedPan01.CountText);
        Assert.Equal("-8", refreshedPan01.DifferenceText);

        // Complete inventory -> only the 2 counted items are submitted, Pan 02..29 stay untouched
        await create.SaveDraftCommand.ExecuteAsync(null);
        Assert.Single(countRepo.Stored);

        create.RequestCompleteCommand.Execute(null);
        Assert.True(create.IsCompleteConfirmOpen);
        await create.ConfirmCompleteCommand.ExecuteAsync(null);

        Assert.False(hub.IsCreatingCount);
        Assert.True(hub.IsCompletedTab);
        Assert.NotNull(countRepo.LastSaveRequest);
        Assert.Equal(2, countRepo.LastSaveRequest!.Items.Count);
        Assert.Equal(0m, inventoryRepo.Products.Single(p => p.Name == "Pan 01").CurrentStock);
        Assert.Equal(10m, inventoryRepo.Products.Single(p => p.Name == "Pan 02").CurrentStock);
        Assert.Equal(1m, inventoryRepo.Products.Single(p => p.Name == "Pan 30").CurrentStock);
    }

    [Fact]
    public async Task Drafts_CompleteDirectlyFromTableAndDetailBreakdown_ShouldComputeLineTotalsAndSwitchToCompleted()
    {
        var (hub, drafts, create, completed, inventoryRepo, _, _, toast) = CreateHarness();

        // Examples requested by user:
        // 1) Product A: stock -3, counted 0, cost $9.00 -> +3, total +$27.00
        // 2) Churrumais: stock 7, counted 3, cost $15.41 -> -4, total -$61.64
        // Grand total: -$34.64
        inventoryRepo.Products.Add(MakeProduct("Producto Negativo", "750301", stock: -3m, purchasePrice: 9.00m));
        inventoryRepo.Products.Add(MakeProduct("Churrumais", "750302", stock: 7m, purchasePrice: 15.41m));

        drafts.NewCountCommand.Execute(null);
        await create.LoadNewAsync();

        create.VisibleRows.Single(r => r.Name == "Producto Negativo").CountText = "0";
        create.VisibleRows.Single(r => r.Name == "Churrumais").CountText = "3";
        await create.SaveDraftCommand.ExecuteAsync(null);

        Assert.False(hub.IsCreatingCount);
        Assert.True(hub.IsDraftsTab);
        await drafts.LoadAsync();

        var draftRow = Assert.Single(drafts.Drafts);
        Assert.Equal("2 prod.", draftRow.ItemsDisplay);

        // Quick "Actualizar stock" button opens simple confirm modal, then completes and switches to Concluidos
        draftRow.CompleteCommand.Execute(null);
        Assert.True(drafts.IsCompleteConfirmOpen);
        Assert.Equal("#I00001", drafts.PendingCompleteLabel);

        await drafts.ConfirmCompleteCommand.ExecuteAsync(null);
        Assert.False(drafts.IsCompleteConfirmOpen);
        Assert.True(hub.IsCompletedTab);
        Assert.Contains("concluido", toast.Message);
        Assert.Equal(0m, inventoryRepo.Products.Single(p => p.Name == "Producto Negativo").CurrentStock);
        Assert.Equal(3m, inventoryRepo.Products.Single(p => p.Name == "Churrumais").CurrentStock);

        await completed.LoadAsync();
        var completedRow = Assert.Single(completed.Counts);
        Assert.Equal("-1 u.", completedRow.NetUnitDifferenceText);
        Assert.Equal("-$34.64", completedRow.CostDifferenceText);

        await completedRow.ViewDetailCommand.ExecuteAsync(null);
        Assert.True(completed.IsDetailOpen);
        var detail = completed.SelectedDetail!;
        Assert.Equal("-$34.64", detail.CostDifferenceText);

        var lineNeg = Assert.Single(detail.Items, i => i.ProductName == "Producto Negativo");
        Assert.Equal("$9.00", lineNeg.UnitCostText);
        Assert.Equal("+3", lineNeg.DifferenceText);
        Assert.Equal("+$27.00", lineNeg.CostDifferenceText);
        Assert.True(lineNeg.IsPositiveCost);

        var lineChurrumais = Assert.Single(detail.Items, i => i.ProductName == "Churrumais");
        Assert.Equal("$15.41", lineChurrumais.UnitCostText);
        Assert.Equal("-4", lineChurrumais.DifferenceText);
        Assert.Equal("-$61.64", lineChurrumais.CostDifferenceText);
        Assert.True(lineChurrumais.IsNegativeCost);
    }

    [Fact]
    public async Task ScannerMode_ShouldAdjustExplicitZeroVsEmptyShowRedToastOnMissAndNotifyWhenHiddenBySupplier()
    {
        var (hub, drafts, create, _, inventoryRepo, supplierRepo, _, toast) = CreateHarness();

        var bimboId = Guid.CreateVersion7();
        supplierRepo.Suppliers.Add(new SupplierListItemDto(bimboId, "Bimbo", null, null, null, null, 1));

        inventoryRepo.Products.Add(MakeProduct("Bolillo", "750401", stock: 5m, purchasePrice: 2m, supplierId: bimboId));
        inventoryRepo.Products.Add(MakeProduct("Refresco", "750402", stock: 8m, purchasePrice: 10m));

        drafts.NewCountCommand.Execute(null);
        await create.LoadNewAsync();

        Assert.True(create.IsManualSearchMode);
        create.ToggleSearchModeCommand.Execute(null);
        Assert.True(create.IsBarcodeScannerMode);

        // Scan Refresco -> focuses ONLY Refresco, count 1, no toast
        await create.SubmitScannedBarcodeAsync("750402");
        Assert.True(create.IsScannerFocusedView);
        var refrescoRow = Assert.Single(create.VisibleRows);
        Assert.Equal("Refresco", refrescoRow.Name);
        Assert.Equal("1", refrescoRow.CountText);
        Assert.True(refrescoRow.IsLastScanned);
        Assert.Null(toast.Message);

        // Decrement once -> explicit "0" (still counted); decrement again -> clears to empty ("Sin contar")
        create.DecrementLastScanned();
        Assert.Equal("0", refrescoRow.CountText);
        Assert.True(refrescoRow.IsCounted);

        create.DecrementLastScanned();
        Assert.Equal(string.Empty, refrescoRow.CountText);
        Assert.False(refrescoRow.IsCounted);

        // Increment back from empty -> "1"
        create.IncrementLastScanned();
        Assert.Equal("1", refrescoRow.CountText);

        // Unknown code -> red error toast without changing focused row
        await create.SubmitScannedBarcodeAsync("00000000");
        Assert.True(toast.IsError);
        Assert.Contains("00000000", toast.Message);
        Assert.Equal("Refresco", Assert.Single(create.VisibleRows).Name);

        // Active supplier filter still shows scanned single row + discreet notice
        create.SelectedSupplierFilter = create.SupplierFilterOptions.Single(o => o.SupplierId == bimboId);
        await create.SubmitScannedBarcodeAsync("750402");
        Assert.Equal("Refresco", Assert.Single(create.VisibleRows).Name);
        Assert.True(create.HasHiddenScanNotice);
        Assert.Contains("Refresco", create.HiddenScanNotice);

        // Switching to manual cell edit keeps scanned row visible with its barcode in SearchText
        create.SwitchToManualModeForCellEdit();
        Assert.True(create.IsManualSearchMode);
        Assert.Equal("750402", create.SearchText);
        Assert.Equal("Refresco", Assert.Single(create.VisibleRows).Name);

        // Returning from another module always resets to Lupa and clears scanner focus
        create.ToggleSearchModeCommand.Execute(null);
        Assert.True(create.IsBarcodeScannerMode);
        hub.OnNavigatedTo();
        await create.RefreshCatalogPreservingEditsAsync();
        Assert.True(create.IsManualSearchMode);
        Assert.False(create.IsScannerFocusedView);
    }

    [Fact]
    public async Task CompletedInventoryCounts_PaginationAndDetailModal_ShouldPageResultsAndLoadDetail()
    {
        var (_, _, _, completed, _, _, countRepo, _) = CreateHarness();

        for (var i = 1; i <= 27; i++)
        {
            countRepo.Stored.Add(new DinaryPOS.Application.Features.InventoryCounts.GetInventoryCountDetail.InventoryCountDetailDto(
                Id: Guid.CreateVersion7(),
                Folio: i,
                FolioDisplay: $"#I{i:D5}",
                Status: DinaryPOS.Domain.InventoryCounts.InventoryCountStatus.Completed,
                CreatedAtUtc: Now.AddMinutes(i),
                UpdatedAtUtc: Now.AddMinutes(i),
                CompletedAtUtc: Now.AddMinutes(i),
                Notes: $"Conteo {i:00}",
                TotalOverageUnits: 1m,
                TotalShortageUnits: 0m,
                NetUnitDifference: 1m,
                TotalCostDifference: 10m,
                Items:
                [
                    new DinaryPOS.Application.Features.InventoryCounts.GetInventoryCountDetail.InventoryCountDetailItemDto(
                        Guid.CreateVersion7(),
                        Guid.CreateVersion7(),
                        $"Prod {i:00}",
                        null,
                        null,
                        "pz",
                        5m,
                        6m,
                        1m,
                        10m,
                        10m,
                        true),
                ],
                UserName: "Admin"));
        }

        await completed.LoadAsync();
        Assert.Equal(27, completed.Pagination.TotalCount);
        Assert.Equal(25, completed.Counts.Count);
        Assert.Equal("#I00027", completed.Counts[0].FolioDisplay);

        completed.Pagination.NextPageCommand.Execute(null);
        await Task.Delay(50);
        Assert.Equal(2, completed.Pagination.CurrentPage);
        Assert.Equal(2, completed.Counts.Count);
        Assert.Equal("#I00001", completed.Counts[^1].FolioDisplay);

        await completed.Counts[0].ViewDetailCommand.ExecuteAsync(null);
        Assert.True(completed.IsDetailOpen);
        Assert.Equal("Inventario #I00002", completed.SelectedDetail!.Title);
    }
}
