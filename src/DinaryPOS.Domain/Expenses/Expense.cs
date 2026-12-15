using DinaryPOS.Domain.Common;

namespace DinaryPOS.Domain.Expenses;

/// <summary>
/// Recorded operational store expense.
/// </summary>
public sealed class Expense : AuditableEntity
{
    private Expense()
    {
    }

    public string Concept { get; private set; } = string.Empty;

    public Guid? ExpenseCategoryId { get; private set; }

    public decimal Amount { get; private set; }

    public DateOnly ExpenseDate { get; private set; }

    public ExpenseFrequency Frequency { get; private set; }

    public string? Notes { get; private set; }

    public Guid? RecurringExpenseId { get; private set; }

    public DateOnly? RecurringPeriodDate { get; private set; }

    public Guid? UserId { get; private set; }

    public string? UserNameSnapshot { get; private set; }

    public Guid? CashRegisterMovementId { get; private set; }

    public string? CashRegisterFolioSnapshot { get; private set; }

    public bool IsFromCashRegister => CashRegisterMovementId.HasValue;

    public static Result<Expense> Create(
        string concept,
        Guid? expenseCategoryId,
        decimal amount,
        DateOnly expenseDate,
        ExpenseFrequency frequency,
        string? notes,
        DateTimeOffset utcNow,
        Guid? recurringExpenseId = null,
        DateOnly? recurringPeriodDate = null,
        Guid? userId = null,
        string? userNameSnapshot = null,
        Guid? cashRegisterMovementId = null,
        string? cashRegisterFolioSnapshot = null)
    {
        var validation = ValidateInputs(concept, amount, notes);
        if (validation.IsFailure)
        {
            return Result.Failure<Expense>(validation.Error);
        }

        var (cleanConcept, normalizedAmount, cleanNotes) = validation.Value;

        var expense = new Expense
        {
            Concept = cleanConcept,
            ExpenseCategoryId = expenseCategoryId,
            Amount = normalizedAmount,
            ExpenseDate = expenseDate,
            Frequency = frequency,
            Notes = cleanNotes,
            RecurringExpenseId = recurringExpenseId,
            RecurringPeriodDate = recurringPeriodDate,
            UserId = userId,
            UserNameSnapshot = string.IsNullOrWhiteSpace(userNameSnapshot) ? null : userNameSnapshot.Trim(),
            CashRegisterMovementId = cashRegisterMovementId,
            CashRegisterFolioSnapshot = string.IsNullOrWhiteSpace(cashRegisterFolioSnapshot) ? null : cashRegisterFolioSnapshot.Trim(),
            CreatedAtUtc = utcNow,
            UpdatedAtUtc = utcNow,
        };

        return Result.Success(expense);
    }

    public Result Update(
        string concept,
        Guid? expenseCategoryId,
        decimal amount,
        DateOnly expenseDate,
        ExpenseFrequency frequency,
        string? notes,
        DateTimeOffset utcNow)
    {
        var validation = ValidateInputs(concept, amount, notes);
        if (validation.IsFailure)
        {
            return Result.Failure(validation.Error);
        }

        var (cleanConcept, normalizedAmount, cleanNotes) = validation.Value;

        if (IsFromCashRegister && normalizedAmount != Amount)
        {
            return Result.Failure(
                DomainError.Conflict(
                    "Expense.CashRegisterAmountLocked",
                    "El monto de un gasto originado en un retiro de caja no se puede modificar para mantener cuadrado el corte de caja."));
        }

        Concept = cleanConcept;
        ExpenseCategoryId = expenseCategoryId;
        Amount = normalizedAmount;
        ExpenseDate = expenseDate;
        Frequency = frequency;
        Notes = cleanNotes;
        MarkUpdated(utcNow);
        return Result.Success();
    }

    private static Result<(string Concept, decimal Amount, string? Notes)> ValidateInputs(
        string? concept,
        decimal amount,
        string? notes)
    {
        var cleanConcept = concept?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(cleanConcept))
        {
            return Result.Failure<(string, decimal, string?)>(
                DomainError.Validation("Expense.EmptyConcept", "El concepto del gasto es obligatorio."));
        }

        if (cleanConcept.Length > 150)
        {
            return Result.Failure<(string, decimal, string?)>(
                DomainError.Validation("Expense.ConceptTooLong", "El concepto no puede exceder 150 caracteres."));
        }

        var roundedAmount = Math.Round(amount, 2, MidpointRounding.AwayFromZero);
        if (roundedAmount <= 0m)
        {
            return Result.Failure<(string, decimal, string?)>(
                DomainError.Validation("Expense.InvalidAmount", "El monto del gasto debe ser mayor a cero."));
        }

        var cleanNotes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        if (cleanNotes is not null && cleanNotes.Length > 500)
        {
            return Result.Failure<(string, decimal, string?)>(
                DomainError.Validation("Expense.NotesTooLong", "La nota no puede exceder 500 caracteres."));
        }

        return Result.Success((cleanConcept, roundedAmount, cleanNotes));
    }
}
