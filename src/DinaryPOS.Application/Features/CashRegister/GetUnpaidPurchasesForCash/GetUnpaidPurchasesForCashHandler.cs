using DinaryPOS.Application.Abstractions.Persistence;

namespace DinaryPOS.Application.Features.CashRegister.GetUnpaidPurchasesForCash;

public sealed class GetUnpaidPurchasesForCashHandler
{
    private readonly ICashRegisterRepository _repository;

    public GetUnpaidPurchasesForCashHandler(ICashRegisterRepository repository)
    {
        _repository = repository;
    }

    public Task<IReadOnlyList<UnpaidPurchaseOptionDto>> HandleAsync(CancellationToken cancellationToken = default)
        => _repository.GetUnpaidCompletedPurchasesAsync(cancellationToken);
}
