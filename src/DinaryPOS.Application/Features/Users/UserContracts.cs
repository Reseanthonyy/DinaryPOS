using DinaryPOS.Application.Abstractions.Security;
using DinaryPOS.Domain.Users;

namespace DinaryPOS.Application.Features.Users;

public sealed record UserSummaryDto(
    Guid Id,
    string FullName,
    string Username,
    string? Email,
    UserRole Role,
    bool IsActive,
    DateTimeOffset? LastLoginAtUtc,
    DateTimeOffset CreatedAtUtc);

public sealed record UserLookupDto(
    Guid Id,
    string FullName,
    string Username,
    bool IsActive);

public enum AuthStartupState
{
    NeedsInitialSetup = 0,
    NeedsLogin = 1,
    Authenticated = 2,
}

public sealed record AuthStatusDto(
    AuthStartupState State,
    AuthenticatedUser? User = null);

public sealed record SetupInitialAdminRequest(
    string FullName,
    string Username,
    string? Email,
    string Password,
    bool RememberSession = true);

public sealed record LoginRequest(
    string Username,
    string Password,
    bool RememberSession);

public sealed record SaveUserRequest(
    Guid? Id,
    string FullName,
    string Username,
    string? Email,
    UserRole Role,
    string? Password);
