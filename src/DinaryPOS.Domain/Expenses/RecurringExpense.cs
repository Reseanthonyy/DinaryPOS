using DinaryPOS.Domain.Common;

namespace DinaryPOS.Domain.Expenses;

/// <summary>
/// Pure date schedule calculation helpers for recurring expenses.
/// </summary>
public static class RecurrenceScheduleCalculator
{
    public const int ReminderWindowDays = 3;

    public static DateOnly ComputeNextDueDate(
        DateOnly currentDueDate,
        RecurrencePeriod period,
        int anchorDayOfMonth)
    {
        return period switch
        {
            RecurrencePeriod.Weekly => currentDueDate.AddDays(7),
            RecurrencePeriod.Biweekly => currentDueDate.AddDays(14),
            RecurrencePeriod.Monthly => AddMonthsClamped(currentDueDate, 1, anchorDayOfMonth),
            RecurrencePeriod.Bimonthly => AddMonthsClamped(currentDueDate, 2, anchorDayOfMonth),
            RecurrencePeriod.Annual => AddMonthsClamped(currentDueDate, 12, anchorDayOfMonth),
            _ => AddMonthsClamped(currentDueDate, 1, anchorDayOfMonth),
        };
    }

    public static bool IsWithinReminderWindow(DateOnly nextDueDate, DateOnly today)
        => nextDueDate <= today.AddDays(ReminderWindowDays);

    private static DateOnly AddMonthsClamped(DateOnly date, int months, int anchorDay)
    {
        var safeAnchor = Math.Clamp(anchorDay, 1, 31);
        var shifted = date.AddMonths(months);
        var maxDay = DateTime.DaysInMonth(shifted.Year, shifted.Month);
        return new DateOnly(shifted.Year, shifted.Month, Math.Min(safeAnchor, maxDay));
    }
}

/// <summary>
/// Scheduled recurring expense rule (fixed auto-registered or variable with reminder).
/// </summary>
public sealed class RecurringExpense : AuditableEntity
{
    private RecurringExpense()
    {
    }

    public string Concept { get; private set; } = string.Empty;

    public Guid? ExpenseCategoryId { get; private set; }

    public bool IsFixedAmount { get; private set; }

    public decimal? DefaultAmount { get; private set; }

    public RecurrencePeriod Period { get; private set; }

    public int AnchorDayOfMonth { get; private set; }

    public DateOnly NextDueDate { get; private set; }

    public bool AutoRegister { get; private set; }

    public string? Notes { get; private set; }

    public DateOnly? LastProcessedDueDate { get; private set; }

    public ExpenseFrequency DefaultExpenseFrequency
        => IsFixedAmount ? ExpenseFrequency.FixedMonthly : ExpenseFrequency.VariableMonthly;

    public static Result<RecurringExpense> Create(
        string concept,
        Guid? expenseCategoryId,
        bool isFixedAmount,
        decimal? defaultAmount,
        RecurrencePeriod period,
        DateOnly nextDueDate,
        bool autoRegister,
        string? notes,
        DateTimeOffset utcNow)
    {
        var validation = ValidateInputs(concept, isFixedAmount, defaultAmount, notes);
        if (validation.IsFailure)
        {
            return Result.Failure<RecurringExpense>(validation.Error);
        }

        var (cleanConcept, normalizedAmount, cleanNotes) = validation.Value;

        var recurring = new RecurringExpense
        {
            Concept = cleanConcept,
            ExpenseCategoryId = expenseCategoryId,
            IsFixedAmount = isFixedAmount,
            DefaultAmount = normalizedAmount,
            Period = period,
            AnchorDayOfMonth = nextDueDate.Day,
            NextDueDate = nextDueDate,
            AutoRegister = isFixedAmount && autoRegister,
            Notes = cleanNotes,
            CreatedAtUtc = utcNow,
            UpdatedAtUtc = utcNow,
        };

        return Result.Success(recurring);
    }

    public Result Update(
        string concept,
        Guid? expenseCategoryId,
        bool isFixedAmount,
        decimal? defaultAmount,
        RecurrencePeriod period,
        DateOnly nextDueDate,
        bool autoRegister,
        string? notes,
        DateTimeOffset utcNow)
    {
        var validation = ValidateInputs(concept, isFixedAmount, defaultAmount, notes);
        if (validation.IsFailure)
        {
            return Result.Failure(validation.Error);
        }

        var (cleanConcept, normalizedAmount, cleanNotes) = validation.Value;

        Concept = cleanConcept;
        ExpenseCategoryId = expenseCategoryId;
        IsFixedAmount = isFixedAmount;
        DefaultAmount = normalizedAmount;
        Period = period;
        AnchorDayOfMonth = nextDueDate.Day;
        NextDueDate = nextDueDate;
        AutoRegister = isFixedAmount && autoRegister;
        Notes = cleanNotes;
        MarkUpdated(utcNow);
        return Result.Success();
    }

    public void AdvanceDueDate(DateOnly processedDueDate, DateTimeOffset utcNow)
    {
        LastProcessedDueDate = processedDueDate;
        NextDueDate = RecurrenceScheduleCalculator.ComputeNextDueDate(
            processedDueDate,
            Period,
            AnchorDayOfMonth);
        MarkUpdated(utcNow);
    }

    /// <summary>
    /// Reactivates a paused rule without charging skipped pause periods,
    /// advancing <see cref="NextDueDate"/> to the next active due date on or after <paramref name="localToday"/>.
    /// </summary>
    public void Reactivate(DateOnly localToday, DateTimeOffset utcNow)
    {
        while (NextDueDate < localToday)
        {
            NextDueDate = RecurrenceScheduleCalculator.ComputeNextDueDate(
                NextDueDate,
                Period,
                AnchorDayOfMonth);
        }

        Activate(utcNow);
        MarkUpdated(utcNow);
    }

    private static Result<(string Concept, decimal? DefaultAmount, string? Notes)> ValidateInputs(
        string? concept,
        bool isFixedAmount,
        decimal? defaultAmount,
        string? notes)
    {
        var cleanConcept = concept?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(cleanConcept))
        {
            return Result.Failure<(string, decimal?, string?)>(
                DomainError.Validation("RecurringExpense.EmptyConcept", "El concepto del gasto programado es obligatorio."));
        }

        if (cleanConcept.Length > 150)
        {
            return Result.Failure<(string, decimal?, string?)>(
                DomainError.Validation("RecurringExpense.ConceptTooLong", "El concepto no puede exceder 150 caracteres."));
        }

        decimal? normalizedAmount = defaultAmount.HasValue
            ? Math.Round(defaultAmount.Value, 2, MidpointRounding.AwayFromZero)
            : null;

        if (isFixedAmount && (!normalizedAmount.HasValue || normalizedAmount.Value <= 0m))
        {
            return Result.Failure<(string, decimal?, string?)>(
                DomainError.Validation("RecurringExpense.MissingFixedAmount", "Un gasto fijo programado requiere un monto mayor a cero."));
        }

        if (!isFixedAmount && normalizedAmount.HasValue && normalizedAmount.Value <= 0m)
        {
            return Result.Failure<(string, decimal?, string?)>(
                DomainError.Validation("RecurringExpense.InvalidSuggestedAmount", "El monto sugerido debe ser mayor a cero."));
        }

        var cleanNotes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        if (cleanNotes is not null && cleanNotes.Length > 500)
        {
            return Result.Failure<(string, decimal?, string?)>(
                DomainError.Validation("RecurringExpense.NotesTooLong", "La nota no puede exceder 500 caracteres."));
        }

        return Result.Success((cleanConcept, normalizedAmount, cleanNotes));
    }
}
