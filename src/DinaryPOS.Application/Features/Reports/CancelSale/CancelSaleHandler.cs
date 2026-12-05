using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Domain.Common;

namespace DinaryPOS.Application.Features.Reports.CancelSale;

public sealed class CancelSaleHandler
{
    private readonly ISaleRepository _repository;
    private readonly TimeProvider _timeProvider;

    public CancelSaleHandler(ISaleRepository repository, TimeProvider timeProvider)
    {
        _repository = repository;
        _timeProvider = timeProvider;
    }

    public Task<Result> CancelTicketAsync(Guid saleId, CancellationToken cancellationToken = default)
        => _repository.CancelSaleAsync(saleId, _timeProvider.GetUtcNow(), cancellationToken);

    public Task<Result<bool>> ReturnItemAsync(
        Guid saleId,
        Guid saleItemId,
        decimal? quantityToReturn = null,
        CancellationToken cancellationToken = default)
        => _repository.ReturnSaleItemAsync(saleId, saleItemId, quantityToReturn, _timeProvider.GetUtcNow(), cancellationToken);
}
