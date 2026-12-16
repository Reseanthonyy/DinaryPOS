using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Application.Features.Reports.GetProfitByProduct;

namespace DinaryPOS.Application.Abstractions.Persistence;

public interface IProfitByProductRepository
{
    Task<ProfitByProductResultDto> GetProfitByProductAsync(
        ProfitByProductFilter filter,
        PageRequest? pageRequest = null,
        CancellationToken cancellationToken = default);
}
