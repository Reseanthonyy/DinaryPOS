using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Common.Pagination;

namespace DinaryPOS.Application.Features.CashRegister.GetCashRegisterCuts;

public sealed class GetCashRegisterCutsHandler
{
    private readonly ICashRegisterRepository _repository;

    public GetCashRegisterCutsHandler(ICashRegisterRepository repository)
    {
        _repository = repository;
    }

    public Task<IReadOnlyList<CashRegisterCutListItemDto>> GetOpenAsync(CancellationToken cancellationToken = default)
        => _repository.GetOpenShiftsAsync(cancellationToken);

    public Task<PagedResult<CashRegisterCutListItemDto>> GetClosedPageAsync(
        PageRequest pageRequest,
        CancellationToken cancellationToken = default)
        => _repository.GetClosedShiftsPageAsync(pageRequest, cancellationToken);
}
