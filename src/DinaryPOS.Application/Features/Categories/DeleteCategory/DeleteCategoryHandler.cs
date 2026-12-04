using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Domain.Common;

namespace DinaryPOS.Application.Features.Categories.DeleteCategory;

public sealed class DeleteCategoryHandler
{
    private readonly ICategoryRepository _repository;

    public DeleteCategoryHandler(ICategoryRepository repository)
    {
        _repository = repository;
    }

    public async Task<Result> HandleAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var category = await _repository.GetByIdAsync(id, cancellationToken);
        if (category is null)
        {
            return Result.Failure(
                DomainError.NotFound("Category.NotFound", "No se encontró la categoría seleccionada."));
        }

        await _repository.DeleteAsync(id, cancellationToken);
        return Result.Success();
    }
}
