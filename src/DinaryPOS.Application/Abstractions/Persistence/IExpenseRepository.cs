using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Application.Features.Expenses.GetExpenseCategories;
using DinaryPOS.Application.Features.Expenses.GetExpenses;
using DinaryPOS.Application.Features.Expenses.SaveExpense;
using DinaryPOS.Application.Features.Expenses.SaveExpenseCategory;
using DinaryPOS.Domain.Common;

namespace DinaryPOS.Application.Abstractions.Persistence;

public interface IExpenseRepository
{
    Task<IReadOnlyList<ExpenseCategoryDto>> GetCategoriesAsync(
        CancellationToken cancellationToken = default);

    Task<Result<Guid>> SaveCategoryAsync(
        SaveExpenseCategoryRequest request,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken = default);

    Task<Result> DeleteCategoryAsync(
        Guid categoryId,
        CancellationToken cancellationToken = default);

    Task<ExpensesQueryResult> GetExpensesAsync(
        ExpensesFilter filter,
        PageRequest? pageRequest = null,
        CancellationToken cancellationToken = default);

    Task<Result<Guid>> SaveExpenseAsync(
        SaveExpenseRequest request,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken = default);

    Task<Result> DeleteExpenseAsync(
        Guid expenseId,
        CancellationToken cancellationToken = default);
}
