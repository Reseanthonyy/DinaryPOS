using DinaryPOS.Application.Abstractions.Security;
using DinaryPOS.Application.Abstractions.Storage;

namespace DinaryPOS.Application.Features.Users;

public sealed class LogoutHandler
{
    private readonly ICurrentUserService _currentUserService;
    private readonly IUserPreferencesStorage _preferencesStorage;

    public LogoutHandler(
        ICurrentUserService currentUserService,
        IUserPreferencesStorage preferencesStorage)
    {
        _currentUserService = currentUserService;
        _preferencesStorage = preferencesStorage;
    }

    public void Handle()
    {
        _currentUserService.SetCurrentUser(null);

        var preferences = _preferencesStorage.Load();
        _preferencesStorage.Save(preferences with { RememberedUserId = null });
    }
}
