using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Domain.Common;

namespace DinaryPOS.Application.Features.Quotations.DeleteQuotation;

public sealed class DeleteQuotationHandler
{
    private readonly IQuotationRepository _repository;

    public DeleteQuotationHandler(IQuotationRepository repository)
    {
        _repository = repository;
    }

    public Task<Result> HandleAsync(
        Guid quotationId,
        CancellationToken cancellationToken = default)
        => _repository.DeletePendingQuotationAsync(quotationId, cancellationToken);
}
