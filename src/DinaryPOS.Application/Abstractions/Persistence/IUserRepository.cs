using DinaryPOS.Application.Features.Users;
using DinaryPOS.Domain.Users;

namespace DinaryPOS.Application.Abstractions.Persistence;

public interface IUserRepository
{
    Task<bool> AnyUsersAsync(CancellationToken cancellationToken = default);

    Task<User?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<User?> GetByUsernameAsync(string normalizedUsername, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<UserSummaryDto>> GetUsersAsync(
        string? searchText = null,
        bool? isActiveFilter = null,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<UserLookupDto>> GetUserFilterOptionsAsync(CancellationToken cancellationToken = default);

    Task<bool> UsernameExistsAsync(
        string normalizedUsername,
        Guid? excludeUserId = null,
        CancellationToken cancellationToken = default);

    Task<int> CountActiveAdministratorsAsync(
        Guid? excludeUserId = null,
        CancellationToken cancellationToken = default);

    Task AddAsync(User user, CancellationToken cancellationToken = default);

    Task UpdateAsync(User user, CancellationToken cancellationToken = default);
}
