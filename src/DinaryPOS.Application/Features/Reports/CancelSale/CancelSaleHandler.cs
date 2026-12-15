using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Abstractions.Security;
using DinaryPOS.Domain.Common;

namespace DinaryPOS.Application.Features.Reports.CancelSale;

public sealed class CancelSaleHandler
{
    private readonly ISalesReportRepository _repository;
    private readonly TimeProvider _timeProvider;
    private readonly ICurrentUserService? _currentUserService;

    public CancelSaleHandler(
        ISalesReportRepository repository,
        TimeProvider timeProvider,
        ICurrentUserService? currentUserService = null)
    {
        _repository = repository;
        _timeProvider = timeProvider;
        _currentUserService = currentUserService;
    }

    public Task<Result> CancelTicketAsync(
        Guid saleId,
        Guid? userId = null,
        string? userNameSnapshot = null,
        CancellationToken cancellationToken = default)
    {
        var effectiveUserId = userId ?? _currentUserService?.CurrentUser?.Id;
        var effectiveUserName = userNameSnapshot ?? _currentUserService?.CurrentUser?.FullName;
        return _repository.CancelSaleAsync(saleId, _timeProvider.GetUtcNow(), effectiveUserId, effectiveUserName, cancellationToken);
    }
}
