using DinaryPOS.Application.Abstractions.Persistence;

namespace DinaryPOS.Application.Features.Quotations.GetQuotationForPos;

public sealed class GetQuotationForPosHandler
{
    private readonly IQuotationRepository _repository;

    public GetQuotationForPosHandler(IQuotationRepository repository)
    {
        _repository = repository;
    }

    public Task<QuotationForPosDto?> HandleAsync(
        Guid quotationId,
        CancellationToken cancellationToken = default)
        => _repository.GetQuotationForPosAsync(quotationId, cancellationToken);
}
