using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Inventory;

namespace DinaryPOS.Application.Features.Categories.SaveCategory;

public sealed record SaveCategoryRequest(
    string Name,
    string? Description);

public sealed class SaveCategoryHandler
{
    private readonly ICategoryRepository _repository;
    private readonly TimeProvider _timeProvider;

    public SaveCategoryHandler(
        ICategoryRepository repository,
        TimeProvider timeProvider)
    {
        _repository = repository;
        _timeProvider = timeProvider;
    }

    public async Task<Result<Guid>> CreateAsync(
        SaveCategoryRequest request,
        CancellationToken cancellationToken = default)
    {
        var cleanName = request.Name?.Trim() ?? string.Empty;
        if (await _repository.NameExistsAsync(cleanName, null, cancellationToken))
        {
            return Result.Failure<Guid>(
                DomainError.Conflict("Category.Duplicate", $"La categoría '{cleanName}' ya existe."));
        }

        var created = Category.Create(cleanName, request.Description, _timeProvider.GetUtcNow());
        if (created.IsFailure)
        {
            return Result.Failure<Guid>(created.Error);
        }

        await _repository.AddAsync(created.Value, cancellationToken);
        return Result.Success(created.Value.Id);
    }

    public async Task<Result> UpdateAsync(
        Guid id,
        SaveCategoryRequest request,
        CancellationToken cancellationToken = default)
    {
        var category = await _repository.GetByIdAsync(id, cancellationToken);
        if (category is null)
        {
            return Result.Failure(
                DomainError.NotFound("Category.NotFound", "No se encontró la categoría seleccionada."));
        }

        var cleanName = request.Name?.Trim() ?? string.Empty;
        if (await _repository.NameExistsAsync(cleanName, id, cancellationToken))
        {
            return Result.Failure(
                DomainError.Conflict("Category.Duplicate", $"Ya existe otra categoría llamada '{cleanName}'."));
        }

        var updated = category.Update(cleanName, request.Description, _timeProvider.GetUtcNow());
        if (updated.IsFailure)
        {
            return updated;
        }

        await _repository.UpdateAsync(category, cancellationToken);
        return Result.Success();
    }
}
