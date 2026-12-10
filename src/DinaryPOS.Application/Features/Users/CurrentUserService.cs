using DinaryPOS.Application.Abstractions.Security;
using DinaryPOS.Domain.Users;

namespace DinaryPOS.Application.Features.Users;

public sealed class CurrentUserService : ICurrentUserService
{
    private readonly Lock _sync = new();
    private AuthenticatedUser? _currentUser;

    public AuthenticatedUser? CurrentUser
    {
        get
        {
            lock (_sync)
            {
                return _currentUser;
            }
        }
    }

    public bool IsAuthenticated => CurrentUser is not null;

    public bool IsAdministrator => CurrentUser?.Role == UserRole.Administrator;

    public event EventHandler? CurrentUserChanged;

    public void SetCurrentUser(AuthenticatedUser? user)
    {
        lock (_sync)
        {
            if (Equals(_currentUser, user))
            {
                return;
            }

            _currentUser = user;
        }

        CurrentUserChanged?.Invoke(this, EventArgs.Empty);
    }
}
