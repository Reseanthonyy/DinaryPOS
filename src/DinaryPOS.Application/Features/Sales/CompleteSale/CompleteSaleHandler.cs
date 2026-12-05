using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Sales;

namespace DinaryPOS.Application.Features.Sales.CompleteSale;

public sealed record CompleteSaleItemRequest(
    Guid ProductId,
    decimal Quantity,
    decimal? CustomUnitPrice = null,
    decimal? DiscountPercent = null);

public sealed record CompleteSaleRequest(
    IReadOnlyList<CompleteSaleItemRequest> Items,
    decimal CashAmount,
    decimal CardAmount,
    decimal TransferAmount,
    decimal TicketDiscountAmount = 0m,
    decimal TipAmount = 0m,
    decimal BankCommissionAmount = 0m,
    Guid? CustomerId = null,
    string? Notes = null,
    bool IsQuickPayExact = false);

public sealed record CompletedSaleDto(
    Guid SaleId,
    long Folio,
    string FolioDisplay,
    decimal Total,
    decimal ChangeAmount,
    PaymentMethod PaymentMethod);

public sealed class CompleteSaleHandler
{
    private readonly ISaleRepository _saleRepository;
    private readonly TimeProvider _timeProvider;

    public CompleteSaleHandler(
        ISaleRepository saleRepository,
        TimeProvider timeProvider)
    {
        _saleRepository = saleRepository;
        _timeProvider = timeProvider;
    }

    public Task<Result<CompletedSaleDto>> HandleAsync(
        CompleteSaleRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.Items is null || request.Items.Count == 0)
        {
            return Task.FromResult(Result.Failure<CompletedSaleDto>(
                DomainError.Validation("Sale.EmptyItems", "Agrega al menos un producto antes de cobrar.")));
        }

        return _saleRepository.CompleteSaleAsync(request, _timeProvider.GetUtcNow(), cancellationToken);
    }
}
