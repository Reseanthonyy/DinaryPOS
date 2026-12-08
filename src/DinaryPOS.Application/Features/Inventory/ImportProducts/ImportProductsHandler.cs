using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Domain.Common;

namespace DinaryPOS.Application.Features.Inventory.ImportProducts;

public sealed class ImportProductsHandler
{
    private readonly ICatalogImportRepository _repository;
    private readonly TimeProvider _timeProvider;

    public ImportProductsHandler(
        ICatalogImportRepository repository,
        TimeProvider timeProvider)
    {
        _repository = repository;
        _timeProvider = timeProvider;
    }

    public Task<CatalogImportLookupSnapshot> GetExistingSnapshotAsync(
        CancellationToken cancellationToken = default)
        => _repository.GetExistingSnapshotAsync(cancellationToken);

    public Task<Result<ImportProductsSummaryDto>> HandleAsync(
        ImportProductsBatchRequest request,
        IProgress<CatalogImportProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (request.Rows is null || request.Rows.Count == 0)
        {
            return Task.FromResult(Result.Failure<ImportProductsSummaryDto>(
                DomainError.Validation("CatalogImport.EmptyBatch", "No hay filas válidas seleccionadas para importar.")));
        }

        return _repository.ImportProductsAsync(request, _timeProvider.GetUtcNow(), progress, cancellationToken);
    }
}
