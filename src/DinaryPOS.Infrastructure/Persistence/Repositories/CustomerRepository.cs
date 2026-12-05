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

    public async Task<IReadOnlyList<CustomerLookupDto>> SearchActiveAsync(
        string? searchText = null,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var list = await db.Customers
            .AsNoTracking()
            .Where(c => c.IsActive)
            .OrderBy(c => c.Name)
            .Select(c => new CustomerLookupDto(c.Id, c.Name, c.Phone, c.Email))
            .ToListAsync(cancellationToken);

        if (!string.IsNullOrWhiteSpace(searchText))
        {
            var term = SearchTextHelper.Normalize(searchText);
            list = list.Where(c =>
                SearchTextHelper.Matches(c.Name, term) ||
                SearchTextHelper.Matches(c.Phone, term) ||
                SearchTextHelper.Matches(c.Email, term))
                .ToList();
        }

        return list;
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
