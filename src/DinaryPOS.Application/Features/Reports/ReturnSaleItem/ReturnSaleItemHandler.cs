using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Domain.Common;

namespace DinaryPOS.Application.Features.Reports.ReturnSaleItem;

public sealed class ReturnSaleItemHandler
{
    private readonly ISalesReportRepository _repository;
    private readonly TimeProvider _timeProvider;

    public ReturnSaleItemHandler(ISalesReportRepository repository, TimeProvider timeProvider)
    {
        _repository = repository;
        _timeProvider = timeProvider;
    }

    public Task<Result<bool>> HandleAsync(
        Guid saleId,
        Guid saleItemId,
        decimal? quantityToReturn = null,
        CancellationToken cancellationToken = default)
        => _repository.ReturnSaleItemAsync(saleId, saleItemId, quantityToReturn, _timeProvider.GetUtcNow(), cancellationToken);
}
