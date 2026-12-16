using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Common.Pagination;

namespace DinaryPOS.Application.Features.Reports.GetProfitByProduct;

public sealed record ProfitByProductFilter(
    string? SearchText = null,
    DateTimeOffset? FromUtc = null,
    DateTimeOffset? ToUtc = null,
    Guid? SupplierId = null,
    bool OnlyWithoutSupplier = false,
    Guid? CategoryId = null,
    bool OnlyWithoutCategory = false);

public sealed record ProfitByProductRowDto(
    Guid ProductId,
    string? Barcode,
    string ProductName,
    string UnitSymbol,
    bool IsProductActive,
    Guid? SupplierId,
    string? SupplierName,
    Guid? CategoryId,
    string? CategoryName,
    decimal UnitsSold,
    decimal SubtotalTotal,
    decimal TaxTotal,
    decimal SalesTotal,
    decimal? CostOfGoodsSold,
    decimal? Profit,
    int ItemsWithoutCostCount);

public sealed record ProfitByProductSummaryDto(
    int ProductsCount,
    decimal TotalUnitsSold,
    decimal TotalSales,
    decimal TotalCost,
    decimal TotalTax,
    decimal TotalProfit,
    int ItemsWithoutCostCount);

public sealed record ProfitByProductResultDto(
    IReadOnlyList<ProfitByProductRowDto> Rows,
    ProfitByProductSummaryDto Summary,
    int TotalCount = 0,
    int PageNumber = 1,
    int? PageSize = null);

public sealed class GetProfitByProductHandler
{
    private readonly IProfitByProductRepository _repository;

    public GetProfitByProductHandler(IProfitByProductRepository repository)
    {
        _repository = repository;
    }

    public Task<ProfitByProductResultDto> HandleAsync(
        ProfitByProductFilter filter,
        PageRequest? pageRequest = null,
        CancellationToken cancellationToken = default)
        => _repository.GetProfitByProductAsync(filter, pageRequest, cancellationToken);
}
