using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Features.Inventory.GetInventoryLookups;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Inventory;

namespace DinaryPOS.Application.Features.Inventory.QuickCreateLookup;

public sealed class QuickCreateLookupHandler
{
    private readonly ICategoryRepository _categoryRepository;
    private readonly ISupplierRepository _supplierRepository;
    private readonly ISalesGroupRepository _salesGroupRepository;
    private readonly TimeProvider _timeProvider;

    public QuickCreateLookupHandler(
        ICategoryRepository categoryRepository,
        ISupplierRepository supplierRepository,
        ISalesGroupRepository salesGroupRepository,
        TimeProvider timeProvider)
    {
        _categoryRepository = categoryRepository;
        _supplierRepository = supplierRepository;
        _salesGroupRepository = salesGroupRepository;
        _timeProvider = timeProvider;
    }

    public async Task<Result<LookupItemDto>> CreateCategoryAsync(
        string name,
        CancellationToken cancellationToken = default)
    {
        var cleanName = name?.Trim() ?? string.Empty;
        if (await _categoryRepository.NameExistsAsync(cleanName, null, cancellationToken))
        {
            return Result.Failure<LookupItemDto>(
                DomainError.Conflict("Category.Duplicate", $"La categoría '{cleanName}' ya existe."));
        }

        var created = Category.Create(cleanName, null, _timeProvider.GetUtcNow());
        if (created.IsFailure)
        {
            return Result.Failure<LookupItemDto>(created.Error);
        }

        await _categoryRepository.AddAsync(created.Value, cancellationToken);
        return Result.Success(new LookupItemDto(created.Value.Id, created.Value.Name));
    }

    public async Task<Result<LookupItemDto>> CreateSupplierAsync(
        string name,
        CancellationToken cancellationToken = default)
    {
        var cleanName = name?.Trim() ?? string.Empty;
        if (await _supplierRepository.NameExistsAsync(cleanName, null, cancellationToken))
        {
            return Result.Failure<LookupItemDto>(
                DomainError.Conflict("Supplier.Duplicate", $"El proveedor '{cleanName}' ya existe."));
        }

        var created = Supplier.Create(cleanName, null, null, null, null, _timeProvider.GetUtcNow());
        if (created.IsFailure)
        {
            return Result.Failure<LookupItemDto>(created.Error);
        }

        await _supplierRepository.AddAsync(created.Value, cancellationToken);
        return Result.Success(new LookupItemDto(created.Value.Id, created.Value.Name));
    }

    public async Task<Result<SalesGroupLookupDto>> CreateSalesGroupAsync(
        string name,
        string? colorHex = null,
        CancellationToken cancellationToken = default)
    {
        var cleanName = name?.Trim() ?? string.Empty;
        if (await _salesGroupRepository.NameExistsAsync(cleanName, null, cancellationToken))
        {
            return Result.Failure<SalesGroupLookupDto>(
                DomainError.Conflict("SalesGroup.Duplicate", $"El grupo de venta '{cleanName}' ya existe."));
        }

        var order = await _salesGroupRepository.GetNextDisplayOrderAsync(cancellationToken);
        var created = SalesGroup.Create(cleanName, colorHex, order, isSystem: false, _timeProvider.GetUtcNow());
        if (created.IsFailure)
        {
            return Result.Failure<SalesGroupLookupDto>(created.Error);
        }

        await _salesGroupRepository.AddAsync(created.Value, cancellationToken);
        return Result.Success(new SalesGroupLookupDto(
            created.Value.Id,
            created.Value.Name,
            created.Value.ColorHex,
            created.Value.IsSystem));
    }
}
