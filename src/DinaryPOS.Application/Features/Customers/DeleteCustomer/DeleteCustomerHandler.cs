using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Domain.Common;

namespace DinaryPOS.Application.Features.Customers.DeleteCustomer;

public sealed class DeleteCustomerHandler
{
    private readonly ICustomerRepository _repository;
    private readonly TimeProvider _timeProvider;

    public DeleteCustomerHandler(
        ICustomerRepository repository,
        TimeProvider timeProvider)
    {
        _repository = repository;
        _timeProvider = timeProvider;
    }

    public async Task<Result> HandleAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var customer = await _repository.GetByIdAsync(id, cancellationToken);
        if (customer is null || !customer.IsActive)
        {
            return Result.Failure(
                DomainError.NotFound("Customer.NotFound", "No se encontró el cliente seleccionado."));
        }

        await _repository.SoftDeleteAsync(id, _timeProvider.GetUtcNow(), cancellationToken);
        return Result.Success();
    }
}
