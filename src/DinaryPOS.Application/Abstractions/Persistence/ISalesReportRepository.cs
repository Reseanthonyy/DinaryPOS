using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Application.Features.Reports.GetSaleDetail;
using DinaryPOS.Application.Features.Reports.GetSalesReport;
using DinaryPOS.Domain.Common;

namespace DinaryPOS.Application.Abstractions.Persistence;

public interface ISalesReportRepository
{
    Task<SalesReportResultDto> GetSalesReportAsync(
        SalesReportFilter filter,
        PageRequest? pageRequest = null,
        CancellationToken cancellationToken = default);

    Task<SaleDetailDto?> GetSaleDetailAsync(
        Guid saleId,
        CancellationToken cancellationToken = default);

    Task<Result> CancelSaleAsync(
        Guid saleId,
        DateTimeOffset utcNow,
        Guid? userId = null,
        string? userNameSnapshot = null,
        CancellationToken cancellationToken = default);

    Task<Result<bool>> ReturnSaleItemAsync(
        Guid saleId,
        Guid saleItemId,
        decimal? quantityToReturn,
        DateTimeOffset utcNow,
        Guid? userId = null,
        string? userNameSnapshot = null,
        CancellationToken cancellationToken = default);
}
