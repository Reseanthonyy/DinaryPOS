using DinaryPOS.Application.Abstractions.Persistence;

namespace DinaryPOS.Application.Features.Quotations.GetQuotationDetail;

public sealed class GetQuotationDetailHandler
{
    private readonly IQuotationRepository _repository;

    public GetQuotationDetailHandler(IQuotationRepository repository)
    {
        _repository = repository;
    }

    public Task<QuotationDetailDto?> HandleAsync(
        Guid quotationId,
        CancellationToken cancellationToken = default)
        => _repository.GetQuotationDetailAsync(quotationId, cancellationToken);
}
