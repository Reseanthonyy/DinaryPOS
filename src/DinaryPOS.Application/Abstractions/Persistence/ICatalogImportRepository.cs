using DinaryPOS.Application.Features.Inventory.ImportProducts;
using DinaryPOS.Domain.Common;

namespace DinaryPOS.Application.Abstractions.Persistence;

public interface ICatalogImportRepository
{
    Task<CatalogImportLookupSnapshot> GetExistingSnapshotAsync(
        CancellationToken cancellationToken = default);

    Task<Result<ImportProductsSummaryDto>> ImportProductsAsync(
        ImportProductsBatchRequest request,
        DateTimeOffset utcNow,
        IProgress<CatalogImportProgress>? progress = null,
        CancellationToken cancellationToken = default);
}
