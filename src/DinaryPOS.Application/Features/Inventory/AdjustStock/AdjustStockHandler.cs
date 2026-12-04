using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Domain.Common;

namespace DinaryPOS.Application.Features.Inventory.AdjustStock;

public sealed class AdjustStockHandler
{
    private readonly IInventoryRepository _repository;
    private readonly TimeProvider _timeProvider;

    public AdjustStockHandler(
        IInventoryRepository repository,
        TimeProvider timeProvider)
    {
        _repository = repository;
        _timeProvider = timeProvider;
    }

    public async Task<Result> HandleAsync(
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
}
