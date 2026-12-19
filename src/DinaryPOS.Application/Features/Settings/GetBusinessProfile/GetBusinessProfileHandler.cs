using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Abstractions.Storage;
using DinaryPOS.Domain.Settings;

namespace DinaryPOS.Application.Features.Settings.GetBusinessProfile;

public sealed class GetBusinessProfileHandler
{
    private readonly IBusinessProfileRepository _repository;
    private readonly IBusinessLogoStorage _logoStorage;
    private readonly TimeProvider _timeProvider;

    public GetBusinessProfileHandler(
        IBusinessProfileRepository repository,
        IBusinessLogoStorage logoStorage,
        TimeProvider? timeProvider = null)
    {
        _repository = repository;
        _logoStorage = logoStorage;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public async Task<BusinessProfileDto> HandleAsync(CancellationToken cancellationToken = default)
    {
        var profile = await _repository.GetAsync(cancellationToken)
            ?? BusinessProfile.CreateDefault(_timeProvider.GetUtcNow());

        return new BusinessProfileDto(
            BusinessName: profile.BusinessName,
            TaxId: profile.TaxId,
            Address: profile.Address,
            Phone: profile.Phone,
            TicketHeader: profile.TicketHeader,
            TicketFooter: profile.TicketFooter,
            LogoRelativePath: profile.LogoRelativePath,
            LogoAbsolutePath: _logoStorage.ResolveAbsolutePath(profile.LogoRelativePath));
    }
}
