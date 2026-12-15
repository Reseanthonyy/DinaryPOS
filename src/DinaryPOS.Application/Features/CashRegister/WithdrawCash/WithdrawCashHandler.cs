using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Abstractions.Security;
using DinaryPOS.Domain.CashRegister;
using DinaryPOS.Domain.Common;

namespace DinaryPOS.Application.Features.CashRegister.WithdrawCash;

public sealed record WithdrawCashRequest(
    Guid ShiftId,
    CashWithdrawalReason Reason,
    decimal Amount,
    string Concept,
    string? Notes = null,
    Guid? PurchaseId = null,
    Guid? ExpenseCategoryId = null,
    Guid? UserId = null,
    string? UserNameSnapshot = null);

public sealed class WithdrawCashHandler
{
    private readonly ICashRegisterRepository _repository;
    private readonly TimeProvider _timeProvider;
    private readonly ICurrentUserService? _currentUserService;

    public WithdrawCashHandler(
        ICashRegisterRepository repository,
        TimeProvider timeProvider,
        ICurrentUserService? currentUserService = null)
    {
        _repository = repository;
        _timeProvider = timeProvider;
        _currentUserService = currentUserService;
    }

    public Task<Result<CashRegisterMovementDto>> HandleAsync(
        WithdrawCashRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var utcNow = _timeProvider.GetUtcNow();
        var localDate = DateOnly.FromDateTime(_timeProvider.GetLocalNow().DateTime);
        var userId = request.UserId ?? _currentUserService?.CurrentUser?.Id;
        var userName = request.UserNameSnapshot ?? _currentUserService?.CurrentUser?.FullName;

        return _repository.WithdrawCashAsync(
            new WithdrawCashCommand(
                ShiftId: request.ShiftId,
                Reason: request.Reason,
                Amount: request.Amount,
                Concept: request.Concept,
                Notes: request.Notes,
                LocalDate: localDate,
                UserId: userId,
                UserNameSnapshot: userName,
                PurchaseId: request.PurchaseId,
                ExpenseCategoryId: request.ExpenseCategoryId),
            utcNow,
            cancellationToken);
    }
}
