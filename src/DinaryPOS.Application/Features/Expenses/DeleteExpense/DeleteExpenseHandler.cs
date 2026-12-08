using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Domain.Common;

namespace DinaryPOS.Application.Features.Expenses.DeleteExpense;

public sealed class DeleteExpenseHandler
{
    private readonly IExpenseRepository _repository;

    public DeleteExpenseHandler(IExpenseRepository repository)
    {
        _repository = repository;
    }

    public Task<Result> HandleAsync(
        Guid id,
        CancellationToken cancellationToken = default)
        => _repository.DeleteExpenseAsync(id, cancellationToken);
}
