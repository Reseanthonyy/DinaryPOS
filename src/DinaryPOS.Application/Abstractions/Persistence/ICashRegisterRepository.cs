using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Application.Features.CashRegister;
using DinaryPOS.Domain.Common;

namespace DinaryPOS.Application.Abstractions.Persistence;

public interface ICashRegisterRepository
{
    Task<ActiveCashRegisterDto?> GetActiveShiftForUserAsync(
        Guid? userId,
        CancellationToken cancellationToken = default);

    Task<Result<ActiveCashRegisterDto>> OpenShiftAsync(
        decimal openingFund,
        DateTimeOffset utcNow,
        Guid? userId,
        string? userNameSnapshot,
        CancellationToken cancellationToken = default);

    Task<Result<CashRegisterMovementDto>> DepositCashAsync(
        Guid shiftId,
        decimal amount,
        string concept,
        string? notes,
        DateTimeOffset utcNow,
        Guid? userId,
        string? userNameSnapshot,
        CancellationToken cancellationToken = default);

    Task<Result<CashRegisterMovementDto>> WithdrawCashAsync(
        WithdrawCashCommand command,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken = default);

    Task<Result<CashRegisterCutDetailDto>> CloseShiftAsync(
        CloseCashRegisterCommand command,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<CashRegisterCutListItemDto>> GetOpenShiftsAsync(
        CancellationToken cancellationToken = default);

    Task<PagedResult<CashRegisterCutListItemDto>> GetClosedShiftsPageAsync(
        PageRequest pageRequest,
        CancellationToken cancellationToken = default);

    Task<CashRegisterCutDetailDto?> GetCutDetailAsync(
        Guid shiftId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<UnpaidPurchaseOptionDto>> GetUnpaidCompletedPurchasesAsync(
        CancellationToken cancellationToken = default);
}
