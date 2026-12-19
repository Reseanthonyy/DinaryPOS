using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Abstractions.Security;
using DinaryPOS.Domain.Common;

namespace DinaryPOS.Application.Features.Quotations.SaveQuotation;

public sealed class SaveQuotationHandler
{
    private readonly IQuotationRepository _repository;
    private readonly TimeProvider _timeProvider;
    private readonly ICurrentUserService? _currentUserService;

    public SaveQuotationHandler(
        IQuotationRepository repository,
        TimeProvider? timeProvider = null,
        ICurrentUserService? currentUserService = null)
    {
        _repository = repository;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _currentUserService = currentUserService;
    }

    public Task<Result<SavedQuotationDto>> HandleAsync(
        SaveQuotationRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.Items is null || request.Items.Count == 0)
        {
            return Task.FromResult(Result.Failure<SavedQuotationDto>(
                DomainError.Validation("Quotation.EmptyItems", "Agrega al menos un producto para guardar la cotización.")));
        }

        var userId = request.UserId ?? _currentUserService?.CurrentUser?.Id;
        var userName = request.UserNameSnapshot ?? _currentUserService?.CurrentUser?.FullName;

        return _repository.SaveQuotationAsync(
            new SaveQuotationCommand(
                Items: request.Items,
                QuotationId: request.QuotationId,
                CustomerId: request.CustomerId,
                Notes: request.Notes,
                UserId: userId,
                UserNameSnapshot: userName),
            _timeProvider.GetUtcNow(),
            cancellationToken);
    }
}
