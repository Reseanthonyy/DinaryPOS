using DinaryPOS.Application.Features.Inventory.GetProducts;
using DinaryPOS.Application.Features.Purchases.DeletePurchaseDraft;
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
        var purchaseRepo = new FakePurchaseRepository();
        var storage = new FakeProductImageStorage();
        var toast = new FakeToastService();

        var getProducts = new GetProductsHandler(inventoryRepo, storage);
        var getSuppliers = new GetSuppliersHandler(supplierRepo);
        var getPurchases = new GetPurchasesHandler(purchaseRepo);
        var savePurchase = new SavePurchaseHandler(purchaseRepo, TimeProvider.System);
        var deleteDraft = new DeletePurchaseDraftHandler(purchaseRepo);

        var drafts = new PurchaseDraftsViewModel(getPurchases, deleteDraft, toast);
        var create = new PurchaseCreateViewModel(getProducts, getSuppliers, getPurchases, savePurchase, toast);
        var completed = new CompletedPurchasesViewModel(getPurchases);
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
    public async Task BarcodeScan_WithExactMatch_ShouldIncrementQuantityAndClearSearch()
    {
        var (_, drafts, create, _, inventoryRepo, _, _) = CreateHarness();

        var coca = MakeProduct("Coca 3L", "75010002", 15m, 25m);
        inventoryRepo.Products.Add(coca);

        drafts.NewPurchaseCommand.Execute(null);
        await create.LoadNewAsync();

        create.SearchText = "Coca"; // partial name -> not exact barcode match
        Assert.False(create.TryProcessBarcodeScan());
        Assert.Equal("Coca", create.SearchText);

        create.SearchText = "75010002";
        Assert.True(create.TryProcessBarcodeScan());
        Assert.Equal(string.Empty, create.SearchText);

        var row = Assert.Single(create.VisibleRows);
        Assert.Equal("1", row.QuantityText);

        create.SearchText = "75010002";
        Assert.True(create.TryProcessBarcodeScan());
        Assert.Equal("2", row.QuantityText);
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
}
