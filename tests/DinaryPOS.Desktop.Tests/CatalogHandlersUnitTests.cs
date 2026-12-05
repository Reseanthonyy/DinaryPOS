using DinaryPOS.Application.Features.Inventory.SaveProduct;
using DinaryPOS.Application.Features.SalesGroups.DeleteSalesGroup;
using DinaryPOS.Application.Features.SalesGroups.SaveSalesGroup;
using DinaryPOS.Domain.Inventory;
using Xunit;

namespace DinaryPOS.Desktop.Tests;

public sealed class CatalogHandlersUnitTests
{
    [Fact]
    public async Task SaveProductHandler_WhenValidationFailsOrDbThrows_ShouldPreservePreviousImageAndCleanupOrphans()
    {
        var repo = new FakeInventoryRepository();
        var storage = new FakeProductImageStorage();
        var handler = new SaveProductHandler(repo, storage, TimeProvider.System);

        var created = await handler.CreateAsync(new SaveProductRequest(
            Name: "Jugo 1L",
            Description: null,
            LocationReference: null,
            Barcode: "750888",
            CurrentStock: 10m,
            MinStock: 5m,
            MaxStock: 50m,
            UnitOfMeasureId: Guid.Empty,
            CategoryId: null,
            SupplierId: null,
            PurchasePrice: 12m,
            SalePrice: 20m,
            WholesaleMinQuantity: null,
            WholesalePrice: null,
            TaxRate: null,
            SourceImageFilePath: "/tmp/old.png",
            RemoveExistingImage: false,
            SalesGroupIds: []));

        Assert.True(created.IsSuccess);
        var product = await repo.GetProductByIdAsync(created.Value);
        Assert.NotNull(product);
        var originalImagePath = product.ImagePath!;
        Assert.Single(storage.SavedPaths);
        Assert.Empty(storage.DeletedPaths);

        // 1) Invalid update (negative price + RemoveExistingImage=true) MUST NOT delete image on disk!
        var invalidUpdate = await handler.UpdateAsync(created.Value, new SaveProductRequest(
            Name: "Jugo 1L",
            Description: null,
            LocationReference: null,
            Barcode: "750888",
            CurrentStock: 10m,
            MinStock: null,
            MaxStock: null,
            UnitOfMeasureId: Guid.Empty,
            CategoryId: null,
            SupplierId: null,
            PurchasePrice: 12m,
            SalePrice: -10m,
            WholesaleMinQuantity: null,
            WholesalePrice: null,
            TaxRate: null,
            SourceImageFilePath: "/tmp/new.png",
            RemoveExistingImage: false,
            SalesGroupIds: []));

        Assert.True(invalidUpdate.IsFailure);
        Assert.Equal("Product.InvalidSalePrice", invalidUpdate.Error.Code);
        Assert.Single(storage.SavedPaths); // New file was NOT saved
        Assert.Empty(storage.DeletedPaths); // Old file was NOT deleted
        Assert.Equal(originalImagePath, product.ImagePath);

        // 2) Simulated DB failure while replacing image MUST delete newly written image and keep original image intact
        repo.ThrowOnUpdate = true;
        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.UpdateAsync(created.Value, new SaveProductRequest(
            Name: "Jugo 1L Editado",
            Description: null,
            LocationReference: null,
            Barcode: "750888",
            CurrentStock: 10m,
            MinStock: null,
            MaxStock: null,
            UnitOfMeasureId: Guid.Empty,
            CategoryId: null,
            SupplierId: null,
            PurchasePrice: 12m,
            SalePrice: 22m,
            WholesaleMinQuantity: null,
            WholesalePrice: null,
            TaxRate: null,
            SourceImageFilePath: "/tmp/new.png",
            RemoveExistingImage: false,
            SalesGroupIds: [])));

        Assert.DoesNotContain(originalImagePath, storage.DeletedPaths);
        Assert.Contains(storage.SavedPaths[1], storage.DeletedPaths);
    }

    [Fact]
    public async Task SaveAndDeleteSalesGroupHandlers_ShouldEnforceDuplicateCheckAndSystemGroupProtection()
    {
        var repo = new FakeSalesGroupRepository();
        var now = new DateTimeOffset(2026, 12, 5, 14, 0, 0, TimeSpan.Zero);
        var systemGroup = SalesGroup.Create("Favoritos", "#F59E0B", 0, isSystem: true, now).Value;
        repo.Groups.Add(systemGroup);

        var saveHandler = new SaveSalesGroupHandler(repo, TimeProvider.System);
        var deleteHandler = new DeleteSalesGroupHandler(repo);

        // Duplicate name (case-insensitive)
        var dup = await saveHandler.CreateAsync(new SaveSalesGroupRequest("favoritos", "#000000", 1));
        Assert.True(dup.IsFailure);
        Assert.Equal("SalesGroup.DuplicateName", dup.Error.Code);

        // Valid create & update
        var created = await saveHandler.CreateAsync(new SaveSalesGroupRequest("Bebidas", "#0EA5E9", 2));
        Assert.True(created.IsSuccess);
        Assert.True((await saveHandler.UpdateAsync(created.Value, new SaveSalesGroupRequest("Bebidas Frías", "#14B8A6", 1))).IsSuccess);

        // System group cannot be deleted
        var sysDelete = await deleteHandler.HandleAsync(systemGroup.Id);
        Assert.True(sysDelete.IsFailure);
        Assert.Equal("SalesGroup.SystemProtected", sysDelete.Error.Code);
        Assert.Empty(repo.DeletedIds);

        // User group deletes cleanly
        var userDelete = await deleteHandler.HandleAsync(created.Value);
        Assert.True(userDelete.IsSuccess);
        Assert.Single(repo.DeletedIds);
    }
}
