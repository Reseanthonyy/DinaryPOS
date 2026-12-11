using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Abstractions.Security;
using DinaryPOS.Application.Abstractions.Storage;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Users;

namespace DinaryPOS.Application.Features.Users;

public sealed class LoginHandler
{
    private readonly IUserRepository _userRepository;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IUserPreferencesStorage _preferencesStorage;
    private readonly ICurrentUserService _currentUserService;
    private readonly TimeProvider _timeProvider;

    public LoginHandler(
        IUserRepository userRepository,
        IPasswordHasher passwordHasher,
        IUserPreferencesStorage preferencesStorage,
        ICurrentUserService currentUserService,
        TimeProvider timeProvider)
    {
        _userRepository = userRepository;
        _passwordHasher = passwordHasher;
        _preferencesStorage = preferencesStorage;
        _currentUserService = currentUserService;
        _timeProvider = timeProvider;
    }

    public async Task<Result<AuthenticatedUser>> HandleAsync(
        LoginRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var normalizedUsername = User.NormalizeUsername(request.Username);
        if (string.IsNullOrWhiteSpace(normalizedUsername) || string.IsNullOrEmpty(request.Password))
        {
            return Result.Failure<AuthenticatedUser>(
                DomainError.Validation("Auth.MissingCredentials", "Ingresa tu usuario y contraseña."));
        }

        var user = await _userRepository.GetByUsernameAsync(normalizedUsername, cancellationToken);
        if (user is null || !_passwordHasher.Verify(request.Password, user.PasswordHash))
        {
            return Result.Failure<AuthenticatedUser>(
                DomainError.Validation("Auth.InvalidCredentials", "Usuario o contraseña incorrectos."));
        }

        if (!user.IsActive)
        {
            return Result.Failure<AuthenticatedUser>(
                DomainError.Conflict("Auth.InactiveUser", "Esta cuenta está desactivada. Contacta al administrador."));
        }

        user.RecordLogin(_timeProvider.GetUtcNow());
        await _userRepository.UpdateAsync(user, cancellationToken);

        var authenticated = new AuthenticatedUser(user.Id, user.FullName, user.Username, user.Role);
        _currentUserService.SetCurrentUser(authenticated);

        var preferences = _preferencesStorage.Load();
        _preferencesStorage.Save(preferences with
        {
            RememberedUsername = request.RememberUsername ? user.Username : null,
        });

        return Result.Success(authenticated);
    }
}
