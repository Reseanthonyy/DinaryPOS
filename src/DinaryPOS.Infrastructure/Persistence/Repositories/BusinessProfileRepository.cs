using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Domain.Settings;
using Microsoft.EntityFrameworkCore;

namespace DinaryPOS.Infrastructure.Persistence.Repositories;

public sealed class BusinessProfileRepository : IBusinessProfileRepository
{
    private readonly IDbContextFactory<DinaryPosDbContext> _dbContextFactory;

    public BusinessProfileRepository(IDbContextFactory<DinaryPosDbContext> dbContextFactory)
    {
        _dbContextFactory = dbContextFactory;
    }

    public async Task<BusinessProfile?> GetAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await db.BusinessProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == BusinessProfile.SingletonId, cancellationToken);
    }

    public async Task UpsertAsync(BusinessProfile profile, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);

        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        var existing = await db.BusinessProfiles
            .FirstOrDefaultAsync(p => p.Id == BusinessProfile.SingletonId, cancellationToken);

        if (existing is null)
        {
            db.BusinessProfiles.Add(profile);
        }
        else
        {
            existing.Update(
                businessName: profile.BusinessName,
                taxId: profile.TaxId,
                address: profile.Address,
                phone: profile.Phone,
                ticketHeader: profile.TicketHeader,
                ticketFooter: profile.TicketFooter,
                logoRelativePath: profile.LogoRelativePath,
                utcNow: profile.UpdatedAtUtc);
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
