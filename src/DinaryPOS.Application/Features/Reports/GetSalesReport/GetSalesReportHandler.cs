using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Domain.Sales;

namespace DinaryPOS.Application.Features.Reports.GetSalesReport;

public sealed record SalesReportFilter(
    string? SearchText = null,
    DateTimeOffset? FromUtc = null,
    DateTimeOffset? ToUtc = null);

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
    decimal TipAmount,
    decimal BankCommissionAmount,
    decimal Total,
    decimal RefundedAmount,
    decimal? TotalProfit,
    int ItemCount,
    int ItemsWithoutCostCount,
    string? Notes);

public sealed record SalesReportSummaryDto(
    int ActiveTicketsCount,
    int CancelledTicketsCount,
    decimal SubtotalTotal,
    decimal TaxTotal,
    decimal DiscountTotal,
    decimal TipTotal,
    decimal BankCommissionTotal,
    decimal TotalSold,
    decimal TotalProfit,
    int ItemsWithoutCostCount);

public sealed record SalesReportResultDto(
    IReadOnlyList<SaleReportRowDto> Rows,
    SalesReportSummaryDto Summary);

public sealed record SaleDetailItemDto(
    Guid Id,
    string ProductName,
    string? BarcodeSnapshot,
    string UnitSymbol,
    decimal Quantity,
    decimal ReturnedQuantity,
    decimal UnitPrice,
    decimal? DiscountPercent,
    decimal DiscountAmount,
    decimal? TaxRate,
    decimal Subtotal,
    decimal TaxAmount,
    decimal LineTotal,
    decimal? Profit,
    bool IsReturned)
{
    public decimal ActiveQuantity => Math.Max(0m, Quantity - ReturnedQuantity);
}

public sealed record SaleDetailDto(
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
    decimal TipAmount,
    decimal BankCommissionAmount,
    decimal Total,
    decimal CashAmount,
    decimal CardAmount,
    decimal TransferAmount,
    decimal ChangeAmount,
    decimal RefundedAmount,
    decimal? TotalProfit,
    string? Notes,
    IReadOnlyList<SaleDetailItemDto> Items);

public sealed class GetSalesReportHandler
{
    private readonly ISaleRepository _repository;

    public GetSalesReportHandler(ISaleRepository repository)
    {
        _repository = repository;
    }

    public Task<SalesReportResultDto> HandleAsync(
        SalesReportFilter filter,
        CancellationToken cancellationToken = default)
        => _repository.GetSalesReportAsync(filter, cancellationToken);

    public Task<SaleDetailDto?> GetDetailAsync(
        Guid saleId,
        CancellationToken cancellationToken = default)
        => _repository.GetSaleDetailAsync(saleId, cancellationToken);
}
