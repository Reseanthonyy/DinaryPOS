using DinaryPOS.Domain.Settings;

namespace DinaryPOS.Application.Abstractions.Persistence;

public interface IBusinessProfileRepository
{
    Task<BusinessProfile?> GetAsync(CancellationToken cancellationToken = default);

    Task UpsertAsync(BusinessProfile profile, CancellationToken cancellationToken = default);
}
