using DinaryPOS.Application.Abstractions.Persistence;

namespace DinaryPOS.Application.Features.Reports.GetMonthlyExpenseDetails;

public sealed record MonthlyExpenseDetailDto(
    Guid Id,
    DateOnly ExpenseDate,
    string CategoryName,
    string Concept,
    string? Notes,
    string? UserName,
    decimal Amount);

public sealed class GetMonthlyExpenseDetailsHandler
{
    private readonly IMonthlyProfitRepository _repository;

    public GetMonthlyExpenseDetailsHandler(IMonthlyProfitRepository repository)
    {
        _repository = repository;
    }

    public Task<IReadOnlyList<MonthlyExpenseDetailDto>> HandleAsync(
        int year,
        int month,
        CancellationToken cancellationToken = default)
        => _repository.GetMonthlyExpenseDetailsAsync(year, month, cancellationToken);
}
