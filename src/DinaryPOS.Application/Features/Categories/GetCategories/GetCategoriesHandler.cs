using DinaryPOS.Application.Abstractions.Persistence;

namespace DinaryPOS.Application.Features.Categories.GetCategories;

public sealed record CategoryFilter(string? SearchText = null);

public sealed record CategoryListItemDto(
    Guid Id,
    string Name,
    string? Description,
    int ProductCount);

public sealed class GetCategoriesHandler
{
    private readonly ICategoryRepository _repository;

    public GetCategoriesHandler(ICategoryRepository repository)
    {
        _repository = repository;
    }

    public Task<IReadOnlyList<CategoryListItemDto>> HandleAsync(
        CategoryFilter filter,
        CancellationToken cancellationToken = default)
        => _repository.GetListAsync(filter, cancellationToken);
}
