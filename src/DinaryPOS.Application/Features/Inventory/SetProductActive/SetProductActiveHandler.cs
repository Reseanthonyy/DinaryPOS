using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Domain.Common;

namespace DinaryPOS.Application.Features.Inventory.SetProductActive;

public sealed class SetProductActiveHandler
{
    private readonly IInventoryRepository _repository;
    private readonly TimeProvider _timeProvider;

    public SetProductActiveHandler(
        IInventoryRepository repository,
        TimeProvider timeProvider)
    {
        _repository = repository;
        _timeProvider = timeProvider;
    }

    public async Task<Result> HandleAsync(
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
}
