using DinaryPOS.Application.Features.Categories.GetCategories;
using DinaryPOS.Domain.Inventory;

namespace DinaryPOS.Application.Abstractions.Persistence;

public interface ICategoryRepository
{
    Task<IReadOnlyList<CategoryListItemDto>> GetListAsync(
        CategoryFilter filter,
        CancellationToken cancellationToken = default);

    Task<Category?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<bool> NameExistsAsync(
        string name,
        Guid? excludeCategoryId = null,
        CancellationToken cancellationToken = default);

    Task AddAsync(Category category, CancellationToken cancellationToken = default);

    Task UpdateAsync(Category category, CancellationToken cancellationToken = default);

    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}
