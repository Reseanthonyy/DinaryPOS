using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Common.Pagination;

namespace DinaryPOS.Application.Features.BusinessIntelligence.GetDeadStock;

public sealed record DeadStockFilter(
    int InactivityDays = 60,
    Guid? SupplierId = null,
    bool OnlyWithoutSupplier = false,
    Guid? CategoryId = null,
    bool OnlyWithoutCategory = false,
    string? SearchText = null);

public sealed record DeadStockRowDto(
    Guid ProductId,
    string Name,
    string? Barcode,
    string UnitSymbol,
    string? SupplierName,
    string? CategoryName,
    decimal CurrentStock,
    decimal? PurchasePrice,
    decimal SalePrice,
    decimal TrappedCapital,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? LastSaleAtUtc,
    int? DaysSinceLastSale);

public sealed record DeadStockResultDto(
    IReadOnlyList<DeadStockRowDto> Items,
    int TotalCount,
    decimal TotalTrappedCapital,
    decimal TotalUnits,
    int ProductsWithoutCostCount);

public sealed class GetDeadStockHandler
{
    private readonly IBusinessIntelligenceRepository _repository;
    private readonly TimeProvider _timeProvider;

    public GetDeadStockHandler(
        IBusinessIntelligenceRepository repository,
        TimeProvider? timeProvider = null)
    {
        _repository = repository;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public Task<DeadStockResultDto> HandleAsync(
        DeadStockFilter filter,
        PageRequest? page = null,
        CancellationToken cancellationToken = default)
        => _repository.GetDeadStockAsync(
            filter,
            page ?? new PageRequest(1, 25),
            _timeProvider.GetLocalNow(),
            cancellationToken);
}
