using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Application.Features.Expenses.ConfirmRecurringPayment;
using DinaryPOS.Application.Features.Expenses.GetExpenseCategories;
using DinaryPOS.Application.Features.Expenses.GetExpenses;
using DinaryPOS.Application.Features.Expenses.GetRecurringExpenses;
using DinaryPOS.Application.Features.Expenses.ProcessDueRecurringExpenses;
using DinaryPOS.Application.Features.Expenses.SaveExpense;
using DinaryPOS.Application.Features.Expenses.SaveExpenseCategory;
using DinaryPOS.Application.Features.Expenses.SaveRecurringExpense;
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

    Task<IReadOnlyList<RecurringExpenseDto>> GetRecurringExpensesAsync(
        CancellationToken cancellationToken = default);

    Task<Result<Guid>> SaveRecurringExpenseAsync(
        SaveRecurringExpenseRequest request,
        DateOnly localToday,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken = default);

    Task<Result> DeleteRecurringExpenseAsync(
        Guid recurringExpenseId,
        CancellationToken cancellationToken = default);

    Task<Result> SetRecurringActiveAsync(
        Guid recurringExpenseId,
        bool isActive,
        DateOnly localToday,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken = default);

    Task<RecurringProcessSummaryDto> ProcessDueRecurringExpensesAsync(
        DateOnly localToday,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken = default);

    Task<Result<Guid>> ConfirmRecurringPaymentAsync(
        ConfirmRecurringPaymentRequest request,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken = default);

    Task<Result> SkipRecurringPeriodAsync(
        Guid recurringExpenseId,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken = default);
}
