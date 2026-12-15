using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Sales;

namespace DinaryPOS.Application.Features.Customers.SaveCustomer;

public sealed record SaveCustomerRequest(
    Guid? Id,
    string Name,
    string? Phone,
    string? Email,
    string? Notes);

public sealed class SaveCustomerHandler
{
    private readonly ICustomerRepository _repository;
    private readonly TimeProvider _timeProvider;

    public SaveCustomerHandler(
        ICustomerRepository repository,
        TimeProvider timeProvider)
    {
        _repository = repository;
        _timeProvider = timeProvider;
    }

    public async Task<Result<Guid>> HandleAsync(
        SaveCustomerRequest request,
        CancellationToken cancellationToken = default)
    {
        var cleanName = request.Name?.Trim() ?? string.Empty;
        if (!string.IsNullOrWhiteSpace(cleanName) &&
            await _repository.NameExistsAsync(cleanName, request.Id, cancellationToken))
        {
            return Result.Failure<Guid>(
                DomainError.Conflict("Customer.Duplicate", $"Ya existe un cliente llamado '{cleanName}'."));
        }

        var now = _timeProvider.GetUtcNow();
        if (request.Id is null)
        {
            var created = Customer.Create(cleanName, request.Phone, request.Email, now, request.Notes);
            if (created.IsFailure)
            {
                return Result.Failure<Guid>(created.Error);
            }

            await _repository.AddAsync(created.Value, cancellationToken);
            return Result.Success(created.Value.Id);
        }

        var existing = await _repository.GetByIdAsync(request.Id.Value, cancellationToken);
        if (existing is null || !existing.IsActive)
        {
            return Result.Failure<Guid>(
                DomainError.NotFound("Customer.NotFound", "No se encontró el cliente seleccionado."));
        }

        var updated = existing.Update(cleanName, request.Phone, request.Email, request.Notes, now);
        if (updated.IsFailure)
        {
            return Result.Failure<Guid>(updated.Error);
        }

        await _repository.UpdateAsync(existing, cancellationToken);
        return Result.Success(existing.Id);
    }
}
