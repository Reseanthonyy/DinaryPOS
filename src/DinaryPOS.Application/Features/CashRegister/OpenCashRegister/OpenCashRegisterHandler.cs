using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Abstractions.Security;
using DinaryPOS.Domain.Common;

namespace DinaryPOS.Application.Features.CashRegister.OpenCashRegister;

public sealed record OpenCashRegisterRequest(
    decimal OpeningFund,
    Guid? UserId = null,
    string? UserNameSnapshot = null);

public sealed class OpenCashRegisterHandler
{
    private readonly ICashRegisterRepository _repository;
    private readonly TimeProvider _timeProvider;
    private readonly ICurrentUserService? _currentUserService;

    public OpenCashRegisterHandler(
        ICashRegisterRepository repository,
        TimeProvider timeProvider,
        ICurrentUserService? currentUserService = null)
    {
        _repository = repository;
        _timeProvider = timeProvider;
        _currentUserService = currentUserService;
    }

    public Task<Result<ActiveCashRegisterDto>> HandleAsync(
        OpenCashRegisterRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var userId = request.UserId ?? _currentUserService?.CurrentUser?.Id;
        var userName = request.UserNameSnapshot ?? _currentUserService?.CurrentUser?.FullName;

        return _repository.OpenShiftAsync(
            request.OpeningFund,
            _timeProvider.GetUtcNow(),
            userId,
            userName,
            cancellationToken);
    }
}
