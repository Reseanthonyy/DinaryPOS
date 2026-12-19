using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Application.Features.Quotations;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Quotations;

namespace DinaryPOS.Application.Abstractions.Persistence;

public interface IQuotationRepository
{
    Task<Result<SavedQuotationDto>> SaveQuotationAsync(
        SaveQuotationCommand command,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken = default);

    Task<PagedResult<QuotationListItemDto>> GetQuotationsPageAsync(
        QuotationStatus status,
        PageRequest pageRequest,
        string? searchText = null,
        DateTimeOffset? fromUtc = null,
        DateTimeOffset? toUtc = null,
        CancellationToken cancellationToken = default);

    Task<QuotationDetailDto?> GetQuotationDetailAsync(
        Guid quotationId,
        CancellationToken cancellationToken = default);

    Task<QuotationForPosDto?> GetQuotationForPosAsync(
        Guid quotationId,
        CancellationToken cancellationToken = default);

    Task<Result> DeletePendingQuotationAsync(
        Guid quotationId,
        CancellationToken cancellationToken = default);
}
