using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Expenses;

namespace DinaryPOS.Application.Features.Expenses.SaveExpense;

public sealed record SaveExpenseRequest(
    Guid? Id,
    string Concept,
    Guid? CategoryId,
    decimal Amount,
    DateOnly ExpenseDate,
    ExpenseFrequency Frequency,
    string? Notes);

public sealed class SaveExpenseHandler
{
    private readonly IExpenseRepository _repository;
    private readonly TimeProvider _timeProvider;

    public SaveExpenseHandler(
        IExpenseRepository repository,
        TimeProvider timeProvider)
    {
        _repository = repository;
        _timeProvider = timeProvider;
    }

    public Task<Result<Guid>> HandleAsync(
        SaveExpenseRequest request,
        CancellationToken cancellationToken = default)
        => _repository.SaveExpenseAsync(request, _timeProvider.GetUtcNow(), cancellationToken);
}
