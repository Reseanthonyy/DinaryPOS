using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Features.Inventory.GetInventoryLookups;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Inventory;

namespace DinaryPOS.Application.Features.Inventory.QuickCreateLookup;

public sealed class QuickCreateLookupHandler
{
    private readonly IInventoryRepository _repository;
    private readonly TimeProvider _timeProvider;

    public QuickCreateLookupHandler(
        IInventoryRepository repository,
        TimeProvider timeProvider)
    {
        _repository = repository;
        _timeProvider = timeProvider;
    }

    public async Task<Result<LookupItemDto>> CreateCategoryAsync(
        string name,
        CancellationToken cancellationToken = default)
    {
        var cleanName = name?.Trim() ?? string.Empty;
        if (await _repository.CategoryNameExistsAsync(cleanName, cancellationToken))
        {
            return Result.Failure<LookupItemDto>(
                DomainError.Conflict("Category.Duplicate", $"La categoría '{cleanName}' ya existe."));
        }

        var created = Category.Create(cleanName, null, _timeProvider.GetUtcNow());
        if (created.IsFailure)
        {
            return Result.Failure<LookupItemDto>(created.Error);
        }

        await _repository.AddCategoryAsync(created.Value, cancellationToken);
        return Result.Success(new LookupItemDto(created.Value.Id, created.Value.Name));
    }

    public async Task<Result<LookupItemDto>> CreateSupplierAsync(
        string name,
        CancellationToken cancellationToken = default)
    {
        var cleanName = name?.Trim() ?? string.Empty;
        if (await _repository.SupplierNameExistsAsync(cleanName, cancellationToken))
        {
            return Result.Failure<LookupItemDto>(
                DomainError.Conflict("Supplier.Duplicate", $"El proveedor '{cleanName}' ya existe."));
        }

        var created = Supplier.Create(cleanName, null, null, null, null, _timeProvider.GetUtcNow());
        if (created.IsFailure)
        {
            return Result.Failure<LookupItemDto>(created.Error);
        }

        await _repository.AddSupplierAsync(created.Value, cancellationToken);
        return Result.Success(new LookupItemDto(created.Value.Id, created.Value.Name));
    }

    public async Task<Result<SalesGroupLookupDto>> CreateSalesGroupAsync(
        string name,
        string? colorHex = null,
        CancellationToken cancellationToken = default)
    {
        var cleanName = name?.Trim() ?? string.Empty;
        if (await _repository.SalesGroupNameExistsAsync(cleanName, cancellationToken))
        {
            return Result.Failure<SalesGroupLookupDto>(
                DomainError.Conflict("SalesGroup.Duplicate", $"El grupo de venta '{cleanName}' ya existe."));
        }

        var order = await _repository.GetNextSalesGroupDisplayOrderAsync(cancellationToken);
        var created = SalesGroup.Create(cleanName, colorHex, order, isSystem: false, _timeProvider.GetUtcNow());
        if (created.IsFailure)
        {
            return Result.Failure<SalesGroupLookupDto>(created.Error);
        }

        await _repository.AddSalesGroupAsync(created.Value, cancellationToken);
        return Result.Success(new SalesGroupLookupDto(
            created.Value.Id,
            created.Value.Name,
            created.Value.ColorHex,
            created.Value.IsSystem));
    }
}
