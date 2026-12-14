using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Domain.Expenses;

namespace DinaryPOS.Application.Features.Expenses.GetRecurringExpenses;

public sealed record RecurringExpenseDto(
    Guid Id,
    string Concept,
    Guid? CategoryId,
    string CategoryName,
    bool IsFixedAmount,
    decimal? DefaultAmount,
    RecurrencePeriod Period,
    DateOnly NextDueDate,
    bool AutoRegister,
    bool IsActive,
    string? Notes,
    DateOnly? LastProcessedDueDate);

public sealed class GetRecurringExpensesHandler
{
    private readonly IExpenseRepository _repository;

    public GetRecurringExpensesHandler(IExpenseRepository repository)
    {
        _repository = repository;
    }

    public Task<IReadOnlyList<RecurringExpenseDto>> HandleAsync(CancellationToken cancellationToken = default)
        => _repository.GetRecurringExpensesAsync(cancellationToken);
}
