using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Abstractions.Security;
using DinaryPOS.Application.Abstractions.Storage;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Users;

namespace DinaryPOS.Application.Features.Users;

public sealed class SetupInitialAdminHandler
{
    private readonly IUserRepository _userRepository;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IUserPreferencesStorage _preferencesStorage;
    private readonly ICurrentUserService _currentUserService;
    private readonly TimeProvider _timeProvider;

    public SetupInitialAdminHandler(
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
        SetupInitialAdminRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (await _userRepository.AnyUsersAsync(cancellationToken))
        {
            return Result.Failure<AuthenticatedUser>(
                DomainError.Conflict("User.AlreadyInitialized", "Ya existe una cuenta configurada en el sistema."));
        }

        var passwordCheck = User.ValidatePlainPassword(request.Password);
        if (passwordCheck.IsFailure)
        {
            return Result.Failure<AuthenticatedUser>(passwordCheck.Error);
        }

        var utcNow = _timeProvider.GetUtcNow();
        var passwordHash = _passwordHasher.Hash(passwordCheck.Value);

        var createResult = User.Create(
            request.FullName,
            request.Username,
            passwordHash,
            UserRole.Administrator,
            request.Email,
            utcNow);

        if (createResult.IsFailure)
        {
            return Result.Failure<AuthenticatedUser>(createResult.Error);
        }

        var user = createResult.Value;
        user.RecordLogin(utcNow);
        await _userRepository.AddAsync(user, cancellationToken);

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
