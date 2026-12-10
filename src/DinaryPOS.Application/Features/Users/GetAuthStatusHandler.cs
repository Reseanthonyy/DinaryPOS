using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Abstractions.Security;
using DinaryPOS.Application.Abstractions.Storage;

namespace DinaryPOS.Application.Features.Users;

public sealed class GetAuthStatusHandler
{
    private readonly IUserRepository _userRepository;
    private readonly IUserPreferencesStorage _preferencesStorage;
    private readonly ICurrentUserService _currentUserService;
    private readonly TimeProvider _timeProvider;

    public GetAuthStatusHandler(
        IUserRepository userRepository,
        IUserPreferencesStorage preferencesStorage,
        ICurrentUserService currentUserService,
        TimeProvider timeProvider)
    {
        _userRepository = userRepository;
        _preferencesStorage = preferencesStorage;
        _currentUserService = currentUserService;
        _timeProvider = timeProvider;
    }

    public async Task<AuthStatusDto> HandleAsync(CancellationToken cancellationToken = default)
    {
        if (!await _userRepository.AnyUsersAsync(cancellationToken))
        {
            _currentUserService.SetCurrentUser(null);
            return new AuthStatusDto(AuthStartupState.NeedsInitialSetup);
        }

        var preferences = _preferencesStorage.Load();
        if (preferences.RememberedUserId is { } rememberedId)
        {
            var user = await _userRepository.GetByIdAsync(rememberedId, cancellationToken);
            if (user is not null && user.IsActive)
            {
                user.RecordLogin(_timeProvider.GetUtcNow());
                await _userRepository.UpdateAsync(user, cancellationToken);

                var authenticated = new AuthenticatedUser(user.Id, user.FullName, user.Username, user.Role);
                _currentUserService.SetCurrentUser(authenticated);
                return new AuthStatusDto(AuthStartupState.Authenticated, authenticated);
            }

            _preferencesStorage.Save(preferences with { RememberedUserId = null });
        }

        _currentUserService.SetCurrentUser(null);
        return new AuthStatusDto(AuthStartupState.NeedsLogin);
    }
}
