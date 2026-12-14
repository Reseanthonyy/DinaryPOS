using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Features.SalesGroups.GetSalesGroups;
using DinaryPOS.Domain.Inventory;
using Microsoft.EntityFrameworkCore;

namespace DinaryPOS.Infrastructure.Persistence.Repositories;

internal sealed class SalesGroupRepository : ISalesGroupRepository
{
    private readonly IDbContextFactory<DinaryPosDbContext> _dbContextFactory;

    public SalesGroupRepository(IDbContextFactory<DinaryPosDbContext> dbContextFactory)
    {
        _dbContextFactory = dbContextFactory;
    }

    public Task<IReadOnlyList<SalesGroupListItemDto>> GetListAsync(
        SalesGroupFilter filter,
        CancellationToken cancellationToken = default)
        => Task.Run<IReadOnlyList<SalesGroupListItemDto>>(async () =>
        {
            await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

            var list = await db.SalesGroups
                .AsNoTracking()
                .OrderBy(g => g.DisplayOrder)
                .ThenBy(g => EF.Functions.Collate(g.Name, "NOCASE"))
                .Select(g => new SalesGroupListItemDto(
                    g.Id,
                    g.Name,
                    g.ColorHex,
                    g.DisplayOrder,
                    g.IsSystem,
                    db.SalesGroupProducts.Count(l => l.SalesGroupId == g.Id && l.Product!.IsActive)))
                .ToListAsync(cancellationToken);

            if (!string.IsNullOrWhiteSpace(filter.SearchText))
            {
                var term = SearchTextHelper.Normalize(filter.SearchText);
                list = list.Where(g => SearchTextHelper.Matches(g.Name, term)).ToList();
            }

            return list;
        }, cancellationToken);

    public async Task<SalesGroup?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await db.SalesGroups
            .AsNoTracking()
            .FirstOrDefaultAsync(g => g.Id == id, cancellationToken);
    }

    public async Task<bool> NameExistsAsync(
        string name,
        Guid? excludeSalesGroupId = null,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        var normalized = SearchTextHelper.Normalize(name);
        var query = db.SalesGroups.AsNoTracking();
        if (excludeSalesGroupId.HasValue)
        {
            query = query.Where(g => g.Id != excludeSalesGroupId.Value);
        }

        var names = await query.Select(g => g.Name).ToListAsync(cancellationToken);
        return names.Any(n => SearchTextHelper.Normalize(n) == normalized);
    }

    public Task<int> GetNextDisplayOrderAsync(CancellationToken cancellationToken = default)
        => Task.Run(async () =>
        {
            await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
            var max = await db.SalesGroups
                .AsNoTracking()
                .Select(g => (int?)g.DisplayOrder)
                .MaxAsync(cancellationToken);
            return (max ?? -1) + 1;
        }, cancellationToken);

    public async Task AddAsync(SalesGroup salesGroup, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        db.SalesGroups.Add(salesGroup);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(SalesGroup salesGroup, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        var existing = await db.SalesGroups.FirstOrDefaultAsync(g => g.Id == salesGroup.Id, cancellationToken);
        if (existing is null)
        {
            return;
        }

        db.Entry(existing).CurrentValues.SetValues(salesGroup);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        await db.SalesGroupProducts
            .Where(l => l.SalesGroupId == id)
            .ExecuteDeleteAsync(cancellationToken);

        await db.SalesGroups
            .Where(g => g.Id == id)
            .ExecuteDeleteAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
    }
}
