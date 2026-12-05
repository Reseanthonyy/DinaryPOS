using DinaryPOS.Application.Features.Sales.PosCustomers;
using DinaryPOS.Domain.Sales;

namespace DinaryPOS.Application.Abstractions.Persistence;

public interface ICustomerRepository
{
    Task<IReadOnlyList<CustomerLookupDto>> SearchActiveAsync(
        string? searchText = null,
        CancellationToken cancellationToken = default);

    Task<Customer?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<bool> NameExistsAsync(string name, CancellationToken cancellationToken = default);

    Task AddAsync(Customer customer, CancellationToken cancellationToken = default);
}
