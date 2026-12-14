using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Domain.Sales;

namespace DinaryPOS.Application.Features.Reports.GetSaleDetail;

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
    decimal Total,
    decimal CashAmount,
    decimal CardAmount,
    decimal TransferAmount,
    decimal ChangeAmount,
    decimal RefundedAmount,
    decimal? TotalProfit,
    string? Notes,
    IReadOnlyList<SaleDetailItemDto> Items,
    string? UserName = null);

public sealed class GetSaleDetailHandler
{
    private readonly ISalesReportRepository _repository;

    public GetSaleDetailHandler(ISalesReportRepository repository)
    {
        _repository = repository;
    }

    public Task<SaleDetailDto?> HandleAsync(
        Guid saleId,
        CancellationToken cancellationToken = default)
        => _repository.GetSaleDetailAsync(saleId, cancellationToken);
}
