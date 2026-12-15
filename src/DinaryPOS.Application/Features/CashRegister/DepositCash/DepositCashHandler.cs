using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Abstractions.Security;
using DinaryPOS.Domain.Common;

namespace DinaryPOS.Application.Features.CashRegister.DepositCash;

public sealed record DepositCashRequest(
    Guid ShiftId,
    decimal Amount,
    string Concept,
    string? Notes = null,
    Guid? UserId = null,
    string? UserNameSnapshot = null);

public sealed class DepositCashHandler
{
    private readonly ICashRegisterRepository _repository;
    private readonly TimeProvider _timeProvider;
    private readonly ICurrentUserService? _currentUserService;

    public DepositCashHandler(
        ICashRegisterRepository repository,
        TimeProvider timeProvider,
        ICurrentUserService? currentUserService = null)
    {
        _repository = repository;
        _timeProvider = timeProvider;
        _currentUserService = currentUserService;
    }

    public Task<Result<CashRegisterMovementDto>> HandleAsync(
        DepositCashRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var userId = request.UserId ?? _currentUserService?.CurrentUser?.Id;
        var userName = request.UserNameSnapshot ?? _currentUserService?.CurrentUser?.FullName;

        return _repository.DepositCashAsync(
            request.ShiftId,
            request.Amount,
            request.Concept,
            request.Notes,
            _timeProvider.GetUtcNow(),
            userId,
            userName,
            cancellationToken);
    }
}
