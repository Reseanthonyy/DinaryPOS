using DinaryPOS.Domain.Common;

namespace DinaryPOS.Application.Features.Inventory;

public interface IInventoryService
{
    Task<IReadOnlyList<ProductListItemDto>> GetProductsAsync(ProductFilter filter, CancellationToken cancellationToken = default);

    Task<ProductDetailDto?> GetProductByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<InventoryLookupsDto> GetLookupsAsync(CancellationToken cancellationToken = default);

    Task<Result<Guid>> CreateProductAsync(SaveProductRequest request, CancellationToken cancellationToken = default);

    Task<Result> UpdateProductAsync(Guid id, SaveProductRequest request, CancellationToken cancellationToken = default);

    Task<Result> SetProductActiveAsync(Guid id, bool isActive, CancellationToken cancellationToken = default);

    Task<Result> AdjustStockAsync(Guid id, decimal delta, CancellationToken cancellationToken = default);

    Task<Result<LookupItemDto>> QuickCreateCategoryAsync(string name, CancellationToken cancellationToken = default);

    Task<Result<LookupItemDto>> QuickCreateSupplierAsync(string name, CancellationToken cancellationToken = default);

    Task<Result<SalesGroupLookupDto>> QuickCreateSalesGroupAsync(string name, string? colorHex = null, CancellationToken cancellationToken = default);
}
