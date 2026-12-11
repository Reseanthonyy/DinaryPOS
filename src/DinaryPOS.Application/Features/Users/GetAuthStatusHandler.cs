using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Abstractions.Security;
using DinaryPOS.Application.Abstractions.Storage;

namespace DinaryPOS.Application.Features.Users;

public sealed class GetAuthStatusHandler
{
    private readonly IUserRepository _userRepository;
    private readonly IUserPreferencesStorage _preferencesStorage;
    private readonly ICurrentUserService _currentUserService;

    public GetAuthStatusHandler(
        IUserRepository userRepository,
        IUserPreferencesStorage preferencesStorage,
        ICurrentUserService currentUserService)
    {
        _userRepository = userRepository;
        _preferencesStorage = preferencesStorage;
        _currentUserService = currentUserService;
    }

    public async Task<AuthStatusDto> HandleAsync(CancellationToken cancellationToken = default)
    {
        _currentUserService.SetCurrentUser(null);

        if (!await _userRepository.AnyUsersAsync(cancellationToken))
        {
            return new AuthStatusDto(AuthStartupState.NeedsInitialSetup);
        }

        var preferences = _preferencesStorage.Load();
        var rememberedUsername = string.IsNullOrWhiteSpace(preferences.RememberedUsername)
            ? null
            : preferences.RememberedUsername.Trim();

        return new AuthStatusDto(AuthStartupState.NeedsLogin, rememberedUsername);
    }
}
