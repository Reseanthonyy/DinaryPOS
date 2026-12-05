using System.Globalization;
using System.Text;
using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Features.Suppliers.GetSuppliers;
using DinaryPOS.Domain.Inventory;
using Microsoft.EntityFrameworkCore;

namespace DinaryPOS.Infrastructure.Persistence.Repositories;

internal sealed class SupplierRepository : ISupplierRepository
{
    private readonly IDbContextFactory<DinaryPosDbContext> _dbContextFactory;

    public SupplierRepository(IDbContextFactory<DinaryPosDbContext> dbContextFactory)
    {
        _dbContextFactory = dbContextFactory;
    }

    public async Task<IReadOnlyList<SupplierListItemDto>> GetListAsync(
        SupplierFilter filter,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var list = await db.Suppliers
            .AsNoTracking()
            .OrderBy(s => s.Name)
            .Select(s => new SupplierListItemDto(
                s.Id,
                s.Name,
                s.ContactName,
                s.Phone,
                s.Email,
                s.Notes,
                db.Products.Count(p => p.SupplierId == s.Id && p.IsActive)))
            .ToListAsync(cancellationToken);

        if (!string.IsNullOrWhiteSpace(filter.SearchText))
        {
            var term = NormalizeSearch(filter.SearchText);
            list = list.Where(s =>
                Matches(s.Name, term) ||
                Matches(s.ContactName, term) ||
                Matches(s.Phone, term) ||
                Matches(s.Email, term) ||
                Matches(s.Notes, term))
                .ToList();
        }

        return list;
    }

    public async Task<Supplier?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await db.Suppliers
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == id, cancellationToken);
    }

    public async Task<bool> NameExistsAsync(
        string name,
        Guid? excludeSupplierId = null,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        var normalized = NormalizeSearch(name);
        var query = db.Suppliers.AsNoTracking();
        if (excludeSupplierId.HasValue)
        {
            query = query.Where(s => s.Id != excludeSupplierId.Value);
        }

        var names = await query.Select(s => s.Name).ToListAsync(cancellationToken);
        return names.Any(n => NormalizeSearch(n) == normalized);
    }

    public async Task AddAsync(Supplier supplier, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        db.Suppliers.Add(supplier);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(Supplier supplier, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        var existing = await db.Suppliers.FirstOrDefaultAsync(s => s.Id == supplier.Id, cancellationToken);
        if (existing is null)
        {
            return;
        }

        db.Entry(existing).CurrentValues.SetValues(supplier);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        await db.Products
            .Where(p => p.SupplierId == id)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.SupplierId, (Guid?)null), cancellationToken);

        await db.Suppliers
            .Where(s => s.Id == id)
            .ExecuteDeleteAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
    }

    private static bool Matches(string? value, string normalizedTerm)
        => !string.IsNullOrWhiteSpace(value) &&
           NormalizeSearch(value).Contains(normalizedTerm, StringComparison.Ordinal);

    private static string NormalizeSearch(string text)
    {
        var decomposed = text.Trim().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
            {
                sb.Append(char.ToLowerInvariant(ch));
            }
        }

        return sb.ToString();
    }
}
