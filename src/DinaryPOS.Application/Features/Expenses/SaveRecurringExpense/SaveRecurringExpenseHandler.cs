using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Expenses;

namespace DinaryPOS.Application.Features.Expenses.SaveRecurringExpense;

public sealed record SaveRecurringExpenseRequest(
    Guid? Id,
    string Concept,
    Guid? CategoryId,
    bool IsFixedAmount,
    decimal? DefaultAmount,
    RecurrencePeriod Period,
    DateOnly NextDueDate,
    bool AutoRegister,
    string? Notes);

public sealed class SaveRecurringExpenseHandler
{
    private readonly IExpenseRepository _repository;
    private readonly TimeProvider _timeProvider;

    public SaveRecurringExpenseHandler(
        IExpenseRepository repository,
        TimeProvider timeProvider)
    {
        _repository = repository;
        _timeProvider = timeProvider;
    }

    public Task<Result<Guid>> HandleAsync(
        SaveRecurringExpenseRequest request,
        DateOnly? localToday = null,
        CancellationToken cancellationToken = default)
    {
        var today = localToday ?? DateOnly.FromDateTime(_timeProvider.GetLocalNow().DateTime);
        return _repository.SaveRecurringExpenseAsync(request, today, _timeProvider.GetUtcNow(), cancellationToken);
    }
}
