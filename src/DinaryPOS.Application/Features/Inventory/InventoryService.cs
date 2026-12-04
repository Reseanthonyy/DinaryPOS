using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Abstractions.Storage;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Inventory;

namespace DinaryPOS.Application.Features.Inventory;

internal sealed class InventoryService : IInventoryService
{
    private readonly IInventoryRepository _repository;
    private readonly IProductImageStorage _imageStorage;
    private readonly TimeProvider _timeProvider;

    public InventoryService(
        IInventoryRepository repository,
        IProductImageStorage imageStorage,
        TimeProvider timeProvider)
    {
        _repository = repository;
        _imageStorage = imageStorage;
        _timeProvider = timeProvider;
    }

    public async Task<IReadOnlyList<ProductListItemDto>> GetProductsAsync(
        ProductFilter filter,
        CancellationToken cancellationToken = default)
    {
        var products = await _repository.GetProductsAsync(filter, cancellationToken);

        return products.Select(p => new ProductListItemDto(
            Id: p.Id,
            Name: p.Name,
            Description: p.Description,
            LocationReference: p.LocationReference,
            Barcode: p.Barcode,
            CurrentStock: p.CurrentStock,
            MinStock: p.MinStock,
            MaxStock: p.MaxStock,
            UnitName: p.UnitOfMeasure?.Name ?? "Pieza",
            UnitSymbol: p.UnitOfMeasure?.Symbol ?? "pz",
            CategoryName: p.Category?.Name,
            SupplierName: p.Supplier?.Name,
            PurchasePrice: p.PurchasePrice,
            SalePrice: p.SalePrice,
            WholesaleMinQuantity: p.WholesaleMinQuantity,
            WholesalePrice: p.WholesalePrice,
            TaxRate: p.TaxRate,
            SalePriceWithTax: p.SalePriceWithTax,
            ImageAbsolutePath: _imageStorage.ResolveAbsolutePath(p.ImagePath),
            IsActive: p.IsActive,
            IsLowStock: p.IsLowStock,
            SalesGroupNames: p.SalesGroupLinks
                .Where(l => l.SalesGroup is not null && l.SalesGroup.IsActive)
                .OrderBy(l => l.SalesGroup.DisplayOrder)
                .Select(l => l.SalesGroup.Name)
                .ToList()))
            .ToList();
    }

    public async Task<ProductDetailDto?> GetProductByIdAsync(Guid id, CancellationToken cancellationToken = default)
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

    public Task<InventoryLookupsDto> GetLookupsAsync(CancellationToken cancellationToken = default)
        => _repository.GetLookupsAsync(cancellationToken);

    public async Task<Result<Guid>> CreateProductAsync(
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

        if (!string.IsNullOrWhiteSpace(request.SourceImageFilePath))
        {
            var savedPath = await _imageStorage.SaveImageAsync(product.Id, request.SourceImageFilePath, cancellationToken);
            product.SetImagePath(savedPath, now);
        }

        if (request.SalesGroupIds.Count > 0)
        {
            product.SetSalesGroups(request.SalesGroupIds, now);
        }

        await _repository.AddProductAsync(product, cancellationToken);
        return Result.Success(product.Id);
    }

    public async Task<Result> UpdateProductAsync(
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
        var nextImagePath = product.ImagePath;

        if (request.RemoveExistingImage)
        {
            _imageStorage.DeleteImage(product.ImagePath);
            nextImagePath = null;
        }
        else if (!string.IsNullOrWhiteSpace(request.SourceImageFilePath))
        {
            _imageStorage.DeleteImage(product.ImagePath);
            nextImagePath = await _imageStorage.SaveImageAsync(product.Id, request.SourceImageFilePath, cancellationToken);
        }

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
            ImagePath: nextImagePath);

        var updateResult = product.Update(data, now);
        if (updateResult.IsFailure)
        {
            return updateResult;
        }

