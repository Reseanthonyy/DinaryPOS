using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Abstractions.Security;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Users;

namespace DinaryPOS.Application.Features.Users;

public sealed class ToggleUserActiveHandler
{
    private readonly IUserRepository _userRepository;
    private readonly ICurrentUserService _currentUserService;
    private readonly TimeProvider _timeProvider;

    public ToggleUserActiveHandler(
        IUserRepository userRepository,
        ICurrentUserService currentUserService,
        TimeProvider timeProvider)
    {
        _userRepository = userRepository;
        _currentUserService = currentUserService;
        _timeProvider = timeProvider;
    }

    public async Task<Result> HandleAsync(
        Guid userId,
        bool isActive,
        CancellationToken cancellationToken = default)
    {
        if (_currentUserService.IsAuthenticated && !_currentUserService.IsAdministrator)
        {
            return Result.Failure(
                DomainError.Conflict("User.Forbidden", "Solo un administrador puede gestionar usuarios."));
        }

        var user = await _userRepository.GetByIdAsync(userId, cancellationToken);
        if (user is null)
        {
            return Result.Failure(
                DomainError.NotFound("User.NotFound", "No se encontró el usuario seleccionado."));
        }

        if (!isActive)
        {
            if (_currentUserService.CurrentUser?.Id == user.Id)
            {
                return Result.Failure(
                    DomainError.Conflict("User.CannotDeactivateSelf", "No puedes desactivar tu propia cuenta mientras tienes sesión iniciada."));
            }

            if (user.IsActive &&
                user.Role == UserRole.Administrator &&
                await _userRepository.CountActiveAdministratorsAsync(user.Id, cancellationToken) == 0)
            {
                return Result.Failure(
                    DomainError.Conflict("User.LastActiveAdmin", "Debe existir al menos un administrador activo."));
            }
        }

        var result = user.SetActive(isActive, _timeProvider.GetUtcNow());
        if (result.IsFailure)
        {
            return result;
        }

        await _userRepository.UpdateAsync(user, cancellationToken);
        return Result.Success();
    }
}
