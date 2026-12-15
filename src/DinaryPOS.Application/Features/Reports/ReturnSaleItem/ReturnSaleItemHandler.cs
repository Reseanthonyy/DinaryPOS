using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Abstractions.Security;
using DinaryPOS.Domain.Common;

namespace DinaryPOS.Application.Features.Reports.ReturnSaleItem;

public sealed class ReturnSaleItemHandler
{
    private readonly ISalesReportRepository _repository;
    private readonly TimeProvider _timeProvider;
    private readonly ICurrentUserService? _currentUserService;

    public ReturnSaleItemHandler(
        ISalesReportRepository repository,
        TimeProvider timeProvider,
        ICurrentUserService? currentUserService = null)
    {
        _repository = repository;
        _timeProvider = timeProvider;
        _currentUserService = currentUserService;
    }

    public Task<Result<bool>> HandleAsync(
        Guid saleId,
        Guid saleItemId,
        decimal? quantityToReturn = null,
        Guid? userId = null,
        string? userNameSnapshot = null,
        CancellationToken cancellationToken = default)
    {
        var effectiveUserId = userId ?? _currentUserService?.CurrentUser?.Id;
        var effectiveUserName = userNameSnapshot ?? _currentUserService?.CurrentUser?.FullName;
        return _repository.ReturnSaleItemAsync(
            saleId,
            saleItemId,
            quantityToReturn,
            _timeProvider.GetUtcNow(),
            effectiveUserId,
            effectiveUserName,
            cancellationToken);
    }
}
