using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Inventory;

namespace DinaryPOS.Application.Features.SalesGroups.SaveSalesGroup;

public sealed record SaveSalesGroupRequest(
    string Name,
    string? ColorHex,
    int DisplayOrder);

public sealed class SaveSalesGroupHandler
{
    private readonly ISalesGroupRepository _repository;
    private readonly TimeProvider _timeProvider;

    public SaveSalesGroupHandler(ISalesGroupRepository repository, TimeProvider timeProvider)
    {
        _repository = repository;
        _timeProvider = timeProvider;
    }

    public async Task<Result<Guid>> CreateAsync(
        SaveSalesGroupRequest request,
        CancellationToken cancellationToken = default)
    {
        var cleanName = request.Name?.Trim() ?? string.Empty;
        if (await _repository.NameExistsAsync(cleanName, null, cancellationToken))
        {
            return Result.Failure<Guid>(
                DomainError.Conflict("SalesGroup.DuplicateName", "Ya existe un grupo de venta con ese nombre."));
        }

        var createResult = SalesGroup.Create(
            cleanName,
            request.ColorHex,
            request.DisplayOrder,
            isSystem: false,
            _timeProvider.GetUtcNow());

        if (createResult.IsFailure)
        {
            return Result.Failure<Guid>(createResult.Error);
        }

        await _repository.AddAsync(createResult.Value, cancellationToken);
        return Result.Success(createResult.Value.Id);
    }

    public async Task<Result> UpdateAsync(
        Guid id,
        SaveSalesGroupRequest request,
        CancellationToken cancellationToken = default)
    {
        var existing = await _repository.GetByIdAsync(id, cancellationToken);
        if (existing is null)
        {
            return Result.Failure(
                DomainError.NotFound("SalesGroup.NotFound", "El grupo de venta no existe."));
        }

        var cleanName = request.Name?.Trim() ?? string.Empty;
        if (await _repository.NameExistsAsync(cleanName, id, cancellationToken))
        {
            return Result.Failure(
                DomainError.Conflict("SalesGroup.DuplicateName", "Ya existe otro grupo de venta con ese nombre."));
        }

        var renameResult = existing.Rename(cleanName, request.ColorHex, request.DisplayOrder, _timeProvider.GetUtcNow());
        if (renameResult.IsFailure)
        {
            return renameResult;
        }

        await _repository.UpdateAsync(existing, cancellationToken);
        return Result.Success();
    }
}
