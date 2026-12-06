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
}
