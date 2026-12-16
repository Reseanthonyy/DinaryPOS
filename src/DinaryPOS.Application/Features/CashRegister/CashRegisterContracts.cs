using DinaryPOS.Domain.CashRegister;
using DinaryPOS.Domain.Sales;

namespace DinaryPOS.Application.Features.CashRegister;

public sealed record CashRegisterChannelTotals(
    decimal Cash,
    decimal Card,
    decimal Transfer)
{
    public decimal Total => Math.Round(Cash + Card + Transfer, 2, MidpointRounding.AwayFromZero);
}

public sealed record ActiveCashRegisterDto(
    Guid ShiftId,
    long Folio,
    string FolioDisplay,
    DateTimeOffset OpenedAtUtc,
    Guid? UserId,
    string? UserName,
    decimal OpeningFund,
    decimal CurrentAvailableCash,
    decimal ExpectedCard,
    decimal ExpectedTransfer);

public sealed record CashRegisterMovementDto(
    Guid Id,
    Guid ShiftId,
    CashRegisterMovementType Type,
    CashWithdrawalReason? WithdrawalReason,
    CashPaymentChannel PaymentChannel,
    decimal Amount,
    string Concept,
    string? Notes,
    Guid? PurchaseId,
    string? PurchaseFolioSnapshot,
    Guid? ExpenseId,
    string? ExpenseCategoryNameSnapshot,
    Guid? SaleId,
    string? SaleFolioSnapshot,
    string? UserName,
    DateTimeOffset OccurredAtUtc);

public sealed record UnpaidPurchaseOptionDto(
    Guid Id,
    long Folio,
    string FolioDisplay,
    DateTimeOffset CompletedAtUtc,
    string? SupplierName,
    decimal Total)
{
    public string DisplayLabel => string.IsNullOrWhiteSpace(SupplierName)
        ? $"{FolioDisplay} · ${Total:N2}"
        : $"{FolioDisplay} · {SupplierName} · ${Total:N2}";

    public override string ToString() => DisplayLabel;
}

public sealed record CashRegisterCutListItemDto(
    Guid ShiftId,
    long Folio,
    string FolioDisplay,
    DateTimeOffset OpenedAtUtc,
    DateTimeOffset? ClosedAtUtc,
    CashRegisterShiftStatus Status,
    Guid? UserId,
    string? UserName,
    decimal OpeningFund,
    CashRegisterChannelTotals Expected,
    CashRegisterChannelTotals? Counted,
    CashRegisterChannelTotals? Difference);

public sealed record CashRegisterSettledSaleDto(
    Guid Id,
    long Folio,
    string FolioDisplay,
    DateTimeOffset SoldAtUtc,
    string? CustomerName,
    string? UserName,
    PaymentMethod PaymentMethod,
    SaleStatus Status,
    decimal SettledAmount,
    decimal RefundedAmount);

public sealed record CashRegisterCutDetailDto(
    Guid ShiftId,
    long Folio,
    string FolioDisplay,
    DateTimeOffset OpenedAtUtc,
    DateTimeOffset? ClosedAtUtc,
    CashRegisterShiftStatus Status,
    Guid? UserId,
    string? UserName,
    string? ClosingNotes,
    CashRegisterChannelTotals OpeningFund,
    CashRegisterChannelTotals Deposits,
    CashRegisterChannelTotals SettledSales,
    CashRegisterChannelTotals RefundsAndCancellations,
    CashRegisterChannelTotals PartialWithdrawals,
    CashRegisterChannelTotals ExpectedTotal,
    CashRegisterChannelTotals? CountedTotal,
    CashRegisterChannelTotals? DifferenceTotal,
    IReadOnlyList<CashRegisterMovementDto> DepositsList,
    IReadOnlyList<CashRegisterMovementDto> RefundsList,
    IReadOnlyList<CashRegisterMovementDto> WithdrawalsList,
    IReadOnlyList<CashRegisterSettledSaleDto> SettledSalesList);

public sealed record WithdrawCashCommand(
    Guid ShiftId,
    CashWithdrawalReason Reason,
    decimal Amount,
    string Concept,
    string? Notes,
    DateOnly LocalDate,
    Guid? UserId,
    string? UserNameSnapshot,
    Guid? PurchaseId = null,
    Guid? ExpenseCategoryId = null);

public sealed record CloseCashRegisterCommand(
    Guid ShiftId,
    decimal CountedCash,
    decimal CountedCard,
    decimal CountedTransfer,
    string? ClosingNotes);
