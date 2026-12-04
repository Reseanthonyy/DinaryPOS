using DinaryPOS.Application.Abstractions.Persistence;

namespace DinaryPOS.Application.Features.Suppliers.GetSuppliers;

public sealed record SupplierFilter(string? SearchText = null);

public sealed record SupplierListItemDto(
    Guid Id,
    string Name,
    string? ContactName,
    string? Phone,
    string? Email,
    string? Notes,
    int ProductCount);

public sealed class GetSuppliersHandler
{
    private readonly ISupplierRepository _repository;

    public GetSuppliersHandler(ISupplierRepository repository)
    {
        _repository = repository;
    }

    public Task<IReadOnlyList<SupplierListItemDto>> HandleAsync(
        SupplierFilter filter,
        CancellationToken cancellationToken = default)
        => _repository.GetListAsync(filter, cancellationToken);
}
