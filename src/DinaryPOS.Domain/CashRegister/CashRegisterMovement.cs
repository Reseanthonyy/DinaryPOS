using DinaryPOS.Domain.Common;

namespace DinaryPOS.Domain.CashRegister;

/// <summary>
/// Cash deposit, partial withdrawal, or refund recorded within a cash register shift.
/// </summary>
public sealed class CashRegisterMovement : Entity
{
    private CashRegisterMovement()
    {
    }

    public Guid CashRegisterShiftId { get; private set; }

    public CashRegisterMovementType Type { get; private set; }

    public CashWithdrawalReason? WithdrawalReason { get; private set; }

    public CashPaymentChannel PaymentChannel { get; private set; }

    public decimal Amount { get; private set; }

    public string Concept { get; private set; } = string.Empty;

    public string? Notes { get; private set; }

    public Guid? PurchaseId { get; private set; }

    public string? PurchaseFolioSnapshot { get; private set; }

    public Guid? ExpenseId { get; private set; }

    public string? ExpenseCategoryNameSnapshot { get; private set; }

    public Guid? SaleId { get; private set; }

    public string? SaleFolioSnapshot { get; private set; }

    public Guid? UserId { get; private set; }

    public string? UserNameSnapshot { get; private set; }

    public DateTimeOffset OccurredAtUtc { get; private set; }

    public static Result<CashRegisterMovement> CreateDeposit(
        Guid shiftId,
        decimal amount,
        string concept,
        string? notes,
        DateTimeOffset utcNow,
        Guid? userId = null,
        string? userNameSnapshot = null)
        => CreateCore(
            shiftId: shiftId,
            type: CashRegisterMovementType.CashDeposit,
            withdrawalReason: null,
            channel: CashPaymentChannel.Cash,
            amount: amount,
            concept: concept,
            notes: notes,
            utcNow: utcNow,
            userId: userId,
            userNameSnapshot: userNameSnapshot);

    public static Result<CashRegisterMovement> CreateWithdrawal(
        Guid shiftId,
        CashWithdrawalReason reason,
        decimal amount,
        string concept,
        string? notes,
        DateTimeOffset utcNow,
        Guid? userId = null,
        string? userNameSnapshot = null,
        Guid? purchaseId = null,
        string? purchaseFolioSnapshot = null,
        Guid? expenseId = null,
        string? expenseCategoryNameSnapshot = null)
        => CreateCore(
            shiftId: shiftId,
            type: CashRegisterMovementType.CashWithdrawal,
            withdrawalReason: reason,
            channel: CashPaymentChannel.Cash,
            amount: amount,
            concept: concept,
            notes: notes,
            utcNow: utcNow,
            userId: userId,
            userNameSnapshot: userNameSnapshot,
            purchaseId: purchaseId,
            purchaseFolioSnapshot: purchaseFolioSnapshot,
            expenseId: expenseId,
            expenseCategoryNameSnapshot: expenseCategoryNameSnapshot);

    public static Result<CashRegisterMovement> CreateSaleRefund(
        Guid shiftId,
        CashPaymentChannel channel,
        decimal amount,
        Guid saleId,
        string saleFolioSnapshot,
        string concept,
        DateTimeOffset utcNow,
        Guid? userId = null,
        string? userNameSnapshot = null)
        => CreateCore(
            shiftId: shiftId,
            type: CashRegisterMovementType.SaleRefund,
            withdrawalReason: null,
            channel: channel,
            amount: amount,
            concept: concept,
            notes: null,
            utcNow: utcNow,
            userId: userId,
            userNameSnapshot: userNameSnapshot,
            saleId: saleId,
            saleFolioSnapshot: saleFolioSnapshot);

    private static Result<CashRegisterMovement> CreateCore(
        Guid shiftId,
        CashRegisterMovementType type,
        CashWithdrawalReason? withdrawalReason,
        CashPaymentChannel channel,
        decimal amount,
        string concept,
        string? notes,
        DateTimeOffset utcNow,
        Guid? userId,
        string? userNameSnapshot,
        Guid? purchaseId = null,
        string? purchaseFolioSnapshot = null,
        Guid? expenseId = null,
        string? expenseCategoryNameSnapshot = null,
        Guid? saleId = null,
        string? saleFolioSnapshot = null)
    {
        if (shiftId == Guid.Empty)
        {
            return Result.Failure<CashRegisterMovement>(
                DomainError.Validation("CashRegister.InvalidShift", "No se especificó una caja abierta válida."));
        }

        var cleanConcept = concept?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(cleanConcept))
        {
            return Result.Failure<CashRegisterMovement>(
                DomainError.Validation("CashRegister.EmptyConcept", "El concepto del movimiento es obligatorio."));
        }

        if (cleanConcept.Length > 150)
        {
            return Result.Failure<CashRegisterMovement>(
                DomainError.Validation("CashRegister.ConceptTooLong", "El concepto no puede exceder 150 caracteres."));
        }

        var roundedAmount = Math.Round(amount, 2, MidpointRounding.AwayFromZero);
        if (roundedAmount <= 0m)
        {
            return Result.Failure<CashRegisterMovement>(
                DomainError.Validation("CashRegister.InvalidAmount", "El importe del movimiento debe ser mayor a cero."));
        }

        var cleanNotes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        if (cleanNotes is not null && cleanNotes.Length > 500)
        {
            return Result.Failure<CashRegisterMovement>(
                DomainError.Validation("CashRegister.NotesTooLong", "Las notas no pueden exceder 500 caracteres."));
        }

        return Result.Success(new CashRegisterMovement
        {
            CashRegisterShiftId = shiftId,
            Type = type,
            WithdrawalReason = withdrawalReason,
            PaymentChannel = channel,
            Amount = roundedAmount,
            Concept = cleanConcept,
            Notes = cleanNotes,
            PurchaseId = purchaseId,
            PurchaseFolioSnapshot = TrimOrNull(purchaseFolioSnapshot, 32),
            ExpenseId = expenseId,
            ExpenseCategoryNameSnapshot = TrimOrNull(expenseCategoryNameSnapshot, 80),
            SaleId = saleId,
            SaleFolioSnapshot = TrimOrNull(saleFolioSnapshot, 32),
            UserId = userId,
            UserNameSnapshot = TrimOrNull(userNameSnapshot, 150),
            OccurredAtUtc = utcNow,
        });
    }

    private static string? TrimOrNull(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length > maxLength ? trimmed[..maxLength] : trimmed;
    }

    public void LinkExpense(Guid expenseId)
    {
        if (expenseId != Guid.Empty && WithdrawalReason == CashWithdrawalReason.OperatingExpense)
        {
            ExpenseId = expenseId;
        }
    }
}
