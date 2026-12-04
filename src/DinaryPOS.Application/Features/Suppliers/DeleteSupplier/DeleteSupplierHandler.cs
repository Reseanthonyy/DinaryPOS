using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Domain.Common;

namespace DinaryPOS.Application.Features.Suppliers.DeleteSupplier;

public sealed class DeleteSupplierHandler
{
    private readonly ISupplierRepository _repository;

    public DeleteSupplierHandler(ISupplierRepository repository)
    {
        _repository = repository;
    }

    public async Task<Result> HandleAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var supplier = await _repository.GetByIdAsync(id, cancellationToken);
        if (supplier is null)
        {
            return Result.Failure(
                DomainError.NotFound("Supplier.NotFound", "No se encontró el proveedor seleccionado."));
        }

        await _repository.DeleteAsync(id, cancellationToken);
        return Result.Success();
    }
}
