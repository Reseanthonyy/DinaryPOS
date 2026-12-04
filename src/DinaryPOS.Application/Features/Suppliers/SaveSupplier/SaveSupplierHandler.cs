using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Inventory;

namespace DinaryPOS.Application.Features.Suppliers.SaveSupplier;

public sealed record SaveSupplierRequest(
    string Name,
    string? ContactName,
    string? Phone,
    string? Email,
    string? Notes);

public sealed class SaveSupplierHandler
{
    private readonly ISupplierRepository _repository;
    private readonly TimeProvider _timeProvider;

    public SaveSupplierHandler(
        ISupplierRepository repository,
        TimeProvider timeProvider)
    {
        _repository = repository;
        _timeProvider = timeProvider;
    }

    public async Task<Result<Guid>> CreateAsync(
        SaveSupplierRequest request,
        CancellationToken cancellationToken = default)
    {
        var cleanName = request.Name?.Trim() ?? string.Empty;
        if (await _repository.NameExistsAsync(cleanName, null, cancellationToken))
        {
            return Result.Failure<Guid>(
                DomainError.Conflict("Supplier.Duplicate", $"El proveedor '{cleanName}' ya existe."));
        }

        var created = Supplier.Create(
            cleanName,
            request.ContactName,
            request.Phone,
            request.Email,
            request.Notes,
            _timeProvider.GetUtcNow());

        if (created.IsFailure)
        {
            return Result.Failure<Guid>(created.Error);
        }

        await _repository.AddAsync(created.Value, cancellationToken);
        return Result.Success(created.Value.Id);
    }

    public async Task<Result> UpdateAsync(
        Guid id,
        SaveSupplierRequest request,
        CancellationToken cancellationToken = default)
    {
        var supplier = await _repository.GetByIdAsync(id, cancellationToken);
        if (supplier is null)
        {
            return Result.Failure(
                DomainError.NotFound("Supplier.NotFound", "No se encontró el proveedor seleccionado."));
        }

        var cleanName = request.Name?.Trim() ?? string.Empty;
        if (await _repository.NameExistsAsync(cleanName, id, cancellationToken))
        {
            return Result.Failure(
                DomainError.Conflict("Supplier.Duplicate", $"Ya existe otro proveedor llamado '{cleanName}'."));
        }

        var updated = supplier.Update(
            cleanName,
            request.ContactName,
            request.Phone,
            request.Email,
            request.Notes,
            _timeProvider.GetUtcNow());

        if (updated.IsFailure)
        {
            return updated;
        }

        await _repository.UpdateAsync(supplier, cancellationToken);
        return Result.Success();
    }
}
