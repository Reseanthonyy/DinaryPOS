using DinaryPOS.Application.Features.Reports.GetMonthlyExpenseDetails;
using DinaryPOS.Application.Features.Reports.GetMonthlyProfit;
using DinaryPOS.Application.Features.Reports.GetMonthlyShrinkageDetails;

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

    Task<IReadOnlyList<MonthlyShrinkageDetailDto>> GetMonthlyShrinkageDetailsAsync(
        int year,
        int month,
        TimeSpan localOffset,
        CancellationToken cancellationToken = default);
}