        product.SetSalesGroups(request.SalesGroupIds, now);
        await _repository.UpdateProductAsync(product, cancellationToken);
        return Result.Success();
    }

    public async Task<Result> SetProductActiveAsync(
        Guid id,
        bool isActive,
        CancellationToken cancellationToken = default)
    {
        var product = await _repository.GetProductByIdAsync(id, cancellationToken);
        if (product is null)
        {
            return Result.Failure(
                DomainError.NotFound("Product.NotFound", "No se encontró el producto seleccionado."));
        }

        if (isActive && !string.IsNullOrWhiteSpace(product.Barcode) &&
            await _repository.ActiveBarcodeExistsAsync(product.Barcode, id, cancellationToken))
        {
            return Result.Failure(
                DomainError.Conflict(
                    "Product.DuplicateBarcode",
                    $"No se puede reactivar: ya existe otro producto activo con el código '{product.Barcode}'."));
        }

        var now = _timeProvider.GetUtcNow();
        if (isActive)
        {
            product.Activate(now);
        }
        else
        {
            product.Deactivate(now);
        }

        await _repository.UpdateProductAsync(product, cancellationToken);
        return Result.Success();
    }

    public async Task<Result> AdjustStockAsync(
        Guid id,
        decimal delta,
        CancellationToken cancellationToken = default)
    {
        var product = await _repository.GetProductByIdAsync(id, cancellationToken);
        if (product is null)
        {
            return Result.Failure(
                DomainError.NotFound("Product.NotFound", "No se encontró el producto seleccionado."));
        }

        product.AdjustStockBy(delta, _timeProvider.GetUtcNow());
        await _repository.UpdateProductAsync(product, cancellationToken);
        return Result.Success();
    }

    public async Task<Result<LookupItemDto>> QuickCreateCategoryAsync(
        string name,
        CancellationToken cancellationToken = default)
    {
        var cleanName = name?.Trim() ?? string.Empty;
        if (await _repository.CategoryNameExistsAsync(cleanName, cancellationToken))
        {
            return Result.Failure<LookupItemDto>(
                DomainError.Conflict("Category.Duplicate", $"La categoría '{cleanName}' ya existe."));
        }

        var created = Category.Create(cleanName, null, _timeProvider.GetUtcNow());
        if (created.IsFailure)
        {
            return Result.Failure<LookupItemDto>(created.Error);
        }

        await _repository.AddCategoryAsync(created.Value, cancellationToken);
        return Result.Success(new LookupItemDto(created.Value.Id, created.Value.Name));
    }

    public async Task<Result<LookupItemDto>> QuickCreateSupplierAsync(
        string name,
        CancellationToken cancellationToken = default)
    {
        var cleanName = name?.Trim() ?? string.Empty;
        if (await _repository.SupplierNameExistsAsync(cleanName, cancellationToken))
        {
            return Result.Failure<LookupItemDto>(
                DomainError.Conflict("Supplier.Duplicate", $"El proveedor '{cleanName}' ya existe."));
        }

        var created = Supplier.Create(cleanName, null, null, null, null, _timeProvider.GetUtcNow());
        if (created.IsFailure)
        {
            return Result.Failure<LookupItemDto>(created.Error);
        }

        await _repository.AddSupplierAsync(created.Value, cancellationToken);
        return Result.Success(new LookupItemDto(created.Value.Id, created.Value.Name));
    }

    public async Task<Result<SalesGroupLookupDto>> QuickCreateSalesGroupAsync(
        string name,
        string? colorHex = null,
        CancellationToken cancellationToken = default)
    {
        var cleanName = name?.Trim() ?? string.Empty;
        if (await _repository.SalesGroupNameExistsAsync(cleanName, cancellationToken))
        {
            return Result.Failure<SalesGroupLookupDto>(
                DomainError.Conflict("SalesGroup.Duplicate", $"El grupo de venta '{cleanName}' ya existe."));
        }

        var order = await _repository.GetNextSalesGroupDisplayOrderAsync(cancellationToken);
        var created = SalesGroup.Create(cleanName, colorHex, order, isSystem: false, _timeProvider.GetUtcNow());
        if (created.IsFailure)
        {
            return Result.Failure<SalesGroupLookupDto>(created.Error);
        }

        await _repository.AddSalesGroupAsync(created.Value, cancellationToken);
        return Result.Success(new SalesGroupLookupDto(
            created.Value.Id,
            created.Value.Name,
            created.Value.ColorHex,
            created.Value.IsSystem));
    }

    private static string? NormalizeOptional(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
