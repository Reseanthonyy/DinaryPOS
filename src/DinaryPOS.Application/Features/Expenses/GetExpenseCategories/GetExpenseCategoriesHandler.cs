using DinaryPOS.Application.Abstractions.Persistence;

namespace DinaryPOS.Application.Features.Expenses.GetExpenseCategories;

public sealed record ExpenseCategoryDto(
    Guid Id,
    string Name,
    bool IsSystem,
    int ExpensesCount);

public sealed class GetExpenseCategoriesHandler
{
    private readonly IExpenseRepository _repository;

    public GetExpenseCategoriesHandler(IExpenseRepository repository)
    {
        _repository = repository;
    }

    public Task<IReadOnlyList<ExpenseCategoryDto>> HandleAsync(CancellationToken cancellationToken = default)
        => _repository.GetCategoriesAsync(cancellationToken);
}
