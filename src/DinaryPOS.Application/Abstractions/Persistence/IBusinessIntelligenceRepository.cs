using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Application.Features.BusinessIntelligence;
using DinaryPOS.Application.Features.BusinessIntelligence.GetAbcAnalysis;
using DinaryPOS.Application.Features.BusinessIntelligence.GetDeadStock;
using DinaryPOS.Application.Features.BusinessIntelligence.GetSalesPatterns;
using DinaryPOS.Application.Features.BusinessIntelligence.GetSmartRestock;

namespace DinaryPOS.Application.Abstractions.Persistence;

public interface IBusinessIntelligenceRepository
{
    Task<SmartRestockResultDto> GetSmartRestockAsync(
        SmartRestockFilter filter,
        PageRequest page,
        DateTimeOffset localNow,
        CancellationToken cancellationToken = default);

    Task<AbcAnalysisResultDto> GetAbcAnalysisAsync(
        AbcAnalysisFilter filter,
        PageRequest page,
        DateTimeOffset localNow,
        CancellationToken cancellationToken = default);

    Task<DeadStockResultDto> GetDeadStockAsync(
        DeadStockFilter filter,
        PageRequest page,
        DateTimeOffset localNow,
        CancellationToken cancellationToken = default);

    Task<SalesPatternsDto> GetSalesPatternsAsync(
        BiPeriod period,
        DateTimeOffset localNow,
        CancellationToken cancellationToken = default);
}
