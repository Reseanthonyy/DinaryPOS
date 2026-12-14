using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Features.Categories.GetCategories;
using DinaryPOS.Domain.Inventory;
using Microsoft.EntityFrameworkCore;

namespace DinaryPOS.Infrastructure.Persistence.Repositories;

internal sealed class CategoryRepository : ICategoryRepository
{
    private readonly IDbContextFactory<DinaryPosDbContext> _dbContextFactory;

    public CategoryRepository(IDbContextFactory<DinaryPosDbContext> dbContextFactory)
    {
        _dbContextFactory = dbContextFactory;
    }

    public Task<IReadOnlyList<CategoryListItemDto>> GetListAsync(
        CategoryFilter filter,
        CancellationToken cancellationToken = default)
        => Task.Run<IReadOnlyList<CategoryListItemDto>>(async () =>
        {
            await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

            var list = await db.Categories
                .AsNoTracking()
                .OrderBy(c => EF.Functions.Collate(c.Name, "NOCASE"))
                .Select(c => new CategoryListItemDto(
                    c.Id,
                    c.Name,
                    c.Description,
                    db.Products.Count(p => p.CategoryId == c.Id && p.IsActive)))
                .ToListAsync(cancellationToken);

            if (!string.IsNullOrWhiteSpace(filter.SearchText))
            {
                var term = SearchTextHelper.Normalize(filter.SearchText);
                list = list.Where(c =>
                    SearchTextHelper.Matches(c.Name, term) ||
                    SearchTextHelper.Matches(c.Description, term))
                    .ToList();
            }

            return list;
        }, cancellationToken);

    public async Task<Category?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await db.Categories
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
    }

    public async Task<bool> NameExistsAsync(
        string name,
        Guid? excludeCategoryId = null,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        var normalized = SearchTextHelper.Normalize(name);
        var query = db.Categories.AsNoTracking();
        if (excludeCategoryId.HasValue)
        {
            query = query.Where(c => c.Id != excludeCategoryId.Value);
        }

        var names = await query.Select(c => c.Name).ToListAsync(cancellationToken);
        return names.Any(n => SearchTextHelper.Normalize(n) == normalized);
    }

    public async Task AddAsync(Category category, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        db.Categories.Add(category);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(Category category, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        var existing = await db.Categories.FirstOrDefaultAsync(c => c.Id == category.Id, cancellationToken);
        if (existing is null)
        {
            return;
        }

        db.Entry(existing).CurrentValues.SetValues(category);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        await db.Products
            .Where(p => p.CategoryId == id)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.CategoryId, (Guid?)null), cancellationToken);

        await db.Categories
            .Where(c => c.Id == id)
            .ExecuteDeleteAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
    }
}
