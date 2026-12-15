using DinaryPOS.Application.Features.Customers.GetCustomers;
using DinaryPOS.Application.Features.Sales.PosCustomers;
using DinaryPOS.Domain.Sales;

namespace DinaryPOS.Application.Abstractions.Persistence;

public interface ICustomerRepository
{
    Task<IReadOnlyList<CustomerLookupDto>> SearchActiveAsync(
        string? searchText = null,
        int limit = 50,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<CustomerListItemDto>> GetListAsync(
        CustomerFilter filter,
        CancellationToken cancellationToken = default);

    Task<Customer?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<bool> NameExistsAsync(
        string name,
        Guid? excludeCustomerId = null,
        CancellationToken cancellationToken = default);

    Task AddAsync(Customer customer, CancellationToken cancellationToken = default);

    Task UpdateAsync(Customer customer, CancellationToken cancellationToken = default);

    Task SoftDeleteAsync(Guid id, DateTimeOffset utcNow, CancellationToken cancellationToken = default);
}
