using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Abstractions.Storage;

namespace DinaryPOS.Application.Features.Inventory.GetProductById;

public sealed record ProductDetailDto(
    Guid Id,
    string Name,
    string? Description,
    string? LocationReference,
    string? Barcode,
    decimal CurrentStock,
    decimal? MinStock,
    decimal? MaxStock,
    Guid UnitOfMeasureId,
    Guid? CategoryId,
    Guid? SupplierId,
    decimal? PurchasePrice,
    decimal SalePrice,
    decimal? WholesaleMinQuantity,
    decimal? WholesalePrice,
    decimal? TaxRate,
    string? ImagePath,
    string? ImageAbsolutePath,
    bool IsActive,
    IReadOnlyList<Guid> SalesGroupIds);

public sealed class GetProductByIdHandler
{
    private readonly IInventoryRepository _repository;
    private readonly IProductImageStorage _imageStorage;

    public GetProductByIdHandler(
        IInventoryRepository repository,
        IProductImageStorage imageStorage)
    {
        _repository = repository;
        _imageStorage = imageStorage;
    }

    public async Task<ProductDetailDto?> HandleAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var p = await _repository.GetProductByIdAsync(id, cancellationToken);
        if (p is null)
        {
            return null;
        }

        return new ProductDetailDto(
            Id: p.Id,
            Name: p.Name,
            Description: p.Description,
            LocationReference: p.LocationReference,
            Barcode: p.Barcode,
            CurrentStock: p.CurrentStock,
            MinStock: p.MinStock,
            MaxStock: p.MaxStock,
            UnitOfMeasureId: p.UnitOfMeasureId,
            CategoryId: p.CategoryId,
            SupplierId: p.SupplierId,
            PurchasePrice: p.PurchasePrice,
            SalePrice: p.SalePrice,
            WholesaleMinQuantity: p.WholesaleMinQuantity,
            WholesalePrice: p.WholesalePrice,
            TaxRate: p.TaxRate,
            ImagePath: p.ImagePath,
            ImageAbsolutePath: _imageStorage.ResolveAbsolutePath(p.ImagePath),
            IsActive: p.IsActive,
            SalesGroupIds: p.SalesGroupLinks.Select(l => l.SalesGroupId).ToList());
    }
}
