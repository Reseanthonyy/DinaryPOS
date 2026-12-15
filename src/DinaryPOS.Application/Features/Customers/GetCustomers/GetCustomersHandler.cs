using DinaryPOS.Application.Abstractions.Persistence;

namespace DinaryPOS.Application.Features.Customers.GetCustomers;

public sealed record CustomerFilter(string? SearchText = null);

public sealed record CustomerListItemDto(
    Guid Id,
    string Name,
    string? Phone,
    string? Email,
    string? Notes,
    int SalesCount);

public sealed class GetCustomersHandler
{
    private readonly ICustomerRepository _repository;

    public GetCustomersHandler(ICustomerRepository repository)
    {
        _repository = repository;
    }

    public Task<IReadOnlyList<CustomerListItemDto>> HandleAsync(
        CustomerFilter? filter = null,
        CancellationToken cancellationToken = default)
        => _repository.GetListAsync(filter ?? new CustomerFilter(), cancellationToken);
}
