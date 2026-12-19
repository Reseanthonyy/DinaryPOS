using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Abstractions.Security;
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
    Guid? CustomerId = null,
    string? Notes = null,
    bool IsQuickPayExact = false,
    Guid? UserId = null,
    string? UserNameSnapshot = null,
    Guid? CashRegisterShiftId = null,
    Guid? SourceQuotationId = null);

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
    private readonly ICurrentUserService? _currentUserService;

    public CompleteSaleHandler(
        ISaleRepository saleRepository,
        TimeProvider timeProvider,
        ICurrentUserService? currentUserService = null)
    {
        _saleRepository = saleRepository;
        _timeProvider = timeProvider;
        _currentUserService = currentUserService;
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

        var effectiveRequest = request;
        if (effectiveRequest.UserId is null && _currentUserService?.CurrentUser is { } currentUser)
        {
            effectiveRequest = effectiveRequest with
            {
                UserId = currentUser.Id,
                UserNameSnapshot = currentUser.FullName,
            };
        }

        return _saleRepository.CompleteSaleAsync(effectiveRequest, _timeProvider.GetUtcNow(), cancellationToken);
    }
}
