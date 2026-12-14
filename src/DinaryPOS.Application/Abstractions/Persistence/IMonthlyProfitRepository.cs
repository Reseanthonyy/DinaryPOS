using DinaryPOS.Application.Features.Reports.GetMonthlyExpenseDetails;
using DinaryPOS.Application.Features.Reports.GetMonthlyProfit;

namespace DinaryPOS.Application.Abstractions.Persistence;

public interface IMonthlyProfitRepository
{
    Task<MonthlyProfitResultDto> GetMonthlyProfitAsync(
        TimeSpan localOffset,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<MonthlyExpenseDetailDto>> GetMonthlyExpenseDetailsAsync(
        int year,
        int month,
        CancellationToken cancellationToken = default);
}
