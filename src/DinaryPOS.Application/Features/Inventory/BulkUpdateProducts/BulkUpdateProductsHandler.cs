using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Features.Inventory.GetProducts;
using DinaryPOS.Domain.Common;

namespace DinaryPOS.Application.Features.Inventory.BulkUpdateProducts;

public enum BulkProductActionType
{
    AssignSupplier = 0,
    ChangeUnitOfMeasure = 1,
    AssignCategory = 2,
    AddToSalesGroup = 3,
    SoftDelete = 4,
}

public sealed record BulkProductSelection(
    bool ApplyToFilter,
    IReadOnlyList<Guid> SelectedIds,
    ProductFilter? Filter = null,
    IReadOnlyList<Guid>? ExcludedIds = null);

public sealed record BulkUpdateProductsRequest(
    BulkProductActionType Action,
    BulkProductSelection Selection,
    Guid? TargetId = null);

public sealed record BulkUpdateProductsResult(int AffectedCount);

public sealed class BulkUpdateProductsHandler
{
    private readonly IInventoryRepository _repository;
    private readonly TimeProvider _timeProvider;

    public BulkUpdateProductsHandler(
        IInventoryRepository repository,
        TimeProvider timeProvider)
    {
        _repository = repository;
        _timeProvider = timeProvider;
    }

    public Task<Result<BulkUpdateProductsResult>> HandleAsync(
        BulkUpdateProductsRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!request.Selection.ApplyToFilter && request.Selection.SelectedIds.Count == 0)
        {
            return Task.FromResult(Result.Failure<BulkUpdateProductsResult>(
                DomainError.Validation("Inventory.BulkEmptySelection", "Selecciona al menos un producto.")));
        }

        if (request.Action == BulkProductActionType.ChangeUnitOfMeasure && !request.TargetId.HasValue)
        {
            return Task.FromResult(Result.Failure<BulkUpdateProductsResult>(
                DomainError.Validation("Inventory.BulkMissingUnit", "Selecciona una unidad de medida.")));
        }

        if (request.Action == BulkProductActionType.AddToSalesGroup && !request.TargetId.HasValue)
        {
            return Task.FromResult(Result.Failure<BulkUpdateProductsResult>(
                DomainError.Validation("Inventory.BulkMissingSalesGroup", "Selecciona un grupo de venta.")));
        }

        return _repository.BulkUpdateProductsAsync(request, _timeProvider.GetUtcNow(), cancellationToken);
    }
}
