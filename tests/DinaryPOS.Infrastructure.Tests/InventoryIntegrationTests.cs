using DinaryPOS.Application;
using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Features.Inventory.AdjustStock;
using DinaryPOS.Application.Features.Inventory.GetInventoryLookups;
using DinaryPOS.Application.Features.Inventory.GetProductById;
using DinaryPOS.Application.Features.Inventory.GetProducts;
using DinaryPOS.Application.Features.Inventory.QuickCreateLookup;
using DinaryPOS.Application.Features.Inventory.SaveProduct;
using DinaryPOS.Application.Features.Inventory.SetProductActive;
using DinaryPOS.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DinaryPOS.Infrastructure.Tests;

public sealed class InventoryIntegrationTests : IAsyncLifetime
{
    private readonly string _tempDir;
    private readonly ServiceProvider _services;
    private readonly GetProductsHandler _getProducts;
    private readonly GetProductByIdHandler _getProductById;
    private readonly GetInventoryLookupsHandler _getLookups;
    private readonly SaveProductHandler _saveProduct;
    private readonly SetProductActiveHandler _setProductActive;
    private readonly AdjustStockHandler _adjustStock;
    private readonly QuickCreateLookupHandler _quickCreateLookup;

    public InventoryIntegrationTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"dinarypos-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        var dbPath = Path.Combine(_tempDir, "test.db");

        var collection = new ServiceCollection();
        collection
            .AddApplication()
            .AddInfrastructure(
                sqliteConnectionString: $"Data Source={dbPath}",
                dataDirectory: _tempDir);

        _services = collection.BuildServiceProvider();
        _getProducts = _services.GetRequiredService<GetProductsHandler>();
        _getProductById = _services.GetRequiredService<GetProductByIdHandler>();
        _getLookups = _services.GetRequiredService<GetInventoryLookupsHandler>();
        _saveProduct = _services.GetRequiredService<SaveProductHandler>();
        _setProductActive = _services.GetRequiredService<SetProductActiveHandler>();
        _adjustStock = _services.GetRequiredService<AdjustStockHandler>();
        _quickCreateLookup = _services.GetRequiredService<QuickCreateLookupHandler>();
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
    public async Task Initialize_ShouldSeedDefaultPieceUnitAndFavoritesGroup()
    {
        var lookups = await _getLookups.HandleAsync();

        var defaultUnit = Assert.Single(lookups.Units, u => u.IsDefault);
        Assert.Equal("Pieza", defaultUnit.Name);
        Assert.Equal("pz", defaultUnit.Symbol);

        var favorites = Assert.Single(lookups.SalesGroups, g => g.IsSystem);
        Assert.Equal("Favoritos", favorites.Name);
    }

    [Fact]
    public async Task CreateUpdateAndFilterProduct_ShouldPersistAllFieldsAndSalesGroups()
    {
        var category = (await _quickCreateLookup.CreateCategoryAsync("Bebidas")).Value;
        var supplier = (await _quickCreateLookup.CreateSupplierAsync("Distribuidora Norte")).Value;
        var customGroup = (await _quickCreateLookup.CreateSalesGroupAsync("Refrigerados")).Value;
        var lookups = await _getLookups.HandleAsync();
        var favoritesId = lookups.SalesGroups.Single(g => g.Name == "Favoritos").Id;

        var fakeImageSource = Path.Combine(_tempDir, "source.png");
        await File.WriteAllBytesAsync(fakeImageSource, [0x89, 0x50, 0x4E, 0x47]);

        var createResult = await _saveProduct.CreateAsync(new SaveProductRequest(
            Name: "Refresco Naranja 600ml",
            Description: "Envase PET",
            LocationReference: "Refrigerador 1, Nivel 2",
            Barcode: "7501055300011",
            CurrentStock: 12.5m,
            MinStock: 5m,
            MaxStock: 40m,
            UnitOfMeasureId: Guid.Empty, // Should resolve to default Pieza
            CategoryId: category.Id,
            SupplierId: supplier.Id,
            PurchasePrice: 11.50m,
            SalePrice: 18.00m,
            WholesaleMinQuantity: 6m,
            WholesalePrice: 15.50m,
            TaxRate: 16m,
            SourceImageFilePath: fakeImageSource,
            RemoveExistingImage: false,
            SalesGroupIds: [favoritesId, customGroup.Id]));

        Assert.True(createResult.IsSuccess);
        var productId = createResult.Value;

        // Filter by accent-insensitive search on location reference
        var byLocation = await _getProducts.HandleAsync(new ProductFilter(SearchText: "refrigerador 1"));
        var item = Assert.Single(byLocation);
        Assert.Equal("Pieza", item.UnitName);
        Assert.Equal("Bebidas", item.CategoryName);
        Assert.Equal("Distribuidora Norte", item.SupplierName);
        Assert.Equal(20.88m, item.SalePriceWithTax);
        Assert.NotNull(item.ImageAbsolutePath);
        Assert.True(File.Exists(item.ImageAbsolutePath));
        Assert.Contains("Favoritos", item.SalesGroupNames);
        Assert.Contains("Refrigerados", item.SalesGroupNames);

        // Filter by SalesGroup
        var byGroup = await _getProducts.HandleAsync(new ProductFilter(SalesGroupId: customGroup.Id));
        Assert.Single(byGroup);

        // Update product: remove custom group, turn off tax, adjust stock into negative
        var detail = await _getProductById.HandleAsync(productId);
        Assert.NotNull(detail);

        var updateResult = await _saveProduct.UpdateAsync(productId, new SaveProductRequest(
            Name: "Refresco Naranja 600ml",
            Description: "Actualizado",
            LocationReference: "Anaquel 4",
            Barcode: "7501055300011",
            CurrentStock: 1m,
            MinStock: 5m,
            MaxStock: 40m,
            UnitOfMeasureId: detail.UnitOfMeasureId,
            CategoryId: category.Id,
            SupplierId: supplier.Id,
            PurchasePrice: 11.50m,
            SalePrice: 19.00m,
            WholesaleMinQuantity: null,
            WholesalePrice: null,
            TaxRate: null,
            SourceImageFilePath: null,
            RemoveExistingImage: false,
            SalesGroupIds: [favoritesId]));

        Assert.True(updateResult.IsSuccess);

        var adjustResult = await _adjustStock.HandleAsync(productId, -3.5m);
        Assert.True(adjustResult.IsSuccess);

        var lowStock = await _getProducts.HandleAsync(new ProductFilter(Status: ProductStatusFilter.LowStockOnly));
        var updatedItem = Assert.Single(lowStock);
        Assert.Equal(-2.5m, updatedItem.CurrentStock);
        Assert.Null(updatedItem.TaxRate);
        Assert.Single(updatedItem.SalesGroupNames, "Favoritos");
    }

