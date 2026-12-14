using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Domain.Sales;

namespace DinaryPOS.Application.Features.Reports.GetSalesReport;

public sealed record SalesReportFilter(
    string? SearchText = null,
    DateTimeOffset? FromUtc = null,
    DateTimeOffset? ToUtc = null,
    Guid? UserId = null);

public sealed record SaleReportRowDto(
    Guid Id,
    long Folio,
    string FolioDisplay,
    DateTimeOffset SoldAtUtc,
    string? CustomerName,
    PaymentMethod PaymentMethod,
    SaleStatus Status,
    decimal Subtotal,
    decimal TaxTotal,
    decimal DiscountTotal,
    decimal Total,
    decimal RefundedAmount,
    decimal? TotalProfit,
    int ItemCount,
    int ItemsWithoutCostCount,
    string? Notes,
    string? UserName = null,
    Guid? UserId = null);

public sealed record SalesReportSummaryDto(
    int ActiveTicketsCount,
    int CancelledTicketsCount,
    decimal SubtotalTotal,
    decimal TaxTotal,
    decimal DiscountTotal,
    decimal TotalSold,
    decimal TotalProfit,
    int ItemsWithoutCostCount);

public sealed record SalesReportResultDto(
    IReadOnlyList<SaleReportRowDto> Rows,
    SalesReportSummaryDto Summary,
    int TotalCount = 0,
    int PageNumber = 1,
    int? PageSize = null);

public sealed class GetSalesReportHandler
{
    private readonly ISalesReportRepository _repository;

    public GetSalesReportHandler(ISalesReportRepository repository)
    {
        _repository = repository;
    }

    public Task<SalesReportResultDto> HandleAsync(
        SalesReportFilter filter,
        CancellationToken cancellationToken = default)
        => _repository.GetSalesReportAsync(filter, pageRequest: null, cancellationToken);

    public Task<SalesReportResultDto> HandleAsync(
        SalesReportFilter filter,
        PageRequest pageRequest,
        CancellationToken cancellationToken = default)
        => _repository.GetSalesReportAsync(filter, pageRequest, cancellationToken);
}
