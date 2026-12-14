using DinaryPOS.Application;
using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Features.Categories.DeleteCategory;
using DinaryPOS.Application.Features.Categories.GetCategories;
using DinaryPOS.Application.Features.Categories.SaveCategory;
using DinaryPOS.Application.Features.Inventory.GetProductById;
using DinaryPOS.Application.Features.Inventory.QuickCreateLookup;
using DinaryPOS.Application.Features.Inventory.SaveProduct;
using DinaryPOS.Application.Features.SalesGroups.GetSalesGroups;
using DinaryPOS.Application.Features.SalesGroups.SaveSalesGroup;
using DinaryPOS.Application.Features.Suppliers.DeleteSupplier;
using DinaryPOS.Application.Features.Suppliers.GetSuppliers;
using DinaryPOS.Application.Features.Suppliers.SaveSupplier;
using DinaryPOS.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DinaryPOS.Infrastructure.Tests;

public sealed class CatalogManagementIntegrationTests : IAsyncLifetime
{
    private readonly string _tempDir;
    private readonly ServiceProvider _services;

    public CatalogManagementIntegrationTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"dinarypos-catalog-tests-{Guid.NewGuid():N}");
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
    public async Task Categories_CreateUpdateAndDelete_ShouldUnlinkProductsSafely()
    {
        var saveCategory = _services.GetRequiredService<SaveCategoryHandler>();
        var getCategories = _services.GetRequiredService<GetCategoriesHandler>();
        var deleteCategory = _services.GetRequiredService<DeleteCategoryHandler>();
        var saveProduct = _services.GetRequiredService<SaveProductHandler>();
        var getProductById = _services.GetRequiredService<GetProductByIdHandler>();

        var createResult = await saveCategory.CreateAsync(new SaveCategoryRequest("Lácteos", "Leche y derivados"));
        Assert.True(createResult.IsSuccess);
        var categoryId = createResult.Value;

        // Duplicate name check (accent/case-insensitive)
        var duplicateResult = await saveCategory.CreateAsync(new SaveCategoryRequest("lacteos", null));
        Assert.True(duplicateResult.IsFailure);
        Assert.Equal("Category.Duplicate", duplicateResult.Error.Code);

        // Link a product to this category
        var productResult = await saveProduct.CreateAsync(new SaveProductRequest(
            Name: "Leche entera 1L",
            Description: null,
            LocationReference: null,
            Barcode: null,
            CurrentStock: 10m,
            MinStock: null,
            MaxStock: null,
            UnitOfMeasureId: Guid.Empty,
            CategoryId: categoryId,
            SupplierId: null,
            PurchasePrice: null,
            SalePrice: 26m,
            WholesaleMinQuantity: null,
            WholesalePrice: null,
            TaxRate: null,
            SourceImageFilePath: null,
            RemoveExistingImage: false,
            SalesGroupIds: []));
        Assert.True(productResult.IsSuccess);

        // Update category
        var updateResult = await saveCategory.UpdateAsync(categoryId, new SaveCategoryRequest("Lácteos y Quesos", "Productos refrigerados"));
        Assert.True(updateResult.IsSuccess);

        // Verify product count & search
        var found = await getCategories.HandleAsync(new CategoryFilter("quesos"));
        var item = Assert.Single(found);
        Assert.Equal("Lácteos y Quesos", item.Name);
        Assert.Equal(1, item.ProductCount);

        // Hard delete: category is removed and linked product keeps existing with CategoryId == null
        Assert.True((await deleteCategory.HandleAsync(categoryId)).IsSuccess);
        Assert.Empty(await getCategories.HandleAsync(new CategoryFilter()));

        var productAfterDelete = await getProductById.HandleAsync(productResult.Value);
        Assert.NotNull(productAfterDelete);
        Assert.Null(productAfterDelete.CategoryId);
    }

    [Fact]
    public async Task Suppliers_CreateUpdateAndDelete_ShouldUnlinkProductsSafely()
    {
        var saveSupplier = _services.GetRequiredService<SaveSupplierHandler>();
        var getSuppliers = _services.GetRequiredService<GetSuppliersHandler>();
        var deleteSupplier = _services.GetRequiredService<DeleteSupplierHandler>();
        var saveProduct = _services.GetRequiredService<SaveProductHandler>();
        var getProductById = _services.GetRequiredService<GetProductByIdHandler>();

        var createResult = await saveSupplier.CreateAsync(new SaveSupplierRequest(
            Name: "Distribuidora del Sur",
            ContactName: "María López",
            Phone: "55-1111-2222",
            Email: "ventas@sur.mx",
            Notes: "Entrega martes y viernes"));
        Assert.True(createResult.IsSuccess);
        var supplierId = createResult.Value;

        // Duplicate name check
        var duplicateResult = await saveSupplier.CreateAsync(new SaveSupplierRequest(
            Name: "distribuidora del sur",
            ContactName: null,
            Phone: null,
            Email: null,
            Notes: null));
        Assert.True(duplicateResult.IsFailure);
        Assert.Equal("Supplier.Duplicate", duplicateResult.Error.Code);

        // Link a product to this supplier
        var productResult = await saveProduct.CreateAsync(new SaveProductRequest(
            Name: "Arroz 1kg",
            Description: null,
            LocationReference: null,
            Barcode: null,
            CurrentStock: 15m,
            MinStock: null,
            MaxStock: null,
            UnitOfMeasureId: Guid.Empty,
            CategoryId: null,
            SupplierId: supplierId,
            PurchasePrice: null,
            SalePrice: 30m,
            WholesaleMinQuantity: null,
            WholesalePrice: null,
            TaxRate: null,
            SourceImageFilePath: null,
            RemoveExistingImage: false,
            SalesGroupIds: []));
        Assert.True(productResult.IsSuccess);

        // Update supplier
        var updateResult = await saveSupplier.UpdateAsync(supplierId, new SaveSupplierRequest(
            Name: "Distribuidora del Sur S.A.",
            ContactName: "María López",
            Phone: "55-9999-0000",
            Email: "pedidos@sur.mx",
            Notes: "Entrega lunes"));
        Assert.True(updateResult.IsSuccess);

        // Search by contact name / phone
        var found = await getSuppliers.HandleAsync(new SupplierFilter("maria lopez"));
        var item = Assert.Single(found);
        Assert.Equal("Distribuidora del Sur S.A.", item.Name);
        Assert.Equal("55-9999-0000", item.Phone);
        Assert.Equal(1, item.ProductCount);

        // Hard delete: supplier is removed and linked product keeps existing with SupplierId == null
        Assert.True((await deleteSupplier.HandleAsync(supplierId)).IsSuccess);
        Assert.Empty(await getSuppliers.HandleAsync(new SupplierFilter()));

        var productAfterDelete = await getProductById.HandleAsync(productResult.Value);
        Assert.NotNull(productAfterDelete);
        Assert.Null(productAfterDelete.SupplierId);
    }

    [Fact]
    public async Task GetSuppliers_ShouldOrderCaseInsensitively()
    {
        var saveSupplier = _services.GetRequiredService<SaveSupplierHandler>();
        var getSuppliers = _services.GetRequiredService<GetSuppliersHandler>();

        Assert.True((await saveSupplier.CreateAsync(new SaveSupplierRequest("Zeta Distribución", null, null, null, null))).IsSuccess);
        Assert.True((await saveSupplier.CreateAsync(new SaveSupplierRequest("abarrotes Central", null, null, null, null))).IsSuccess);
        Assert.True((await saveSupplier.CreateAsync(new SaveSupplierRequest("Bodega Norte", null, null, null, null))).IsSuccess);

        var suppliers = await getSuppliers.HandleAsync(new SupplierFilter());
        Assert.Equal(
            ["abarrotes Central", "Bodega Norte", "Zeta Distribución"],
            suppliers.Select(s => s.Name).ToArray());
    }

    [Fact]
    public async Task CategoriesSalesGroupsAndQuickCreateLookup_ShouldOrderNoCaseAndDetectDuplicates()
    {
        var getCategories = _services.GetRequiredService<GetCategoriesHandler>();
        var saveSalesGroup = _services.GetRequiredService<SaveSalesGroupHandler>();
        var getSalesGroups = _services.GetRequiredService<GetSalesGroupsHandler>();
        var quickCreate = _services.GetRequiredService<QuickCreateLookupHandler>();

        Assert.True((await quickCreate.CreateCategoryAsync("Lácteos")).IsSuccess);
        Assert.True((await quickCreate.CreateCategoryAsync("abarrotes")).IsSuccess);
        var dupCategory = await quickCreate.CreateCategoryAsync("lácteos");
        Assert.True(dupCategory.IsFailure);
        Assert.Equal("Category.Duplicate", dupCategory.Error.Code);

        var categories = await getCategories.HandleAsync(new CategoryFilter());
        Assert.Equal(["abarrotes", "Lácteos"], categories.Select(c => c.Name).ToArray());

        Assert.True((await saveSalesGroup.CreateAsync(new SaveSalesGroupRequest("Zonas", null, 5))).IsSuccess);
        Assert.True((await saveSalesGroup.CreateAsync(new SaveSalesGroupRequest("bebidas", null, 5))).IsSuccess);
        var createdGroup = await quickCreate.CreateSalesGroupAsync("Ofertas");
        Assert.True(createdGroup.IsSuccess);

        var dupGroup = await quickCreate.CreateSalesGroupAsync("ofertas");
        Assert.True(dupGroup.IsFailure);
        Assert.Equal("SalesGroup.Duplicate", dupGroup.Error.Code);

        var groups = await getSalesGroups.HandleAsync(new SalesGroupFilter());
        var tiedOrder = groups.Where(g => g.DisplayOrder == 5).Select(g => g.Name).ToArray();
        Assert.Equal(["bebidas", "Zonas"], tiedOrder);
    }
}
