using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Domain.Common;

namespace DinaryPOS.Application.Features.Expenses.DeleteRecurringExpense;

public sealed class DeleteRecurringExpenseHandler
{
    private readonly IExpenseRepository _repository;

    public DeleteRecurringExpenseHandler(IExpenseRepository repository)
    {
        _repository = repository;
    }

    public Task<Result> HandleAsync(Guid id, CancellationToken cancellationToken = default)
        => _repository.DeleteRecurringExpenseAsync(id, cancellationToken);
}
