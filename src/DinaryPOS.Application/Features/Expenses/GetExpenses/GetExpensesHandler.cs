using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Domain.Expenses;

namespace DinaryPOS.Application.Features.Expenses.GetExpenses;

public sealed record ExpensesFilter(
    DateOnly? FromDate = null,
    DateOnly? ToDate = null,
    Guid? CategoryId = null,
    string? SearchText = null);

public sealed record ExpenseDto(
    Guid Id,
    string Concept,
    Guid? CategoryId,
    string CategoryName,
    decimal Amount,
    DateOnly ExpenseDate,
    ExpenseFrequency Frequency,
    string? Notes,
    Guid? RecurringExpenseId,
    string? UserName = null,
    Guid? CashRegisterMovementId = null,
    string? CashRegisterFolioSnapshot = null)
{
    public bool IsFromCashRegister => CashRegisterMovementId.HasValue;
}

public sealed record ExpensesQueryResult(
    IReadOnlyList<ExpenseDto> Rows,
    int Count,
    decimal TotalAmount,
    int PageNumber = 1,
    int? PageSize = null);

public sealed class GetExpensesHandler
{
    private readonly IExpenseRepository _repository;

    public GetExpensesHandler(IExpenseRepository repository)
    {
        _repository = repository;
    }

    public Task<ExpensesQueryResult> HandleAsync(
        ExpensesFilter filter,
        CancellationToken cancellationToken = default)
        => _repository.GetExpensesAsync(filter, pageRequest: null, cancellationToken);

    public Task<ExpensesQueryResult> HandleAsync(
        ExpensesFilter filter,
        PageRequest pageRequest,
        CancellationToken cancellationToken = default)
        => _repository.GetExpensesAsync(filter, pageRequest, cancellationToken);
}
