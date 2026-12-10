using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Abstractions.Security;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Users;

namespace DinaryPOS.Application.Features.Users;

public sealed class SaveUserHandler
{
    private readonly IUserRepository _userRepository;
    private readonly IPasswordHasher _passwordHasher;
    private readonly ICurrentUserService _currentUserService;
    private readonly TimeProvider _timeProvider;

    public SaveUserHandler(
        IUserRepository userRepository,
        IPasswordHasher passwordHasher,
        ICurrentUserService currentUserService,
        TimeProvider timeProvider)
    {
        _userRepository = userRepository;
        _passwordHasher = passwordHasher;
        _currentUserService = currentUserService;
        _timeProvider = timeProvider;
    }

    public async Task<Result<Guid>> HandleAsync(
        SaveUserRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (_currentUserService.IsAuthenticated && !_currentUserService.IsAdministrator)
        {
            return Result.Failure<Guid>(
                DomainError.Conflict("User.Forbidden", "Solo un administrador puede gestionar usuarios."));
        }

        var usernameCheck = User.ValidateUsername(request.Username);
        if (usernameCheck.IsFailure)
        {
            return Result.Failure<Guid>(usernameCheck.Error);
        }

        var normalizedUsername = User.NormalizeUsername(usernameCheck.Value);
        var utcNow = _timeProvider.GetUtcNow();

        if (request.Id is null)
        {
            var passwordCheck = User.ValidatePlainPassword(request.Password);
            if (passwordCheck.IsFailure)
            {
                return Result.Failure<Guid>(passwordCheck.Error);
            }

            if (await _userRepository.UsernameExistsAsync(normalizedUsername, null, cancellationToken))
            {
                return Result.Failure<Guid>(
                    DomainError.Conflict("User.DuplicateUsername", $"Ya existe una cuenta con el usuario \"{usernameCheck.Value}\"."));
            }

            var passwordHash = _passwordHasher.Hash(passwordCheck.Value);
            var createResult = User.Create(
                request.FullName,
                usernameCheck.Value,
                passwordHash,
                request.Role,
                request.Email,
                utcNow);

            if (createResult.IsFailure)
            {
                return Result.Failure<Guid>(createResult.Error);
            }

            var created = createResult.Value;
            await _userRepository.AddAsync(created, cancellationToken);
            return Result.Success(created.Id);
        }

        var existing = await _userRepository.GetByIdAsync(request.Id.Value, cancellationToken);
        if (existing is null)
        {
            return Result.Failure<Guid>(
                DomainError.NotFound("User.NotFound", "No se encontró el usuario seleccionado."));
        }

        if (await _userRepository.UsernameExistsAsync(normalizedUsername, existing.Id, cancellationToken))
        {
            return Result.Failure<Guid>(
                DomainError.Conflict("User.DuplicateUsername", $"Ya existe una cuenta con el usuario \"{usernameCheck.Value}\"."));
        }

        if (existing.IsActive &&
            existing.Role == UserRole.Administrator &&
            request.Role != UserRole.Administrator &&
            await _userRepository.CountActiveAdministratorsAsync(existing.Id, cancellationToken) == 0)
        {
            return Result.Failure<Guid>(
                DomainError.Conflict("User.LastActiveAdmin", "Debe existir al menos un administrador activo."));
        }

        if (!string.IsNullOrEmpty(request.Password))
        {
            var passwordCheck = User.ValidatePlainPassword(request.Password);
            if (passwordCheck.IsFailure)
            {
                return Result.Failure<Guid>(passwordCheck.Error);
            }

            var changePasswordResult = existing.ChangePasswordHash(_passwordHasher.Hash(passwordCheck.Value), utcNow);
            if (changePasswordResult.IsFailure)
            {
                return Result.Failure<Guid>(changePasswordResult.Error);
            }
        }

        var updateResult = existing.UpdateProfile(
            request.FullName,
            usernameCheck.Value,
            request.Role,
            request.Email,
            utcNow);

        if (updateResult.IsFailure)
        {
            return Result.Failure<Guid>(updateResult.Error);
        }

        await _userRepository.UpdateAsync(existing, cancellationToken);

        if (_currentUserService.CurrentUser?.Id == existing.Id)
        {
            _currentUserService.SetCurrentUser(new AuthenticatedUser(
                existing.Id,
                existing.FullName,
                existing.Username,
                existing.Role));
        }

        return Result.Success(existing.Id);
    }
}
