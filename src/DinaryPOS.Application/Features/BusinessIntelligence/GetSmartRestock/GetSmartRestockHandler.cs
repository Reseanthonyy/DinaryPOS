using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Common.Pagination;

namespace DinaryPOS.Application.Features.BusinessIntelligence.GetSmartRestock;

public enum SmartRestockStatusFilter
{
    All,
    Restock,
    ReviewCount,
}

public sealed record SmartRestockFilter(
    int CoverageDays = 7,
    SmartRestockStatusFilter StatusFilter = SmartRestockStatusFilter.All,
    Guid? SupplierId = null,
    bool OnlyWithoutSupplier = false,
    Guid? CategoryId = null,
    bool OnlyWithoutCategory = false,
    string? SearchText = null);

public sealed record SmartRestockRowDto(
    Guid ProductId,
    string Name,
    string? Barcode,
    string UnitSymbol,
    string? SupplierName,
    string? CategoryName,
    decimal CurrentStock,
    decimal? MinStock,
    decimal? PurchasePrice,
    decimal SoldLast30Days,
    decimal DailyDemand,
    decimal? DaysOfCoverage,
    decimal SuggestedOrderQty,
    decimal? EstimatedOrderCost,
    decimal? GrossProfitLast30Days,
    bool IsDesynchronized,
    bool IsOutOfStock,
    string StatusLabel);

public sealed record SmartRestockResultDto(
    IReadOnlyList<SmartRestockRowDto> Items,
    int TotalCount,
    int AllCount,
    int RestockCount,
    int ReviewCount,
    decimal TotalEstimatedCost);

public sealed class GetSmartRestockHandler
{
    private readonly IBusinessIntelligenceRepository _repository;
    private readonly TimeProvider _timeProvider;

    public GetSmartRestockHandler(
        IBusinessIntelligenceRepository repository,
        TimeProvider? timeProvider = null)
    {
        _repository = repository;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public Task<SmartRestockResultDto> HandleAsync(
        SmartRestockFilter filter,
        PageRequest? page = null,
        CancellationToken cancellationToken = default)
        => _repository.GetSmartRestockAsync(
            filter,
            page ?? new PageRequest(1, 25),
            _timeProvider.GetLocalNow(),
            cancellationToken);
}
