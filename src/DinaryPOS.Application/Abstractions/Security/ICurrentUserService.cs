using DinaryPOS.Domain.Users;

namespace DinaryPOS.Application.Abstractions.Security;

public sealed record AuthenticatedUser(
    Guid Id,
    string FullName,
    string Username,
    UserRole Role);

public interface ICurrentUserService
{
    AuthenticatedUser? CurrentUser { get; }

    bool IsAuthenticated { get; }

    bool IsAdministrator { get; }

    event EventHandler? CurrentUserChanged;

    void SetCurrentUser(AuthenticatedUser? user);
}
