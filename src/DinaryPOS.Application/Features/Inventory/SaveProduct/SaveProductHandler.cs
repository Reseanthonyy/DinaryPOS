using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Abstractions.Storage;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Inventory;

namespace DinaryPOS.Application.Features.Inventory.SaveProduct;

public sealed record SaveProductRequest(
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
    string? SourceImageFilePath,
    bool RemoveExistingImage,
    IReadOnlyList<Guid> SalesGroupIds);

public sealed class SaveProductHandler
{
    private readonly IInventoryRepository _repository;
    private readonly IProductImageStorage _imageStorage;
    private readonly TimeProvider _timeProvider;

    public SaveProductHandler(
        IInventoryRepository repository,
        IProductImageStorage imageStorage,
        TimeProvider timeProvider)
    {
        _repository = repository;
        _imageStorage = imageStorage;
        _timeProvider = timeProvider;
    }

    public async Task<Result<Guid>> CreateAsync(
        SaveProductRequest request,
        CancellationToken cancellationToken = default)
    {
        var barcode = NormalizeOptional(request.Barcode);
        if (barcode is not null && await _repository.ActiveBarcodeExistsAsync(barcode, null, cancellationToken))
        {
            return Result.Failure<Guid>(
                DomainError.Conflict(
                    "Product.DuplicateBarcode",
                    $"Ya existe un producto activo con el código de barras '{barcode}'."));
        }

        var unitId = request.UnitOfMeasureId != Guid.Empty
            ? request.UnitOfMeasureId
            : await _repository.GetDefaultUnitIdAsync(cancellationToken);

        var now = _timeProvider.GetUtcNow();
        var data = new ProductData(
            Name: request.Name,
            Description: request.Description,
            LocationReference: request.LocationReference,
            Barcode: barcode,
            CurrentStock: request.CurrentStock,
            MinStock: request.MinStock,
            MaxStock: request.MaxStock,
            UnitOfMeasureId: unitId,
            CategoryId: request.CategoryId,
            SupplierId: request.SupplierId,
            PurchasePrice: request.PurchasePrice,
            SalePrice: request.SalePrice,
            WholesaleMinQuantity: request.WholesaleMinQuantity,
            WholesalePrice: request.WholesalePrice,
            TaxRate: request.TaxRate,
            ImagePath: null);

        var createResult = Product.Create(data, now);
        if (createResult.IsFailure)
        {
            return Result.Failure<Guid>(createResult.Error);
        }

        var product = createResult.Value;

        string? savedNewImagePath = null;
        if (!string.IsNullOrWhiteSpace(request.SourceImageFilePath))
        {
            savedNewImagePath = await _imageStorage.SaveImageAsync(product.Id, request.SourceImageFilePath, cancellationToken);
            product.SetImagePath(savedNewImagePath, now);
        }

        if (request.SalesGroupIds.Count > 0)
        {
            product.SetSalesGroups(request.SalesGroupIds, now);
        }

        try
        {
            await _repository.AddProductAsync(product, cancellationToken);
        }
        catch
        {
            _imageStorage.DeleteImage(savedNewImagePath);
            throw;
        }

        return Result.Success(product.Id);
    }

    public async Task<Result> UpdateAsync(
        Guid id,
        SaveProductRequest request,
        CancellationToken cancellationToken = default)
    {
        var product = await _repository.GetProductByIdAsync(id, cancellationToken);
        if (product is null)
        {
            return Result.Failure(
                DomainError.NotFound("Product.NotFound", "No se encontró el producto seleccionado."));
        }

        var barcode = NormalizeOptional(request.Barcode);
        if (product.IsActive && barcode is not null &&
            await _repository.ActiveBarcodeExistsAsync(barcode, id, cancellationToken))
        {
            return Result.Failure(
                DomainError.Conflict(
                    "Product.DuplicateBarcode",
                    $"Ya existe otro producto activo con el código de barras '{barcode}'."));
        }

        var unitId = request.UnitOfMeasureId != Guid.Empty
            ? request.UnitOfMeasureId
            : await _repository.GetDefaultUnitIdAsync(cancellationToken);

        var now = _timeProvider.GetUtcNow();
        var previousImagePath = product.ImagePath;

        // Validate domain invariants BEFORE mutating any image files on disk
        var data = new ProductData(
            Name: request.Name,
            Description: request.Description,
            LocationReference: request.LocationReference,
            Barcode: barcode,
            CurrentStock: request.CurrentStock,
            MinStock: request.MinStock,
            MaxStock: request.MaxStock,
            UnitOfMeasureId: unitId,
            CategoryId: request.CategoryId,
            SupplierId: request.SupplierId,
            PurchasePrice: request.PurchasePrice,
            SalePrice: request.SalePrice,
            WholesaleMinQuantity: request.WholesaleMinQuantity,
            WholesalePrice: request.WholesalePrice,
            TaxRate: request.TaxRate,
            ImagePath: previousImagePath);

        var updateResult = product.Update(data, now);
        if (updateResult.IsFailure)
        {
            return updateResult;
        }

        string? savedNewImagePath = null;
        string? imageToDeleteAfterCommit = null;

        if (request.RemoveExistingImage)
        {
            imageToDeleteAfterCommit = previousImagePath;
            product.SetImagePath(null, now);
        }
        else if (!string.IsNullOrWhiteSpace(request.SourceImageFilePath))
        {
            savedNewImagePath = await _imageStorage.SaveImageAsync(product.Id, request.SourceImageFilePath, cancellationToken);
            imageToDeleteAfterCommit = previousImagePath;
            product.SetImagePath(savedNewImagePath, now);
        }

        product.SetSalesGroups(request.SalesGroupIds, now);

        try
        {
            await _repository.UpdateProductAsync(product, cancellationToken);
        }
        catch
        {
            _imageStorage.DeleteImage(savedNewImagePath);
            throw;
        }

        // Delete old image from disk only after persistence succeeded
        _imageStorage.DeleteImage(imageToDeleteAfterCommit);
        return Result.Success();
    }

    private static string? NormalizeOptional(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
