using DinaryPOS.Application.Features.Suppliers.GetSuppliers;
using DinaryPOS.Domain.Inventory;

namespace DinaryPOS.Application.Abstractions.Persistence;

public interface ISupplierRepository
{
    Task<IReadOnlyList<SupplierListItemDto>> GetListAsync(
        SupplierFilter filter,
        CancellationToken cancellationToken = default);

    Task<Supplier?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<bool> NameExistsAsync(
        string name,
        Guid? excludeSupplierId = null,
        CancellationToken cancellationToken = default);

    Task AddAsync(Supplier supplier, CancellationToken cancellationToken = default);

    Task UpdateAsync(Supplier supplier, CancellationToken cancellationToken = default);

    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}
