using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Application.Features.Inventory.BulkUpdateProducts;
using DinaryPOS.Application.Features.Inventory.GetInventoryLookups;
using DinaryPOS.Application.Features.Inventory.GetProducts;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Inventory;

namespace DinaryPOS.Application.Abstractions.Persistence;

public interface IInventoryRepository
{
    Task<IReadOnlyList<Product>> GetProductsAsync(ProductFilter filter, CancellationToken cancellationToken = default);

    Task<(PagedResult<Product> Page, int LowStockCount)> GetProductsPageAsync(
        ProductFilter filter,
        PageRequest pageRequest,
        CancellationToken cancellationToken = default);

    Task<Product?> GetProductByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<bool> ActiveBarcodeExistsAsync(string barcode, Guid? excludeProductId = null, CancellationToken cancellationToken = default);

    Task AddProductAsync(Product product, CancellationToken cancellationToken = default);

    Task UpdateProductAsync(Product product, CancellationToken cancellationToken = default);

    Task<InventoryLookupsDto> GetLookupsAsync(CancellationToken cancellationToken = default);

    Task<Guid> GetDefaultUnitIdAsync(CancellationToken cancellationToken = default);

    Task<bool> CategoryNameExistsAsync(string name, CancellationToken cancellationToken = default);

    Task AddCategoryAsync(Category category, CancellationToken cancellationToken = default);

    Task<bool> SupplierNameExistsAsync(string name, CancellationToken cancellationToken = default);

    Task AddSupplierAsync(Supplier supplier, CancellationToken cancellationToken = default);

    Task<bool> SalesGroupNameExistsAsync(string name, CancellationToken cancellationToken = default);

    Task<int> GetNextSalesGroupDisplayOrderAsync(CancellationToken cancellationToken = default);

    Task AddSalesGroupAsync(SalesGroup salesGroup, CancellationToken cancellationToken = default);

    Task<Result<BulkUpdateProductsResult>> BulkUpdateProductsAsync(
        BulkUpdateProductsRequest request,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken = default);
}
