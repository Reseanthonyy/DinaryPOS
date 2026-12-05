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
    decimal? TotalProfit,
    int ItemCount,
    string? Notes);

public sealed record SaleDetailItemDto(
    string ProductName,
    string? BarcodeSnapshot,
    string UnitSymbol,
    decimal Quantity,
    decimal UnitPrice,
    decimal? DiscountPercent,
    decimal DiscountAmount,
    decimal? TaxRate,
    decimal Subtotal,
    decimal TaxAmount,
    decimal LineTotal,
    decimal? Profit);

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

    public Task<IReadOnlyList<SaleReportRowDto>> HandleAsync(
        SalesReportFilter filter,
        CancellationToken cancellationToken = default)
        => _repository.GetSalesReportAsync(filter, cancellationToken);

    public Task<SaleDetailDto?> GetDetailAsync(
        Guid saleId,
        CancellationToken cancellationToken = default)
        => _repository.GetSaleDetailAsync(saleId, cancellationToken);
}
