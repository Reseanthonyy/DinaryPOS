using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Domain.Common;

namespace DinaryPOS.Application.Features.SalesGroups.DeleteSalesGroup;

public sealed class DeleteSalesGroupHandler
{
    private readonly ISalesGroupRepository _repository;

    public DeleteSalesGroupHandler(ISalesGroupRepository repository)
    {
        _repository = repository;
    }

    public async Task<Result> HandleAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var existing = await _repository.GetByIdAsync(id, cancellationToken);
        if (existing is null)
        {
            return Result.Failure(
                DomainError.NotFound("SalesGroup.NotFound", "El grupo de venta no existe."));
        }

        if (existing.IsSystem)
        {
            return Result.Failure(
                DomainError.Conflict("SalesGroup.SystemProtected", "No se puede eliminar un grupo del sistema."));
        }

        await _repository.DeleteAsync(id, cancellationToken);
        return Result.Success();
    }
}
