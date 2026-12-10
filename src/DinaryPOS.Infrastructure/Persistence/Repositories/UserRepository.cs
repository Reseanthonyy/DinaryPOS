using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Features.Users;
using DinaryPOS.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace DinaryPOS.Infrastructure.Persistence.Repositories;

internal sealed class UserRepository : IUserRepository
{
    private readonly IDbContextFactory<DinaryPosDbContext> _dbContextFactory;

    public UserRepository(IDbContextFactory<DinaryPosDbContext> dbContextFactory)
    {
        _dbContextFactory = dbContextFactory;
    }

    public async Task<bool> AnyUsersAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await db.Users.AsNoTracking().AnyAsync(cancellationToken);
    }

    public async Task<User?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id, cancellationToken);
    }

    public async Task<User?> GetByUsernameAsync(
        string normalizedUsername,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await db.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.NormalizedUsername == normalizedUsername, cancellationToken);
    }

    public async Task<IReadOnlyList<UserSummaryDto>> GetUsersAsync(
        string? searchText = null,
        bool? isActiveFilter = null,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var query = db.Users.AsNoTracking();
        if (isActiveFilter.HasValue)
        {
            var isActive = isActiveFilter.Value;
            query = query.Where(u => u.IsActive == isActive);
        }

        var rows = await query
            .OrderByDescending(u => u.IsActive)
            .ThenBy(u => u.FullName)
            .Select(u => new UserSummaryDto(
                u.Id,
                u.FullName,
                u.Username,
                u.Email,
                u.Role,
                u.IsActive,
                u.LastLoginAtUtc,
                u.CreatedAtUtc))
            .ToListAsync(cancellationToken);

        if (!string.IsNullOrWhiteSpace(searchText))
        {
            var term = SearchTextHelper.Normalize(searchText);
            rows = rows
                .Where(u =>
                    SearchTextHelper.Matches(u.FullName, term) ||
                    SearchTextHelper.Matches(u.Username, term) ||
                    SearchTextHelper.Matches(u.Email, term))
                .ToList();
        }

        return rows;
    }

    public async Task<IReadOnlyList<UserLookupDto>> GetUserFilterOptionsAsync(
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        return await db.Users
            .AsNoTracking()
            .OrderByDescending(u => u.IsActive)
            .ThenBy(u => u.FullName)
            .Select(u => new UserLookupDto(u.Id, u.FullName, u.Username, u.IsActive))
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> UsernameExistsAsync(
        string normalizedUsername,
        Guid? excludeUserId = null,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var query = db.Users
            .AsNoTracking()
            .Where(u => u.NormalizedUsername == normalizedUsername);

        if (excludeUserId.HasValue)
        {
            var excluded = excludeUserId.Value;
            query = query.Where(u => u.Id != excluded);
        }

        return await query.AnyAsync(cancellationToken);
    }

    public async Task<int> CountActiveAdministratorsAsync(
        Guid? excludeUserId = null,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var query = db.Users
            .AsNoTracking()
            .Where(u => u.IsActive && u.Role == UserRole.Administrator);

        if (excludeUserId.HasValue)
        {
            var excluded = excludeUserId.Value;
            query = query.Where(u => u.Id != excluded);
        }

        return await query.CountAsync(cancellationToken);
    }

    public async Task AddAsync(User user, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        db.Users.Add(user);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(User user, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        db.Users.Update(user);
        await db.SaveChangesAsync(cancellationToken);
    }
}
