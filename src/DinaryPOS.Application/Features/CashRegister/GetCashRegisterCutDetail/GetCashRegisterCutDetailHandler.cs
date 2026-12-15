using DinaryPOS.Application.Abstractions.Persistence;

namespace DinaryPOS.Application.Features.CashRegister.GetCashRegisterCutDetail;

public sealed class GetCashRegisterCutDetailHandler
{
    private readonly ICashRegisterRepository _repository;

    public GetCashRegisterCutDetailHandler(ICashRegisterRepository repository)
    {
        _repository = repository;
    }

    public Task<CashRegisterCutDetailDto?> HandleAsync(
        Guid shiftId,
        CancellationToken cancellationToken = default)
        => _repository.GetCutDetailAsync(shiftId, cancellationToken);
}
