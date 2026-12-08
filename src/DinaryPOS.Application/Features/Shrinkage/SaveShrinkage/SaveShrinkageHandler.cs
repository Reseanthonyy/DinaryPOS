using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Shrinkage;

namespace DinaryPOS.Application.Features.Shrinkage.SaveShrinkage;

public sealed record SaveShrinkageItemRequest(
    Guid ProductId,
    decimal Quantity);

public sealed record SaveShrinkageRequest(
    Guid? ShrinkageId,
    bool CompleteNow,
    IReadOnlyList<SaveShrinkageItemRequest> Items);

public sealed record SavedShrinkageDto(
    Guid ShrinkageId,
    long Folio,
    string FolioDisplay,
    ShrinkageStatus Status,
    decimal TotalUnits,
    decimal TotalCostLoss);

public sealed class SaveShrinkageHandler
{
    private readonly IShrinkageRepository _repository;
    private readonly TimeProvider _timeProvider;

    public SaveShrinkageHandler(
        IShrinkageRepository repository,
        TimeProvider timeProvider)
    {
        _repository = repository;
        _timeProvider = timeProvider;
    }

    public Task<Result<SavedShrinkageDto>> HandleAsync(
        SaveShrinkageRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.Items is null || request.Items.Count == 0)
        {
            return Task.FromResult(Result.Failure<SavedShrinkageDto>(
                DomainError.Validation("Shrinkage.EmptyItems", "Captura al menos un producto con cantidad de merma mayor a cero.")));
        }

        return _repository.SaveShrinkageAsync(request, _timeProvider.GetUtcNow(), cancellationToken);
    }
}
