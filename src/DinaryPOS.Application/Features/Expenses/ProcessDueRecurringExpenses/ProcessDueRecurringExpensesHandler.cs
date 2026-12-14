using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Domain.Expenses;

namespace DinaryPOS.Application.Features.Expenses.ProcessDueRecurringExpenses;

public sealed record DueRecurringExpenseDto(
    Guid Id,
    string Concept,
    Guid? CategoryId,
    string CategoryName,
    bool IsFixedAmount,
    decimal? DefaultAmount,
    RecurrencePeriod Period,
    DateOnly DueDate,
    bool IsOverdue,
    string? Notes);

public sealed record RecurringProcessSummaryDto(
    int AutoRegisteredCount,
    decimal AutoRegisteredTotal,
    IReadOnlyList<DueRecurringExpenseDto> PendingReminders);

public sealed class ProcessDueRecurringExpensesHandler
{
    private readonly IExpenseRepository _repository;
    private readonly TimeProvider _timeProvider;

    public ProcessDueRecurringExpensesHandler(
        IExpenseRepository repository,
        TimeProvider timeProvider)
    {
        _repository = repository;
        _timeProvider = timeProvider;
    }

    public Task<RecurringProcessSummaryDto> HandleAsync(
        DateOnly? localToday = null,
        CancellationToken cancellationToken = default)
    {
        var utcNow = _timeProvider.GetUtcNow();
        var today = localToday ?? DateOnly.FromDateTime(_timeProvider.GetLocalNow().DateTime);
        return _repository.ProcessDueRecurringExpensesAsync(today, utcNow, cancellationToken);
    }
}
