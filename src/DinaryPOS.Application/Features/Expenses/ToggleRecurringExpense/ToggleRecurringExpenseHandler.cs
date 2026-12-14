using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Domain.Common;

namespace DinaryPOS.Application.Features.Expenses.ToggleRecurringExpense;

public sealed class ToggleRecurringExpenseHandler
{
    private readonly IExpenseRepository _repository;
    private readonly TimeProvider _timeProvider;

    public ToggleRecurringExpenseHandler(
        IExpenseRepository repository,
        TimeProvider timeProvider)
    {
        _repository = repository;
        _timeProvider = timeProvider;
    }

    public Task<Result> HandleAsync(
        Guid id,
        bool isActive,
        DateOnly? localToday = null,
        CancellationToken cancellationToken = default)
    {
        var today = localToday ?? DateOnly.FromDateTime(_timeProvider.GetLocalNow().DateTime);
        return _repository.SetRecurringActiveAsync(id, isActive, today, _timeProvider.GetUtcNow(), cancellationToken);
    }
}
