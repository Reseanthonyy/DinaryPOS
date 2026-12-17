using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Application.Features.Reports.GetShrinkageReport;
using DinaryPOS.Application.Features.Shrinkages.GetShrinkageCatalog;
using DinaryPOS.Application.Features.Shrinkages.GetShrinkageDetail;
using DinaryPOS.Application.Features.Shrinkages.GetShrinkages;
using DinaryPOS.Application.Features.Shrinkages.SaveShrinkage;
using DinaryPOS.Domain.Common;

namespace DinaryPOS.Application.Abstractions.Persistence;

public interface IShrinkageRepository
{
    Task<PagedResult<ShrinkageCatalogProductDto>> GetCatalogPageAsync(
        ShrinkageCatalogFilter filter,
        PageRequest pageRequest,
        CancellationToken cancellationToken = default);

    Task<ShrinkageCatalogProductDto?> FindActiveProductByBarcodeAsync(
        string barcode,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<Guid, ShrinkageCatalogProductDto>> GetActiveProductsByIdsAsync(
        IReadOnlyCollection<Guid> productIds,
        CancellationToken cancellationToken = default);

    Task<ShrinkageListResultDto> GetShrinkagesPageAsync(
        ShrinkageListFilter filter,
        PageRequest pageRequest,
        CancellationToken cancellationToken = default);

    Task<ShrinkageDetailDto?> GetShrinkageDetailAsync(
        Guid shrinkageId,
        CancellationToken cancellationToken = default);

    Task<Result<SavedShrinkageDto>> SaveShrinkageAsync(
        SaveShrinkageRequest request,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken = default);

    Task<Result<SavedShrinkageDto>> CompleteDraftAsync(
        Guid shrinkageId,
        DateTimeOffset utcNow,
        Guid? userId = null,
        string? userNameSnapshot = null,
        CancellationToken cancellationToken = default);

    Task<Result> DeleteDraftAsync(
        Guid shrinkageId,
        CancellationToken cancellationToken = default);

    Task<ShrinkageReportResultDto> GetShrinkageReportAsync(
        ShrinkageReportFilter filter,
        PageRequest pageRequest,
        CancellationToken cancellationToken = default);
}
