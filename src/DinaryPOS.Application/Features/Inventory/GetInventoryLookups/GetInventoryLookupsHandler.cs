using DinaryPOS.Application.Abstractions.Persistence;

namespace DinaryPOS.Application.Features.Inventory.GetInventoryLookups;

public sealed record UnitLookupDto(Guid Id, string Name, string Symbol, bool IsDefault)
{
    public string DisplayLabel => $"{Name} ({Symbol})";
}

public sealed record LookupItemDto(Guid Id, string Name);

public sealed record SalesGroupLookupDto(Guid Id, string Name, string? ColorHex, bool IsSystem);

public sealed record InventoryLookupsDto(
    IReadOnlyList<UnitLookupDto> Units,
    IReadOnlyList<LookupItemDto> Categories,
    IReadOnlyList<LookupItemDto> Suppliers,
    IReadOnlyList<SalesGroupLookupDto> SalesGroups);

public sealed class GetInventoryLookupsHandler
{
    private readonly IInventoryRepository _repository;

    public GetInventoryLookupsHandler(IInventoryRepository repository)
    {
        _repository = repository;
    }

    public Task<InventoryLookupsDto> HandleAsync(CancellationToken cancellationToken = default)
        => _repository.GetLookupsAsync(cancellationToken);
}
