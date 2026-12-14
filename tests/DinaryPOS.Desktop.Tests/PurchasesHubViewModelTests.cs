using DinaryPOS.Application.Features.Purchases.DeletePurchaseDraft;
using DinaryPOS.Application.Features.Purchases.GetPurchaseCatalog;
using DinaryPOS.Application.Features.Purchases.GetPurchaseDetail;
using DinaryPOS.Application.Features.Purchases.GetPurchases;
using DinaryPOS.Application.Features.Purchases.SavePurchase;
using DinaryPOS.Application.Features.Suppliers.GetSuppliers;
using DinaryPOS.Desktop.Features.Purchases;
using DinaryPOS.Domain.Inventory;
using DinaryPOS.Domain.Purchases;
using Xunit;

namespace DinaryPOS.Desktop.Tests;

public sealed class PurchasesHubViewModelTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 18, 0, 0, TimeSpan.Zero);

    private static Product MakeProduct(
        string name,
        string? barcode,
        decimal purchasePrice,
        decimal salePrice,
        Guid? supplierId = null)
        => Product.Create(
            new ProductData(
                Name: name,
                Description: null,
                LocationReference: null,
                Barcode: barcode,
                CurrentStock: 12m,
                MinStock: 4m,
                MaxStock: null,
                UnitOfMeasureId: FakeInventoryRepository.DefaultUnitId,
                CategoryId: null,
                SupplierId: supplierId,
                PurchasePrice: purchasePrice,
                SalePrice: salePrice,
                WholesaleMinQuantity: null,
                WholesalePrice: null,
                TaxRate: null,
                ImagePath: null),
            Now).Value;

    private static (
        PurchasesHubViewModel Hub,
        PurchaseDraftsViewModel Drafts,
        PurchaseCreateViewModel Create,
        CompletedPurchasesViewModel Completed,
        FakeInventoryRepository InventoryRepo,
        FakeSupplierRepository SupplierRepo,
        FakePurchaseRepository PurchaseRepo) CreateHarness()
    {
        var inventoryRepo = new FakeInventoryRepository();
        var supplierRepo = new FakeSupplierRepository();
        var purchaseRepo = new FakePurchaseRepository(inventoryRepo);
        var toast = new FakeToastService();

        var getPurchaseCatalog = new GetPurchaseCatalogHandler(purchaseRepo);
        var getSuppliers = new GetSuppliersHandler(supplierRepo);
        var getPurchases = new GetPurchasesHandler(purchaseRepo);
        var getPurchaseDetail = new GetPurchaseDetailHandler(purchaseRepo);
        var savePurchase = new SavePurchaseHandler(purchaseRepo, TimeProvider.System);
        var deleteDraft = new DeletePurchaseDraftHandler(purchaseRepo);

        var drafts = new PurchaseDraftsViewModel(getPurchases, getPurchaseDetail, deleteDraft, toast);
        var create = new PurchaseCreateViewModel(getPurchaseCatalog, getSuppliers, getPurchaseDetail, savePurchase, toast);
        var completed = new CompletedPurchasesViewModel(getPurchases, getPurchaseDetail);
        var hub = new PurchasesHubViewModel(drafts, create, completed);

        return (hub, drafts, create, completed, inventoryRepo, supplierRepo, purchaseRepo);
    }

    [Fact]
    public void SelectTab_BetweenDraftsAndCompleted_ShouldSwitchActiveContentAndFlags()
    {
        var (hub, drafts, _, completed, _, _, _) = CreateHarness();

        Assert.True(hub.ShowTabStrip);
        Assert.True(hub.IsDraftsTab);
        Assert.False(hub.IsCompletedTab);
        Assert.Same(drafts, hub.ActiveContentViewModel);

        hub.SelectTabCommand.Execute("completed");

        Assert.True(hub.ShowTabStrip);
        Assert.False(hub.IsDraftsTab);
        Assert.True(hub.IsCompletedTab);
        Assert.Same(completed, hub.ActiveContentViewModel);

        hub.SelectTabCommand.Execute("drafts");

        Assert.True(hub.IsDraftsTab);
        Assert.Same(drafts, hub.ActiveContentViewModel);
    }

    [Fact]
    public async Task PurchaseCreate_SupplierFilterTaxHelperBonusAndSaveFlow_ShouldPreserveCapturedRowsAndNavigate()
    {
        var (hub, drafts, create, completed, inventoryRepo, supplierRepo, purchaseRepo) = CreateHarness();

        var barcelId = Guid.CreateVersion7();
        supplierRepo.Suppliers.Add(new SupplierListItemDto(barcelId, "Barcel", null, null, null, null, 1));

        var chips = MakeProduct("Chips 45g", "75010001", 10m, 18m, supplierId: barcelId);
        var coca = MakeProduct("Coca 3L", "75010002", 15m, 25m, supplierId: null);
        var agua = MakeProduct("Agua 1L", "75010003", 8m, 14m, supplierId: null);
        var inactive = MakeProduct("Descontinuado", "75010099", 5m, 10m);
        inactive.Deactivate(Now);

        inventoryRepo.Products.AddRange([chips, coca, agua, inactive]);

        drafts.NewPurchaseCommand.Execute(null);
        await create.LoadNewAsync();

        Assert.True(hub.IsCreatingPurchase);
        Assert.False(hub.ShowTabStrip);
        Assert.False(create.ShowOnlyCaptured);
        Assert.Equal(3, create.VisibleRows.Count);
        Assert.DoesNotContain(create.VisibleRows, r => r.Name == "Descontinuado");

        // Modified flags start false, then turn true as user edits qty / unit cost / sale price
        var cocaRow = create.VisibleRows.Single(r => r.ProductId == coca.Id);
        Assert.False(cocaRow.IsQuantityModified);
        Assert.False(cocaRow.IsUnitCostModified);
        Assert.False(cocaRow.IsSalePriceModified);

        cocaRow.QuantityText = "4";
        Assert.True(cocaRow.IsQuantityModified);

        // Open quick tax (+8%) & bonus helper on Coca: $15.00 + 8% = $16.20, plus 1 bonus piece
        create.OpenRowHelperCommand.Execute(cocaRow);
        Assert.True(create.IsRowHelperOpen);
        create.ApplyQuickTaxCommand.Execute("8");
        Assert.Equal("16.20", create.HelperCostText);
        create.HelperBonusQuantityText = "1";
        create.HelperProrateBonus = true;
        create.ConfirmRowHelperCommand.Execute(null);

        Assert.False(create.IsRowHelperOpen);
        Assert.Equal("16.20", cocaRow.UnitCostText);
        Assert.True(cocaRow.IsUnitCostModified);
        cocaRow.SalePriceText = "27.00";
        Assert.True(cocaRow.IsSalePriceModified);
        Assert.Equal(1m, cocaRow.BonusQuantity);
        Assert.Equal("$64.80", cocaRow.SubtotalText);

        // Select Barcel and toggle supplier filter chip -> Coca is hidden from view but NOT cleared!
        create.SelectedSupplier = create.SupplierOptions.Single(s => s.Id == barcelId);
        Assert.Equal("Solo de Barcel", create.SupplierFilterChipText);
        create.ToggleFilterBySupplierCommand.Execute(null);

        var filteredRow = Assert.Single(create.VisibleRows);
        Assert.Equal(chips.Id, filteredRow.ProductId);
        filteredRow.QuantityText = "2"; // 2 * 10 = $20.00
        Assert.Equal(2, create.CapturedItemsCount);
        Assert.Equal("$84.80", create.TotalText);

        // Save as draft -> returns to Drafts tab and lets user inspect detail before editing
        await create.SaveDraftCommand.ExecuteAsync(null);
        Assert.False(hub.IsCreatingPurchase);
        Assert.True(hub.IsDraftsTab);
        Assert.NotNull(purchaseRepo.LastSaveRequest);
        Assert.False(purchaseRepo.LastSaveRequest!.CompleteNow);
        Assert.Equal(2, purchaseRepo.LastSaveRequest.Items.Count);

        await drafts.LoadAsync();
        var draftRow = Assert.Single(drafts.Drafts);
        await draftRow.ViewDetailCommand.ExecuteAsync(null);
        Assert.True(drafts.IsDetailOpen);
        Assert.True(drafts.SelectedDetail!.IsDraft);
        Assert.Equal("Borrador #C00001", drafts.SelectedDetail.Title);

        // Edit from detail opens form and clears detail modal
        Guid? requestedDraftEditId = null;
        drafts.EditDraftRequested += (_, id) => requestedDraftEditId = id;
        drafts.EditFromDetailCommand.Execute(null);
        Assert.False(drafts.IsDetailOpen);
        Assert.Equal(draftRow.Dto.Id, requestedDraftEditId);

        // Loading draft enables "Solo capturados" by default and preserves modified field highlights
        await create.LoadDraftAsync(draftRow.Dto.Id);
        Assert.True(create.ShowOnlyCaptured);
        Assert.Equal(2, create.VisibleRows.Count);
        var reloadedCoca = create.VisibleRows.Single(r => r.ProductId == coca.Id);
        Assert.True(reloadedCoca.IsQuantityModified);
        Assert.True(reloadedCoca.IsUnitCostModified);
        Assert.True(reloadedCoca.IsSalePriceModified);

        // Disabling "Solo capturados" shows all 3 active products so user can add more
        create.ToggleOnlyCapturedCommand.Execute(null);
        Assert.False(create.ShowOnlyCaptured);
        Assert.Equal(3, create.VisibleRows.Count);

        await create.SaveAndAddStockCommand.ExecuteAsync(null);
        Assert.True(hub.IsCompletedTab);
        Assert.Same(completed, hub.ActiveContentViewModel);
        Assert.True(purchaseRepo.LastSaveRequest!.CompleteNow);
    }

    [Fact]
    public async Task ReturnFromPosOrProducts_ShouldKeepCapturedQuantitiesSyncStockAddNewProductsAndFlagDeleted()
    {
        var (hub, drafts, create, _, inventoryRepo, _, _) = CreateHarness();

        var coca = MakeProduct("Coca 3L", "75010002", 15m, 25m);
        var galletas = MakeProduct("Galletas", "75010004", 10m, 18m);
        var agua = MakeProduct("Agua 1L", "75010005", 8m, 14m);
        inventoryRepo.Products.AddRange([coca, galletas, agua]);

        drafts.NewPurchaseCommand.Execute(null);
        await create.LoadNewAsync();

        var cocaRow = create.VisibleRows.Single(r => r.ProductId == coca.Id);
        var galletasRow = create.VisibleRows.Single(r => r.ProductId == galletas.Id);
        cocaRow.QuantityText = "5";
        cocaRow.UnitCostText = "16.50";
        galletasRow.QuantityText = "2";

        // Simulate user attending POS (Coca sold 3: 12 -> 9, Agua salePrice edited 14 -> 15) and Catalog (Jugo created, Galletas deleted)
        coca.AdjustStockBy(-3m, Now.AddMinutes(2));
        agua.ApplyPurchaseReceipt(0.1m, 8m, 15m, Now.AddMinutes(2)); // updates SalePrice on Agua while untouched in purchase
        galletas.Deactivate(Now.AddMinutes(2));
        var jugo = MakeProduct("Jugo 1L", "75010006", 12m, 20m);
        inventoryRepo.Products.Add(jugo);

        hub.OnNavigatedTo();
        await create.RefreshCatalogPreservingEditsAsync();

        // Captured edits on Coca were preserved, while live stock updated
        Assert.Equal("5", cocaRow.QuantityText);
        Assert.Equal("16.50", cocaRow.UnitCostText);
        Assert.True(cocaRow.IsUnitCostModified);
        Assert.Equal("9 pz", cocaRow.StockDisplay);

        // Untouched row (Agua) synced new catalog SalePrice cleanly
        var aguaRow = create.VisibleRows.Single(r => r.ProductId == agua.Id);
        Assert.Equal("15.00", aguaRow.SalePriceText);
        Assert.False(aguaRow.IsSalePriceModified);

        // Newly added product (Jugo) appeared automatically and deleted captured product (Galletas) is flagged
        Assert.Contains(create.VisibleRows, r => r.ProductId == jugo.Id);
        Assert.True(galletasRow.IsDeletedProduct);
    }

    [Fact]
    public async Task SearchModeAndBarcodeScan_ShouldFocusSingleScannedRowSupportCellEditAndRestoreCatalogOnLupa()
    {
        var inventoryRepo = new FakeInventoryRepository();
        var supplierRepo = new FakeSupplierRepository();
        var purchaseRepo = new FakePurchaseRepository(inventoryRepo);
        var toast = new FakeToastService();

        var drafts = new PurchaseDraftsViewModel(
            new GetPurchasesHandler(purchaseRepo),
            new GetPurchaseDetailHandler(purchaseRepo),
            new DeletePurchaseDraftHandler(purchaseRepo),
            toast);
        var create = new PurchaseCreateViewModel(
            new GetPurchaseCatalogHandler(purchaseRepo),
            new GetSuppliersHandler(supplierRepo),
            new GetPurchaseDetailHandler(purchaseRepo),
            new SavePurchaseHandler(purchaseRepo, TimeProvider.System),
            toast);
        var hub = new PurchasesHubViewModel(
            drafts,
            create,
            new CompletedPurchasesViewModel(
                new GetPurchasesHandler(purchaseRepo),
                new GetPurchaseDetailHandler(purchaseRepo)));

        var bimboId = Guid.CreateVersion7();
        supplierRepo.Suppliers.Add(new SupplierListItemDto(bimboId, "Bimbo", null, null, null, null, 1));

        var agua = MakeProduct("Agua 1L", "75010001", 8m, 14m, supplierId: bimboId);
        var coca = MakeProduct("Coca 3L", "75010002", 15m, 25m);
        inventoryRepo.Products.AddRange([agua, coca]);

        drafts.NewPurchaseCommand.Execute(null);
        await create.LoadNewAsync();

        // Starts in Lupa (manual) mode with full catalog
        Assert.True(create.IsManualSearchMode);
        Assert.False(create.IsBarcodeScannerMode);
        Assert.Equal(2, create.VisibleRows.Count);

        // Activating scanner mode keeps current view until the first scan (when SearchText is empty)
        create.ToggleSearchModeCommand.Execute(null);
        Assert.True(create.IsBarcodeScannerMode);
        Assert.False(create.IsScannerFocusedView);
        Assert.Equal(2, create.VisibleRows.Count);

        // Scanning Coca focuses ONLY Coca in the table, hides pagination, highlights it, and shows NO toast
        await create.SubmitScannedBarcodeAsync("75010002");
        Assert.True(create.IsScannerFocusedView);
        Assert.False(create.HasPaginationResults);
        var focusedCoca = Assert.Single(create.VisibleRows);
        Assert.Equal(coca.Id, focusedCoca.ProductId);
        Assert.Equal("1", focusedCoca.QuantityText);
        Assert.True(focusedCoca.IsLastScanned);
        Assert.Null(toast.Message);
        Assert.False(create.HasHiddenScanNotice);

        // Scanning Coca again increments in place; +/- adjusts last scanned and clears at 0
        await create.SubmitScannedBarcodeAsync("75010002");
        Assert.Equal("2", Assert.Single(create.VisibleRows).QuantityText);
        create.IncrementLastScanned();
        Assert.Equal("3", Assert.Single(create.VisibleRows).QuantityText);
        create.DecrementLastScanned();
        create.DecrementLastScanned();
        create.DecrementLastScanned();
        Assert.Equal(string.Empty, Assert.Single(create.VisibleRows).QuantityText);

        // Scanning Agua switches the single-row view to Agua
        await create.SubmitScannedBarcodeAsync("75010001");
        var focusedAgua = Assert.Single(create.VisibleRows);
        Assert.Equal(agua.Id, focusedAgua.ProductId);
        Assert.Equal("1", focusedAgua.QuantityText);
        Assert.True(focusedAgua.IsLastScanned);

        // Not found barcode shows red error toast without changing the focused row
        await create.SubmitScannedBarcodeAsync("99999999");
        Assert.True(toast.IsError);
        Assert.Contains("99999999", toast.Message);
        Assert.Equal(agua.Id, Assert.Single(create.VisibleRows).ProductId);

        // Clicking a cell switches to Lupa while keeping that scanned row visible with its barcode in SearchText
        create.SwitchToManualModeForCellEdit();
        Assert.True(create.IsManualSearchMode);
        Assert.Equal("75010001", create.SearchText);
        Assert.Equal(agua.Id, Assert.Single(create.VisibleRows).ProductId);

        // Re-entering scanner mode and toggling back to Lupa restores full catalog cleanly
        create.ToggleSearchModeCommand.Execute(null);
        Assert.True(create.IsBarcodeScannerMode);
        Assert.Equal(string.Empty, create.SearchText);
        await create.SubmitScannedBarcodeAsync("75010002");
        Assert.Equal(coca.Id, Assert.Single(create.VisibleRows).ProductId);

        create.ToggleSearchModeCommand.Execute(null);
        Assert.True(create.IsManualSearchMode);
        Assert.False(create.IsScannerFocusedView);
        Assert.Equal(string.Empty, create.SearchText);
        Assert.Equal(2, create.VisibleRows.Count);
        Assert.Equal(agua.Id, create.VisibleRows[0].ProductId);
        Assert.Equal(coca.Id, create.VisibleRows[1].ProductId);

        // Scanning product outside active supplier filter still shows the single row + discreet notice
        create.ToggleSearchModeCommand.Execute(null);
        create.SelectedSupplier = create.SupplierOptions.Single(s => s.Id == bimboId);
        create.FilterBySelectedSupplier = true;
        await create.SubmitScannedBarcodeAsync("75010002");
        Assert.Equal(coca.Id, Assert.Single(create.VisibleRows).ProductId);
        Assert.True(create.HasHiddenScanNotice);
        Assert.Contains("Coca 3L", create.HiddenScanNotice);
        Assert.Equal(2, create.CapturedItemsCount); // Agua (1) + Coca (1)

        // Activating "Solo capturados" (without supplier filter) shows all captured products in order
        create.ToggleSearchModeCommand.Execute(null);
        Assert.True(create.IsManualSearchMode);
        create.FilterBySelectedSupplier = false;
        create.ShowOnlyCaptured = true;
        Assert.False(create.IsScannerFocusedView);
        Assert.Equal(2, create.VisibleRows.Count);

        // Returning from another module always resets to Lupa and clears scanner focus
        create.ToggleSearchModeCommand.Execute(null);
        Assert.True(create.IsBarcodeScannerMode);
        hub.OnNavigatedTo();
        await create.RefreshCatalogPreservingEditsAsync();
        Assert.True(create.IsManualSearchMode);
        Assert.False(create.IsScannerFocusedView);
    }

    [Fact]
    public async Task PaginationAndDebouncedSearch_ShouldPreserveCrossPageScansAndOnlyShowCapturedWhenToggled()
    {
        var (_, drafts, create, _, inventoryRepo, _, purchaseRepo) = CreateHarness();

        for (var i = 1; i <= 30; i++)
        {
            inventoryRepo.Products.Add(MakeProduct($"Producto {i:00}", $"75030{i:0000}", 10m, 15m));
        }

        drafts.NewPurchaseCommand.Execute(null);
        await create.LoadNewAsync();

        Assert.Equal(25, create.VisibleRows.Count);
        Assert.Equal(2, create.Pagination.TotalPages);
        Assert.Equal(1, create.Pagination.CurrentPage);

        // Scan Producto 30 (from page 2) in scanner mode -> focuses ONLY Producto 30
        create.ToggleSearchModeCommand.Execute(null);
        await create.SubmitScannedBarcodeAsync("750300030");
        Assert.True(create.IsScannerFocusedView);
        Assert.False(create.HasPaginationResults);
        var prod30 = Assert.Single(create.VisibleRows);
        Assert.Equal("Producto 30", prod30.Name);
        Assert.Equal("1", prod30.QuantityText);
        Assert.Equal(1, create.CapturedItemsCount);

        // Switching back to Lupa restores full catalog on page 1 in original alphabetical order
        create.ToggleSearchModeCommand.Execute(null);
        Assert.False(create.IsScannerFocusedView);
        Assert.True(create.HasPaginationResults);
        Assert.Equal(25, create.VisibleRows.Count);
        Assert.Equal("Producto 01", create.VisibleRows[0].Name);

        // Navigating to page 2 shows Producto 30 with accumulated quantity = 1 and IsLastScanned = true
        create.Pagination.NextPageCommand.Execute(null);
        Assert.Equal(2, create.Pagination.CurrentPage);
        var page2Prod30 = Assert.Single(create.VisibleRows, r => r.Name == "Producto 30");
        Assert.Equal("1", page2Prod30.QuantityText);
        Assert.True(page2Prod30.IsLastScanned);

        // Toggling "Solo capturados" displays only Producto 30
        create.ToggleOnlyCapturedCommand.Execute(null);
        var onlyCaptured = Assert.Single(create.VisibleRows);
        Assert.Equal("Producto 30", onlyCaptured.Name);

        // Disabling "Solo capturados" + debounced search finds Producto 12
        create.ToggleOnlyCapturedCommand.Execute(null);
        create.SearchText = "Producto 12";
        await Task.Delay(250);
        var searched = Assert.Single(create.VisibleRows);
        Assert.Equal("Producto 12", searched.Name);

        // Saving draft persists Producto 30 from memory
        await create.SaveDraftCommand.ExecuteAsync(null);
        var savedItem = Assert.Single(purchaseRepo.LastSaveRequest!.Items);
        Assert.Equal(prod30.ProductId, savedItem.ProductId);
        Assert.Equal(1m, savedItem.Quantity);
    }

    [Fact]
    public async Task SaveAndAddStock_WithZeroCostOrCostAboveSalePrice_ShouldPromptWarningAndAllowConfirm()
    {
        var (hub, drafts, create, _, inventoryRepo, _, purchaseRepo) = CreateHarness();

        var promo = MakeProduct("Regalado", "75010010", 0m, 10m);
        var caro = MakeProduct("Subió costo", "75010011", 10m, 15m);
        inventoryRepo.Products.AddRange([promo, caro]);

        drafts.NewPurchaseCommand.Execute(null);
        await create.LoadNewAsync();

        create.VisibleRows.Single(r => r.ProductId == promo.Id).QuantityText = "3"; // $0.00 cost
        var caroRow = create.VisibleRows.Single(r => r.ProductId == caro.Id);
        caroRow.QuantityText = "2";
        caroRow.UnitCostText = "18.00"; // > $15.00 sale price

        await create.SaveAndAddStockCommand.ExecuteAsync(null);

        Assert.True(create.IsCompleteWarningOpen);
        Assert.Contains("Regalado", create.CompleteWarningMessage);
        Assert.Contains("Subió costo", create.CompleteWarningMessage);
        Assert.Null(purchaseRepo.LastSaveRequest);

        await create.ConfirmCompleteDespiteWarningCommand.ExecuteAsync(null);

        Assert.False(create.IsCompleteWarningOpen);
        Assert.True(hub.IsCompletedTab);
        Assert.True(purchaseRepo.LastSaveRequest!.CompleteNow);
    }

    [Fact]
    public async Task UnsavedChanges_GoBackPromptAndWindowCloseAutoSave_ShouldProtectDraft()
    {
        var (hub, drafts, create, _, inventoryRepo, _, purchaseRepo) = CreateHarness();

        var coca = MakeProduct("Coca 3L", "75010002", 15m, 25m);
        inventoryRepo.Products.Add(coca);

        drafts.NewPurchaseCommand.Execute(null);
        await create.LoadNewAsync();

        Assert.False(create.HasUnsavedChanges);
        Assert.False(hub.HasPendingAutoSaveDraft);

        create.VisibleRows.Single().QuantityText = "4";

        Assert.True(create.HasUnsavedChanges);
        Assert.True(hub.HasPendingAutoSaveDraft);

        // Clicking Regresar opens confirmation instead of losing changes
        create.GoBackCommand.Execute(null);
        Assert.True(create.IsUnsavedBackConfirmOpen);
        Assert.True(hub.IsCreatingPurchase);

        // Cancel leave stays on form
        create.CancelLeaveCommand.Execute(null);
        Assert.False(create.IsUnsavedBackConfirmOpen);
        Assert.True(hub.HasPendingAutoSaveDraft);

        // Window closing auto-saves draft silently
        await hub.AutoSavePendingDraftAsync();
        Assert.False(create.HasUnsavedChanges);
        Assert.False(hub.HasPendingAutoSaveDraft);
        var saved = Assert.Single(purchaseRepo.Stored);
        Assert.Equal(PurchaseStatus.Draft, saved.Status);
        Assert.Equal(4m, Assert.Single(saved.Items).Quantity);
    }

    [Fact]
    public async Task CompletedPurchases_PaginationAndDetailModal_ShouldPageResultsAndLoadDetail()
    {
        var (_, _, _, completed, _, _, purchaseRepo) = CreateHarness();

        for (var i = 1; i <= 28; i++)
        {
            var id = Guid.CreateVersion7();
            purchaseRepo.Stored.Add(new PurchaseDetailDto(
                Id: id,
                Folio: i,
                FolioDisplay: $"#C{i:D5}",
                Status: PurchaseStatus.Completed,
                CreatedAtUtc: Now.AddMinutes(i),
                UpdatedAtUtc: Now.AddMinutes(i),
                CompletedAtUtc: Now.AddMinutes(i),
                SupplierId: null,
                SupplierName: $"Proveedor {i:00}",
                Notes: null,
                AveragePurchasePrice: true,
                Total: i * 10m,
                Items:
                [
                    new PurchaseDetailItemDto(
                        Guid.CreateVersion7(),
                        Guid.CreateVersion7(),
                        $"Producto {i:00}",
                        null,
                        "pz",
                        2m,
                        0m,
                        2m,
                        true,
                        5m,
                        5m,
                        8m,
                        10m,
                        0m,
                        5m,
                        5m,
                        true),
                ],
                UserName: "Admin"));
        }

        await completed.LoadAsync();
        Assert.Equal(28, completed.Pagination.TotalCount);
        Assert.Equal(25, completed.Purchases.Count);
        Assert.Equal("#C00028", completed.Purchases[0].FolioDisplay);

        completed.Pagination.NextPageCommand.Execute(null);
        await Task.Delay(50);
        Assert.Equal(2, completed.Pagination.CurrentPage);
        Assert.Equal(3, completed.Purchases.Count);
        Assert.Equal("#C00001", completed.Purchases[^1].FolioDisplay);

        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)completed.Purchases[0].ViewDetailCommand).ExecuteAsync(null);
        Assert.True(completed.IsDetailOpen);
        Assert.Equal("Compra #C00003", completed.SelectedDetail!.Title);
    }
}
