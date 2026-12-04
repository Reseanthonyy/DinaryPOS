namespace DinaryPOS.Application.Features.Inventory;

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
