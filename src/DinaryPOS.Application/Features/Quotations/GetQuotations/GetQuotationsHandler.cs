using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Domain.Quotations;

namespace DinaryPOS.Application.Features.Quotations.GetQuotations;

public sealed class GetQuotationsHandler
{
    private readonly IQuotationRepository _repository;

    public GetQuotationsHandler(IQuotationRepository repository)
    {
        _repository = repository;
    }

    public Task<PagedResult<QuotationListItemDto>> HandleAsync(
        QuotationStatus status,
        PageRequest pageRequest,
        string? searchText = null,
        DateTimeOffset? fromUtc = null,
        DateTimeOffset? toUtc = null,
        CancellationToken cancellationToken = default)
        => _repository.GetQuotationsPageAsync(status, pageRequest, searchText, fromUtc, toUtc, cancellationToken);
}
