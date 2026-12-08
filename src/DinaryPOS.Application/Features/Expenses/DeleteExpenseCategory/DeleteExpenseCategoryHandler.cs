using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Domain.Common;

namespace DinaryPOS.Application.Features.Expenses.DeleteExpenseCategory;

public sealed class DeleteExpenseCategoryHandler
{
    private readonly IExpenseRepository _repository;

    public DeleteExpenseCategoryHandler(IExpenseRepository repository)
    {
        _repository = repository;
    }

    public Task<Result> HandleAsync(
        Guid id,
        CancellationToken cancellationToken = default)
        => _repository.DeleteCategoryAsync(id, cancellationToken);
}
