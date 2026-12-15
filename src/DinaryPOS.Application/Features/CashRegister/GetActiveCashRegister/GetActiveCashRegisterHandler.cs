using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Abstractions.Security;

namespace DinaryPOS.Application.Features.CashRegister.GetActiveCashRegister;

public sealed class GetActiveCashRegisterHandler
{
    private readonly ICashRegisterRepository _repository;
    private readonly ICurrentUserService? _currentUserService;

    public GetActiveCashRegisterHandler(
        ICashRegisterRepository repository,
        ICurrentUserService? currentUserService = null)
    {
        _repository = repository;
        _currentUserService = currentUserService;
    }

    public Task<ActiveCashRegisterDto?> HandleAsync(
        Guid? userId = null,
        CancellationToken cancellationToken = default)
    {
        var effectiveUserId = userId ?? _currentUserService?.CurrentUser?.Id;
        return _repository.GetActiveShiftForUserAsync(effectiveUserId, cancellationToken);
    }
}
