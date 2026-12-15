using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Sales;

namespace DinaryPOS.Application.Features.Sales.PosCustomers;

public sealed record CustomerLookupDto(
    Guid Id,
    string Name,
    string? Phone,
    string? Email)
{
    public string SecondaryText => string.Join(
        " · ",
        new[] { Phone, Email }.Where(s => !string.IsNullOrWhiteSpace(s)));

    public bool HasSecondaryText => !string.IsNullOrWhiteSpace(SecondaryText);
}

public sealed record QuickCreateCustomerRequest(
    string Name,
    string? Phone,
    string? Email);

public sealed class PosCustomersHandler
{
    private readonly ICustomerRepository _repository;
    private readonly TimeProvider _timeProvider;

    public PosCustomersHandler(
        ICustomerRepository repository,
        TimeProvider timeProvider)
    {
        _repository = repository;
        _timeProvider = timeProvider;
    }

    public Task<IReadOnlyList<CustomerLookupDto>> SearchAsync(
        string? searchText = null,
        int limit = 50,
        CancellationToken cancellationToken = default)
        => _repository.SearchActiveAsync(searchText, limit, cancellationToken);

    public async Task<Result<CustomerLookupDto>> CreateAsync(
        QuickCreateCustomerRequest request,
        CancellationToken cancellationToken = default)
    {
        var cleanName = request.Name?.Trim() ?? string.Empty;
        if (await _repository.NameExistsAsync(cleanName, cancellationToken: cancellationToken))
        {
            return Result.Failure<CustomerLookupDto>(
                DomainError.Conflict("Customer.Duplicate", $"Ya existe un cliente llamado '{cleanName}'."));
        }

        var created = Customer.Create(cleanName, request.Phone, request.Email, _timeProvider.GetUtcNow());
        if (created.IsFailure)
        {
            return Result.Failure<CustomerLookupDto>(created.Error);
        }

        await _repository.AddAsync(created.Value, cancellationToken);
        return Result.Success(new CustomerLookupDto(
            created.Value.Id,
            created.Value.Name,
            created.Value.Phone,
            created.Value.Email));
    }
}
