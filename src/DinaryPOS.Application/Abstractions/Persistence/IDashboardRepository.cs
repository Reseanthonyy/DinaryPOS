using DinaryPOS.Application.Features.Dashboard.GetDashboardSummary;

namespace DinaryPOS.Application.Abstractions.Persistence;

public interface IDashboardRepository
{
    Task<DashboardSummaryDto> GetSummaryAsync(
        DashboardPeriod period,
        DateTimeOffset localNow,
        CancellationToken cancellationToken = default);
}
