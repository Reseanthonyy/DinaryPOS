using DinaryPOS.Application.Abstractions.Persistence;

namespace DinaryPOS.Application.Features.Users;

public sealed class GetUsersHandler
{
    private readonly IUserRepository _userRepository;

    public GetUsersHandler(IUserRepository userRepository)
    {
        _userRepository = userRepository;
    }

    public Task<IReadOnlyList<UserSummaryDto>> HandleAsync(
        string? searchText = null,
        bool? isActiveFilter = null,
        CancellationToken cancellationToken = default)
        => _userRepository.GetUsersAsync(searchText, isActiveFilter, cancellationToken);

    public Task<IReadOnlyList<UserLookupDto>> GetFilterOptionsAsync(CancellationToken cancellationToken = default)
        => _userRepository.GetUserFilterOptionsAsync(cancellationToken);
}
