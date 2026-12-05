using DinaryPOS.Application.Features.Reports.GetSalesReport;
using DinaryPOS.Application.Features.Sales.CompleteSale;
using DinaryPOS.Application.Features.Sales.GetPosCatalog;
using DinaryPOS.Domain.Common;

namespace DinaryPOS.Application.Abstractions.Persistence;

public interface ISaleRepository
{
    Task<PosCatalogDto> GetPosCatalogAsync(
        string? searchText = null,
        Guid? salesGroupId = null,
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

    Task<SalesReportResultDto> GetSalesReportAsync(
        SalesReportFilter filter,
        CancellationToken cancellationToken = default);

    Task<SaleDetailDto?> GetSaleDetailAsync(
        Guid saleId,
        CancellationToken cancellationToken = default);

    Task<Result> CancelSaleAsync(
        Guid saleId,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken = default);

    Task<Result<bool>> ReturnSaleItemAsync(
        Guid saleId,
        Guid saleItemId,
        decimal? quantityToReturn,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken = default);
}
