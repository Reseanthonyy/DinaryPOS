using DinaryPOS.Application;
using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Application.Features.Inventory.BulkUpdateProducts;
using DinaryPOS.Application.Features.Inventory.ExportProducts;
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
            CurrentStock: -2.5m,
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

    [Fact]
    public async Task GetProductsPage_ShouldSupportPaginationSupplierFilterAndDecimalSortingInSqlite()
    {
        var supBimbo = (await _quickCreateLookup.CreateSupplierAsync("Bimbo")).Value;
        var supCoca = (await _quickCreateLookup.CreateSupplierAsync("Coca-Cola")).Value;

        async Task CreateAsync(string name, string barcode, Guid? supplierId, decimal? purchase, decimal sale, decimal stock, decimal? minStock, string? loc)
        {
            var res = await _saveProduct.CreateAsync(new SaveProductRequest(
                Name: name,
                Description: null,
                LocationReference: loc,
                Barcode: barcode,
                CurrentStock: stock,
                MinStock: minStock,
                MaxStock: null,
                UnitOfMeasureId: Guid.Empty,
                CategoryId: null,
                SupplierId: supplierId,
                PurchasePrice: purchase,
                SalePrice: sale,
                WholesaleMinQuantity: null,
                WholesalePrice: null,
                TaxRate: null,
                SourceImageFilePath: null,
                RemoveExistingImage: false,
                SalesGroupIds: []));
            Assert.True(res.IsSuccess);
        }

        // Include 9.50 vs 100.00 to verify numeric decimal sorting (NOT string lexicographical "100.00" < "9.50")
        await CreateAsync("Agua Natural", "7503", supCoca.Id, 6.00m, 9.50m, 2m, 5m, "Pasillo 3");
        await CreateAsync("Caja Mayoreo", "7501", supBimbo.Id, 75.00m, 100.00m, 15m, 3m, "Bodega");
        await CreateAsync("Botana", "7504", null, 12.00m, 20.00m, 1m, 4m, "Pasillo 1");
        await CreateAsync("Donas", "7502", supBimbo.Id, 14.00m, 22.00m, 8m, 2m, "Anaquel 2");

        // 1. Offset pagination (page size 2) + global LowStockCount
        var page1 = await _getProducts.HandlePageAsync(
            new ProductFilter(SortBy: ProductSortColumn.Name, SortDirection: SortDirection.Ascending),
            new PageRequest(PageNumber: 1, PageSize: 2));
        Assert.Equal(4, page1.Page.TotalCount);
        Assert.Equal(2, page1.Page.TotalPages);
        Assert.Equal(2, page1.LowStockCount); // Agua Natural (2<=5) and Botana (1<=4)
        Assert.Equal(["Agua Natural", "Botana"], page1.Page.Items.Select(i => i.Name).ToArray());

        var page2 = await _getProducts.HandlePageAsync(
            new ProductFilter(SortBy: ProductSortColumn.Name, SortDirection: SortDirection.Ascending),
            new PageRequest(PageNumber: 2, PageSize: 2));
        Assert.Equal(["Caja Mayoreo", "Donas"], page2.Page.Items.Select(i => i.Name).ToArray());

        // 2. Numeric decimal sorting on SalePrice (Ascending: 9.50, 20, 22, 100)
        var byPriceAsc = await _getProducts.HandlePageAsync(
            new ProductFilter(SortBy: ProductSortColumn.SalePrice, SortDirection: SortDirection.Ascending),
            new PageRequest(PageNumber: 1, PageSize: null));
        Assert.Equal([9.50m, 20.00m, 22.00m, 100.00m], byPriceAsc.Page.Items.Select(i => i.SalePrice).ToArray());

        // 3. Supplier sorting (including null supplier safely via SQLite EF) & Descending CurrentStock
        var bySupplier = await _getProducts.HandlePageAsync(
            new ProductFilter(SortBy: ProductSortColumn.Supplier, SortDirection: SortDirection.Descending),
            new PageRequest(PageNumber: 1, PageSize: null));
        Assert.Equal("Coca-Cola", bySupplier.Page.Items[0].SupplierName);

        var byStockDesc = await _getProducts.HandlePageAsync(
            new ProductFilter(SortBy: ProductSortColumn.CurrentStock, SortDirection: SortDirection.Descending),
            new PageRequest(PageNumber: 1, PageSize: null));
        Assert.Equal([15m, 8m, 2m, 1m], byStockDesc.Page.Items.Select(i => i.CurrentStock).ToArray());

        // 4. Filter by SupplierId
        var onlyBimbo = await _getProducts.HandlePageAsync(
            new ProductFilter(SupplierId: supBimbo.Id, SortBy: ProductSortColumn.PurchasePrice, SortDirection: SortDirection.Ascending),
            new PageRequest(PageNumber: 1, PageSize: 25));
        Assert.Equal(2, onlyBimbo.Page.TotalCount);
        Assert.Equal(["Donas", "Caja Mayoreo"], onlyBimbo.Page.Items.Select(i => i.Name).ToArray());
    }

    [Fact]
    public async Task GetProductsPage_AccentInsensitiveSearchWithPaginationAndSort_ShouldHydrateExactOrderedPage()
    {
        var sup = (await _quickCreateLookup.CreateSupplierAsync("Lácteos del Sur")).Value;

        async Task CreateAsync(string name, string barcode, decimal sale)
        {
            var res = await _saveProduct.CreateAsync(new SaveProductRequest(
                Name: name,
                Description: null,
                LocationReference: "Pasillo A",
                Barcode: barcode,
                CurrentStock: 10m,
                MinStock: 2m,
                MaxStock: null,
                UnitOfMeasureId: Guid.Empty,
                CategoryId: null,
                SupplierId: sup.Id,
                PurchasePrice: null,
                SalePrice: sale,
                WholesaleMinQuantity: null,
                WholesalePrice: null,
                TaxRate: null,
                SourceImageFilePath: null,
                RemoveExistingImage: false,
                SalesGroupIds: []));
            Assert.True(res.IsSuccess);
        }

        await CreateAsync("Plátano Macho", "75091", 25.00m);
        await CreateAsync("Plátano Dominico", "75092", 32.00m);
        await CreateAsync("Café Soluble", "75093", 65.00m);
        await CreateAsync("Harina de Plátano", "75094", 42.00m);

        // Searching "platano" without accent should match the 3 banana products, sorted by SalePrice DESC, paged cleanly
        var page1 = await _getProducts.HandlePageAsync(
            new ProductFilter(SearchText: "platano", SortBy: ProductSortColumn.SalePrice, SortDirection: SortDirection.Descending),
            new PageRequest(PageNumber: 1, PageSize: 2));

        Assert.Equal(3, page1.Page.TotalCount);
        Assert.Equal(["Harina de Plátano", "Plátano Dominico"], page1.Page.Items.Select(i => i.Name).ToArray());
        Assert.Equal("Lácteos del Sur", page1.Page.Items[0].SupplierName);

        var page2 = await _getProducts.HandlePageAsync(
            new ProductFilter(SearchText: "platano", SortBy: ProductSortColumn.SalePrice, SortDirection: SortDirection.Descending),
            new PageRequest(PageNumber: 2, PageSize: 2));

        var remaining = Assert.Single(page2.Page.Items);
        Assert.Equal("Plátano Macho", remaining.Name);
    }

    [Fact]
    public async Task BulkUpdateProducts_ShouldUpdateSupplierUnitCategorySalesGroupAndFilteredDeleteInSqlite()
    {
        var bulkHandler = _services.GetRequiredService<BulkUpdateProductsHandler>();
        var sup = (await _quickCreateLookup.CreateSupplierAsync("Distribuidora Central")).Value;
        var cat = (await _quickCreateLookup.CreateCategoryAsync("Lácteos")).Value;
        var group = (await _quickCreateLookup.CreateSalesGroupAsync("Ofertas")).Value;
        var lookups = await _getLookups.HandleAsync();
        var cajaUnit = lookups.Units.Single(u => u.Symbol == "cja");

        async Task<Guid> CreateAsync(string name, string barcode)
        {
            var res = await _saveProduct.CreateAsync(new SaveProductRequest(
                Name: name,
                Description: null,
                LocationReference: null,
                Barcode: barcode,
                CurrentStock: 10m,
                MinStock: 1m,
                MaxStock: null,
                UnitOfMeasureId: Guid.Empty,
                CategoryId: null,
                SupplierId: null,
                PurchasePrice: null,
                SalePrice: 20m,
                WholesaleMinQuantity: null,
                WholesalePrice: null,
                TaxRate: null,
                SourceImageFilePath: null,
                RemoveExistingImage: false,
                SalesGroupIds: []));
            Assert.True(res.IsSuccess);
            return res.Value;
        }

        var id1 = await CreateAsync("Leche Entera", "75101");
        var id2 = await CreateAsync("Leche Deslactosada", "75102");
        var id3 = await CreateAsync("Pan Tostado", "75103");

        // 1. Bulk assign supplier to id1 and id2
        var supRes = await bulkHandler.HandleAsync(new BulkUpdateProductsRequest(
            BulkProductActionType.AssignSupplier,
            new BulkProductSelection(ApplyToFilter: false, SelectedIds: [id1, id2]),
            sup.Id));
        Assert.True(supRes.IsSuccess);
        Assert.Equal(2, supRes.Value.AffectedCount);

        // 2. Bulk change UnitOfMeasure and Category on id1
        var unitRes = await bulkHandler.HandleAsync(new BulkUpdateProductsRequest(
            BulkProductActionType.ChangeUnitOfMeasure,
            new BulkProductSelection(ApplyToFilter: false, SelectedIds: [id1]),
            cajaUnit.Id));
        Assert.True(unitRes.IsSuccess);

        var catRes = await bulkHandler.HandleAsync(new BulkUpdateProductsRequest(
            BulkProductActionType.AssignCategory,
            new BulkProductSelection(ApplyToFilter: false, SelectedIds: [id1]),
            cat.Id));
        Assert.True(catRes.IsSuccess);

        // 3. Bulk add to SalesGroup idempotently (id1 first, then [id1, id2, id3] -> only 2 new links)
        var grpFirst = await bulkHandler.HandleAsync(new BulkUpdateProductsRequest(
            BulkProductActionType.AddToSalesGroup,
            new BulkProductSelection(ApplyToFilter: false, SelectedIds: [id1]),
            group.Id));
        Assert.True(grpFirst.IsSuccess);
        Assert.Equal(1, grpFirst.Value.AffectedCount);

        var grpSecond = await bulkHandler.HandleAsync(new BulkUpdateProductsRequest(
            BulkProductActionType.AddToSalesGroup,
            new BulkProductSelection(ApplyToFilter: false, SelectedIds: [id1, id2, id3]),
            group.Id));
        Assert.True(grpSecond.IsSuccess);
        Assert.Equal(2, grpSecond.Value.AffectedCount);

        var p1 = (await _getProducts.HandleAsync(new ProductFilter(SearchText: "Leche Entera"))).Single();
        Assert.Equal("Distribuidora Central", p1.SupplierName);
        Assert.Equal("Caja", p1.UnitName);
        Assert.Equal("Lácteos", p1.CategoryName);
        Assert.Contains("Ofertas", p1.SalesGroupNames);

        // 4. Bulk SoftDelete applying to search filter "Leche" while excluding id1 -> deletes ONLY id2
        var delRes = await bulkHandler.HandleAsync(new BulkUpdateProductsRequest(
            BulkProductActionType.SoftDelete,
            new BulkProductSelection(
                ApplyToFilter: true,
                SelectedIds: [],
                Filter: new ProductFilter(SearchText: "leche"),
                ExcludedIds: [id1])));
        Assert.True(delRes.IsSuccess);
        Assert.Equal(1, delRes.Value.AffectedCount);

        var active = await _getProducts.HandleAsync(new ProductFilter(Status: ProductStatusFilter.ActiveOnly));
        Assert.Equal(2, active.Count); // id1 and id3 remain active; id2 was soft-deleted
        Assert.DoesNotContain(active, p => p.Id == id2);
    }

    [Fact]
    public async Task SaveProduct_DuplicateBarcodeDifferentCase_ShouldFailConflict()
    {
        var first = await _saveProduct.CreateAsync(new SaveProductRequest(
            Name: "Producto Alfa",
            Description: null,
            LocationReference: null,
            Barcode: "ABC-777",
            CurrentStock: 5m,
            MinStock: null,
            MaxStock: null,
            UnitOfMeasureId: Guid.Empty,
            CategoryId: null,
            SupplierId: null,
            PurchasePrice: 10m,
            SalePrice: 15m,
            WholesaleMinQuantity: null,
            WholesalePrice: null,
            TaxRate: null,
            SourceImageFilePath: null,
            RemoveExistingImage: false,
            SalesGroupIds: []));
        Assert.True(first.IsSuccess);

        var duplicateLower = await _saveProduct.CreateAsync(new SaveProductRequest(
            Name: "Producto Beta",
            Description: null,
            LocationReference: null,
            Barcode: "abc-777",
            CurrentStock: 3m,
            MinStock: null,
            MaxStock: null,
            UnitOfMeasureId: Guid.Empty,
            CategoryId: null,
            SupplierId: null,
            PurchasePrice: 10m,
            SalePrice: 16m,
            WholesaleMinQuantity: null,
            WholesalePrice: null,
            TaxRate: null,
            SourceImageFilePath: null,
            RemoveExistingImage: false,
            SalesGroupIds: []));

        Assert.True(duplicateLower.IsFailure);
        Assert.Equal("Product.DuplicateBarcode", duplicateLower.Error.Code);
    }

    [Fact]
    public async Task GetLookups_AndCountProducts_ShouldSortNoCaseAndCountEfficiently()
    {
        var exportHandler = _services.GetRequiredService<ExportProductsHandler>();

        var catZ = (await _quickCreateLookup.CreateCategoryAsync("Zapatos")).Value;
        var catA = (await _quickCreateLookup.CreateCategoryAsync("abarrotes")).Value;
        var supZ = (await _quickCreateLookup.CreateSupplierAsync("Zeta Proveedor")).Value;
        var supA = (await _quickCreateLookup.CreateSupplierAsync("alimentos del Norte")).Value;

        Assert.True((await _saveProduct.CreateAsync(new SaveProductRequest(
            Name: "Arroz 1kg",
            Description: null,
            LocationReference: null,
            Barcode: "7505001",
            CurrentStock: 2m,
            MinStock: 5m,
            MaxStock: null,
            UnitOfMeasureId: Guid.Empty,
            CategoryId: catA.Id,
            SupplierId: supA.Id,
            PurchasePrice: 20m,
            SalePrice: 30m,
            WholesaleMinQuantity: null,
            WholesalePrice: null,
            TaxRate: null,
            SourceImageFilePath: null,
            RemoveExistingImage: false,
            SalesGroupIds: []))).IsSuccess);

        Assert.True((await _saveProduct.CreateAsync(new SaveProductRequest(
            Name: "Frijol 1kg",
            Description: null,
            LocationReference: null,
            Barcode: "7505002",
            CurrentStock: 20m,
            MinStock: 5m,
            MaxStock: null,
            UnitOfMeasureId: Guid.Empty,
            CategoryId: catZ.Id,
            SupplierId: supZ.Id,
            PurchasePrice: 25m,
            SalePrice: 35m,
            WholesaleMinQuantity: null,
            WholesalePrice: null,
            TaxRate: null,
            SourceImageFilePath: null,
            RemoveExistingImage: false,
            SalesGroupIds: []))).IsSuccess);

        var lookups = await _getLookups.HandleAsync();
        Assert.Equal(["abarrotes", "Zapatos"], lookups.Categories.Select(c => c.Name).ToArray());
        Assert.Equal(["alimentos del Norte", "Zeta Proveedor"], lookups.Suppliers.Select(s => s.Name).ToArray());

        Assert.Equal(2, await exportHandler.CountMatchingAsync(new ExportProductsFilter(null, null, LowStockOnly: false)));
        Assert.Equal(1, await exportHandler.CountMatchingAsync(new ExportProductsFilter(null, null, LowStockOnly: true)));
        Assert.Equal(1, await exportHandler.CountMatchingAsync(new ExportProductsFilter(supA.Id, catA.Id, LowStockOnly: false)));
    }
}
