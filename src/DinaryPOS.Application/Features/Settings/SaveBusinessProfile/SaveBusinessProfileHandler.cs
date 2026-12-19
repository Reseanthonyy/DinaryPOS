using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Abstractions.Security;
using DinaryPOS.Application.Abstractions.Storage;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Settings;
using DinaryPOS.Domain.Users;

namespace DinaryPOS.Application.Features.Settings.SaveBusinessProfile;

public sealed class SaveBusinessProfileHandler
{
    private readonly IBusinessProfileRepository _repository;
    private readonly IBusinessLogoStorage _logoStorage;
    private readonly TimeProvider _timeProvider;
    private readonly ICurrentUserService? _currentUserService;

    public SaveBusinessProfileHandler(
        IBusinessProfileRepository repository,
        IBusinessLogoStorage logoStorage,
        TimeProvider? timeProvider = null,
        ICurrentUserService? currentUserService = null)
    {
        _repository = repository;
        _logoStorage = logoStorage;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _currentUserService = currentUserService;
    }

    public async Task<Result<BusinessProfileDto>> HandleAsync(
        SaveBusinessProfileRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (_currentUserService?.CurrentUser is { } currentUser &&
            currentUser.Role != UserRole.Administrator)
        {
            return Result.Failure<BusinessProfileDto>(DomainError.Validation(
                "BusinessProfile.Forbidden",
                "Solo un Administrador puede modificar los datos del negocio y tickets."));
        }

        var utcNow = _timeProvider.GetUtcNow();
        var profile = await _repository.GetAsync(cancellationToken)
            ?? BusinessProfile.CreateDefault(utcNow);

        var previousLogoPath = profile.LogoRelativePath;
        var targetLogoPath = previousLogoPath;
        string? newlySavedLogoPath = null;

        if (!string.IsNullOrWhiteSpace(request.NewLogoSourceFilePath))
        {
            try
            {
                newlySavedLogoPath = await _logoStorage.SaveLogoAsync(
                    request.NewLogoSourceFilePath,
                    cancellationToken);
                targetLogoPath = newlySavedLogoPath;
            }
            catch (Exception ex) when (ex is FileNotFoundException or IOException or UnauthorizedAccessException or NotSupportedException)
            {
                return Result.Failure<BusinessProfileDto>(DomainError.Validation(
                    "BusinessProfile.LogoSaveFailed",
                    "No se pudo guardar la imagen del logotipo seleccionada."));
            }
        }
        else if (request.RemoveLogo)
        {
            targetLogoPath = null;
        }

        var updateResult = profile.Update(
            businessName: request.BusinessName,
            taxId: request.TaxId,
            address: request.Address,
            phone: request.Phone,
            ticketHeader: request.TicketHeader,
            ticketFooter: request.TicketFooter,
            logoRelativePath: targetLogoPath,
            utcNow: utcNow);

        if (updateResult.IsFailure)
        {
            if (newlySavedLogoPath is not null)
            {
                _logoStorage.DeleteLogo(newlySavedLogoPath);
            }

            return Result.Failure<BusinessProfileDto>(updateResult.Error);
        }

        await _repository.UpsertAsync(profile, cancellationToken);

        if (previousLogoPath is not null &&
            !string.Equals(previousLogoPath, targetLogoPath, StringComparison.Ordinal))
        {
            _logoStorage.DeleteLogo(previousLogoPath);
        }

        return Result.Success(new BusinessProfileDto(
            BusinessName: profile.BusinessName,
            TaxId: profile.TaxId,
            Address: profile.Address,
            Phone: profile.Phone,
            TicketHeader: profile.TicketHeader,
            TicketFooter: profile.TicketFooter,
            LogoRelativePath: profile.LogoRelativePath,
            LogoAbsolutePath: _logoStorage.ResolveAbsolutePath(profile.LogoRelativePath)));
    }
}
