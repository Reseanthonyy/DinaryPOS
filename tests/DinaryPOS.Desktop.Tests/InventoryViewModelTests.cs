using DinaryPOS.Application.Features.Inventory.BulkUpdateProducts;
using DinaryPOS.Application.Features.Inventory.GetInventoryLookups;
using DinaryPOS.Application.Features.Inventory.GetProductById;
using DinaryPOS.Application.Features.Inventory.GetProducts;
using DinaryPOS.Application.Features.Inventory.QuickCreateLookup;
using DinaryPOS.Application.Features.Inventory.SaveProduct;
using DinaryPOS.Application.Features.Inventory.SetProductActive;
using DinaryPOS.Desktop.Features.Inventory;
using DinaryPOS.Desktop.Services;
using DinaryPOS.Domain.Inventory;
using Xunit;

namespace DinaryPOS.Desktop.Tests;

public sealed class InventoryViewModelTests
{
    private sealed class FakeImagePicker : IImagePickerService
    {
        public Task<string?> PickImageFileAsync() => Task.FromResult<string?>(null);
    }
    private static (InventoryViewModel ViewModel, FakeInventoryRepository Repo) CreateHarness(int productCount = 30)
    {
        var repo = new FakeInventoryRepository();
        var sup1Id = Guid.NewGuid();
        var unitKgId = Guid.NewGuid();
        repo.Lookups = new InventoryLookupsDto(
            Units:
            [
                new UnitLookupDto(FakeInventoryRepository.DefaultUnitId, "Pieza", "pz", true),
                new UnitLookupDto(unitKgId, "Kilogramo", "kg", false),
            ],
            Categories: [new LookupItemDto(Guid.NewGuid(), "Abarrotes")],
            Suppliers: [new LookupItemDto(sup1Id, "Proveedor X")],
            SalesGroups: [new SalesGroupLookupDto(Guid.NewGuid(), "Favoritos", "#0D9488", true)]);

        var now = DateTimeOffset.UtcNow;
        for (var i = 1; i <= productCount; i++)
        {
            var prod = Product.Create(new ProductData(
                Name: $"Producto {i:00}",
                Description: null,
                LocationReference: null,
                Barcode: $"75000{i:0000}",
                CurrentStock: 10m,
                MinStock: 2m,
                MaxStock: null,
                UnitOfMeasureId: FakeInventoryRepository.DefaultUnitId,
                CategoryId: null,
                SupplierId: null,
                PurchasePrice: 10m,
                SalePrice: 15m,
                WholesaleMinQuantity: null,
                WholesalePrice: null,
                TaxRate: null,
                ImagePath: null), now).Value;
            repo.Products.Add(prod);
        }

        var imageStorage = new FakeProductImageStorage();
        var toast = new FakeToastService();

        var vm = new InventoryViewModel(
            new GetProductsHandler(repo, imageStorage),
            new GetProductByIdHandler(repo, imageStorage),
            new GetInventoryLookupsHandler(repo),
            new SaveProductHandler(repo, imageStorage, TimeProvider.System),
            new SetProductActiveHandler(repo, TimeProvider.System),
            new BulkUpdateProductsHandler(repo, TimeProvider.System),
            new QuickCreateLookupHandler(
                new FakeCategoryRepository(),
                new FakeSupplierRepository(),
                new FakeSalesGroupRepository(),
                TimeProvider.System),
            new FakeImagePicker(),
            toast);

        return (vm, repo);
    }

    [Fact]
    public async Task RowNumbers_PageSelection_SelectAllMatching_AndBulkSupplierUpdate_ShouldWorkAcrossPages()
    {
        var (vm, repo) = CreateHarness(30);
        await vm.RefreshCommand.ExecuteAsync(null);

        // Page 1 shows rows #1..#25 and integrated chip counters
        Assert.Equal("Todos (30)", vm.AllFilterChipText);
        Assert.Equal("Stock bajo (0)", vm.LowStockFilterChipText);
        Assert.Equal(25, vm.Products.Count);
        Assert.Equal("1", vm.Products[0].RowNumberText);
        Assert.Equal("25", vm.Products[^1].RowNumberText);

        // Select header CheckBox on Page 1 -> selects 25, offers selecting all 30
        vm.IsCurrentPageAllSelected = true;
        Assert.Equal(25, vm.SelectedCount);
        Assert.True(vm.CanSelectAllMatching);

        // Navigating to Page 2 preserves Page 1 selection & shows #26..#30 unchecked
        vm.Pagination.NextPageCommand.Execute(null);
        await Task.Delay(50);
        Assert.Equal(5, vm.Products.Count);
        Assert.Equal("26", vm.Products[0].RowNumberText);
        Assert.Equal("30", vm.Products[^1].RowNumberText);
        Assert.False(vm.IsCurrentPageAllSelected);
        Assert.Equal(25, vm.SelectedCount);

        // Go back to Page 1 and choose "Select all 30 matching"
        vm.Pagination.PreviousPageCommand.Execute(null);
        await Task.Delay(50);
        Assert.True(vm.CanSelectAllMatching);

        vm.SelectAllMatchingCommand.Execute(null);
        Assert.True(vm.IsAllMatchingSelected);
        Assert.Equal(30, vm.SelectedCount);
        Assert.False(vm.CanSelectAllMatching);

        // Uncheck row #1 on Page 1 -> ExcludedIds = 1, SelectedCount = 29
        vm.Products[0].IsSelected = false;
        Assert.Equal(29, vm.SelectedCount);

        // Open bulk AssignSupplier modal and apply "Proveedor X"
        await vm.OpenBulkActionCommand.ExecuteAsync("supplier");
        Assert.True(vm.IsBulkModalOpen);
        vm.SelectedBulkPickerOption = vm.BulkPickerOptions.Single(o => o.Label == "Proveedor X");
        await vm.ConfirmBulkActionCommand.ExecuteAsync(null);

        Assert.False(vm.IsBulkModalOpen);
        Assert.NotNull(repo.LastBulkRequest);
        Assert.True(repo.LastBulkRequest!.Selection.ApplyToFilter);
        Assert.Single(repo.LastBulkRequest.Selection.ExcludedIds!);
        Assert.Equal(0, vm.SelectedCount);

        // 29 products updated to Proveedor X, 1 excluded stays null
        var supId = repo.Lookups.Suppliers[0].Id;
        Assert.Equal(29, repo.Products.Count(p => p.SupplierId == supId));
        Assert.Null(repo.Products[0].SupplierId);
    }

    [Fact]
    public async Task ChangingSearchFilter_ShouldClearActiveSelection()
    {
        var (vm, _) = CreateHarness(10);
        await vm.RefreshCommand.ExecuteAsync(null);

        vm.Products[0].IsSelected = true;
        Assert.Equal(1, vm.SelectedCount);

        vm.SearchText = "Producto";
        Assert.Equal(0, vm.SelectedCount);
        Assert.False(vm.HasSelection);
    }
}
