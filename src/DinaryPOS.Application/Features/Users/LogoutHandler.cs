using DinaryPOS.Application.Abstractions.Security;

namespace DinaryPOS.Application.Features.Users;

public sealed class LogoutHandler
{
    private readonly ICurrentUserService _currentUserService;

    public LogoutHandler(ICurrentUserService currentUserService)
    {
        _currentUserService = currentUserService;
    }

    public void Handle()
    {
        _currentUserService.SetCurrentUser(null);
    }
}
