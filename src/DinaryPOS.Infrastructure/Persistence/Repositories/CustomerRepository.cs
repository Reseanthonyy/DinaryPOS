using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Features.Customers.GetCustomers;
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

    public Task<IReadOnlyList<CustomerListItemDto>> GetListAsync(
        CustomerFilter filter,
        CancellationToken cancellationToken = default)
        => Task.Run<IReadOnlyList<CustomerListItemDto>>(async () =>
        {
            await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

            var list = await db.Customers
                .AsNoTracking()
                .Where(c => c.IsActive)
                .OrderBy(c => EF.Functions.Collate(c.Name, "NOCASE"))
                .Select(c => new CustomerListItemDto(
                    c.Id,
                    c.Name,
                    c.Phone,
                    c.Email,
                    c.Notes,
                    db.Sales.Count(s => s.CustomerId == c.Id && s.Status == SaleStatus.Completed)))
                .ToListAsync(cancellationToken);

            if (!string.IsNullOrWhiteSpace(filter.SearchText))
            {
                var term = SearchTextHelper.Normalize(filter.SearchText);
                list = list.Where(c =>
                    SearchTextHelper.Matches(c.Name, term) ||
                    SearchTextHelper.Matches(c.Phone, term) ||
                    SearchTextHelper.Matches(c.Email, term) ||
                    SearchTextHelper.Matches(c.Notes, term))
                    .ToList();
            }

            return list;
        }, cancellationToken);

    public async Task<Customer?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await db.Customers
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
    }

    public async Task<bool> NameExistsAsync(
        string name,
        Guid? excludeCustomerId = null,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        var normalized = SearchTextHelper.Normalize(name);
        var query = db.Customers.AsNoTracking().Where(c => c.IsActive);
        if (excludeCustomerId.HasValue)
        {
            query = query.Where(c => c.Id != excludeCustomerId.Value);
        }

        var names = await query.Select(c => c.Name).ToListAsync(cancellationToken);
        return names.Any(n => SearchTextHelper.Normalize(n) == normalized);
    }

    public async Task AddAsync(Customer customer, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        db.Customers.Add(customer);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(Customer customer, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        var existing = await db.Customers.FirstOrDefaultAsync(c => c.Id == customer.Id, cancellationToken);
        if (existing is null)
        {
            return;
        }

        db.Entry(existing).CurrentValues.SetValues(customer);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task SoftDeleteAsync(Guid id, DateTimeOffset utcNow, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await db.Customers
            .Where(c => c.Id == id && c.IsActive)
            .ExecuteUpdateAsync(s => s
                .SetProperty(c => c.IsActive, false)
                .SetProperty(c => c.UpdatedAtUtc, utcNow), cancellationToken);
    }
}
