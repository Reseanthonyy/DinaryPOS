using DinaryPOS.Application.Features.Sales.CompleteSale;
using DinaryPOS.Application.Features.Sales.GetPosCatalog;
using DinaryPOS.Domain.Common;

namespace DinaryPOS.Application.Abstractions.Persistence;

public interface ISaleRepository
{
    Task<PosCatalogDto> GetPosCatalogAsync(
        string? searchText = null,
        Guid? salesGroupId = null,
        bool defaultToFirstGroup = false,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<PosProductDto>> SearchPosProductsAsync(
        string searchText,
        int limit = 12,
        CancellationToken cancellationToken = default);

    Task<PosProductDto?> FindActiveProductByBarcodeAsync(
        string barcode,
        CancellationToken cancellationToken = default);

    Task<Result<CompletedSaleDto>> CompleteSaleAsync(
        CompleteSaleRequest request,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken = default);
}
