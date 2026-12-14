using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Features.Sales.PosCustomers;
using DinaryPOS.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace DinaryPOS.Infrastructure.Persistence.Repositories;

internal sealed class CustomerRepository : ICustomerRepository
{
    private readonly IDbContextFactory<DinaryPosDbContext> _dbContextFactory;

    public CustomerRepository(IDbContextFactory<DinaryPosDbContext> dbContextFactory)
    {
        _dbContextFactory = dbContextFactory;
    }

    public Task<IReadOnlyList<CustomerLookupDto>> SearchActiveAsync(
        string? searchText = null,
        int limit = 50,
        CancellationToken cancellationToken = default)
    {
        if (limit <= 0)
        {
            return Task.FromResult<IReadOnlyList<CustomerLookupDto>>([]);
        }

        return Task.Run<IReadOnlyList<CustomerLookupDto>>(async () =>
        {
            await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

            var trimmed = searchText?.Trim();
            if (string.IsNullOrWhiteSpace(trimmed))
            {
                return await db.Customers
                    .AsNoTracking()
                    .Where(c => c.IsActive)
                    .OrderBy(c => EF.Functions.Collate(c.Name, "NOCASE"))
                    .Take(limit)
                    .Select(c => new CustomerLookupDto(c.Id, c.Name, c.Phone, c.Email))
                    .ToListAsync(cancellationToken);
            }

            var escaped = trimmed
                .Replace("\\", "\\\\", StringComparison.Ordinal)
                .Replace("%", "\\%", StringComparison.Ordinal)
                .Replace("_", "\\_", StringComparison.Ordinal);
            var pattern = $"%{escaped}%";

            var results = await db.Customers
                .AsNoTracking()
                .Where(c => c.IsActive &&
                    (EF.Functions.Like(c.Name, pattern, "\\") ||
                     (c.Phone != null && EF.Functions.Like(c.Phone, pattern, "\\")) ||
                     (c.Email != null && EF.Functions.Like(c.Email, pattern, "\\"))))
                .OrderBy(c => EF.Functions.Collate(c.Name, "NOCASE"))
                .Take(limit)
                .Select(c => new CustomerLookupDto(c.Id, c.Name, c.Phone, c.Email))
                .ToListAsync(cancellationToken);

            if (results.Count >= limit)
            {
                return results;
            }

            var normalizedTerm = SearchTextHelper.Normalize(trimmed);
            var alreadyFoundIds = results.Select(r => r.Id).ToHashSet();
            var remaining = limit - results.Count;

            var candidates = await db.Customers
                .AsNoTracking()
                .Where(c => c.IsActive && !alreadyFoundIds.Contains(c.Id))
                .OrderBy(c => EF.Functions.Collate(c.Name, "NOCASE"))
                .Select(c => new CustomerLookupDto(c.Id, c.Name, c.Phone, c.Email))
                .ToListAsync(cancellationToken);

            var extra = candidates
                .Where(c =>
                    SearchTextHelper.Matches(c.Name, normalizedTerm) ||
                    SearchTextHelper.Matches(c.Phone, normalizedTerm) ||
                    SearchTextHelper.Matches(c.Email, normalizedTerm))
                .Take(remaining);

            results.AddRange(extra);
            return results;
        }, cancellationToken);
    }

    public async Task<Customer?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await db.Customers
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
    }

    public async Task<bool> NameExistsAsync(string name, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        var normalized = SearchTextHelper.Normalize(name);
        var names = await db.Customers.AsNoTracking().Select(c => c.Name).ToListAsync(cancellationToken);
        return names.Any(n => SearchTextHelper.Normalize(n) == normalized);
    }

    public async Task AddAsync(Customer customer, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        db.Customers.Add(customer);
        await db.SaveChangesAsync(cancellationToken);
    }
}