    [Fact]
    public async Task BarcodeUniqueness_ShouldBlockActiveDuplicatesAndAllowReuseAfterSoftDelete()
    {
        var first = await _saveProduct.CreateAsync(new SaveProductRequest(
            Name: "Producto A",
            Description: null,
            LocationReference: null,
            Barcode: "123456789",
            CurrentStock: 5m,
            MinStock: null,
            MaxStock: null,
            UnitOfMeasureId: Guid.Empty,
            CategoryId: null,
            SupplierId: null,
            PurchasePrice: null,
            SalePrice: 10m,
            WholesaleMinQuantity: null,
            WholesalePrice: null,
            TaxRate: null,
            SourceImageFilePath: null,
            RemoveExistingImage: false,
            SalesGroupIds: []));

        Assert.True(first.IsSuccess);

        var duplicate = await _saveProduct.CreateAsync(new SaveProductRequest(
            Name: "Producto B",
            Description: null,
            LocationReference: null,
            Barcode: "123456789",
            CurrentStock: 2m,
            MinStock: null,
            MaxStock: null,
            UnitOfMeasureId: Guid.Empty,
            CategoryId: null,
            SupplierId: null,
            PurchasePrice: null,
            SalePrice: 12m,
            WholesaleMinQuantity: null,
            WholesalePrice: null,
            TaxRate: null,
            SourceImageFilePath: null,
            RemoveExistingImage: false,
            SalesGroupIds: []));

        Assert.True(duplicate.IsFailure);
        Assert.Equal("Product.DuplicateBarcode", duplicate.Error.Code);

        // Soft-delete first product
        var deactivate = await _setProductActive.HandleAsync(first.Value, isActive: false);
        Assert.True(deactivate.IsSuccess);

        // Now barcode can be assigned to a new active product
        var reused = await _saveProduct.CreateAsync(new SaveProductRequest(
            Name: "Producto B",
            Description: null,
            LocationReference: null,
            Barcode: "123456789",
            CurrentStock: 2m,
            MinStock: null,
            MaxStock: null,
            UnitOfMeasureId: Guid.Empty,
            CategoryId: null,
            SupplierId: null,
            PurchasePrice: null,
            SalePrice: 12m,
            WholesaleMinQuantity: null,
            WholesalePrice: null,
            TaxRate: null,
            SourceImageFilePath: null,
            RemoveExistingImage: false,
            SalesGroupIds: []));

        Assert.True(reused.IsSuccess);

        var active = await _getProducts.HandleAsync(new ProductFilter(Status: ProductStatusFilter.ActiveOnly));
        var inactive = await _getProducts.HandleAsync(new ProductFilter(Status: ProductStatusFilter.InactiveOnly));
        Assert.Single(active, p => p.Name == "Producto B");
        Assert.Single(inactive, p => p.Name == "Producto A");
    }
}
