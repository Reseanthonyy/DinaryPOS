using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Abstractions.Security;
using DinaryPOS.Domain.Common;

namespace DinaryPOS.Application.Features.Expenses.ConfirmRecurringPayment;

public sealed record ConfirmRecurringPaymentRequest(
    Guid RecurringExpenseId,
    decimal Amount,
    DateOnly ExpenseDate,
    string? Notes,
    Guid? UserId = null,
    string? UserNameSnapshot = null);

public sealed class ConfirmRecurringPaymentHandler
{
    private readonly IExpenseRepository _repository;
    private readonly TimeProvider _timeProvider;
    private readonly ICurrentUserService? _currentUserService;

    public ConfirmRecurringPaymentHandler(
        IExpenseRepository repository,
        TimeProvider timeProvider,
        ICurrentUserService? currentUserService = null)
    {
        _repository = repository;
        _timeProvider = timeProvider;
        _currentUserService = currentUserService;
    }

    public Task<Result<Guid>> HandleAsync(
        ConfirmRecurringPaymentRequest request,
        CancellationToken cancellationToken = default)
    {
        var effectiveRequest = request;
        if (effectiveRequest.UserId is null && _currentUserService?.CurrentUser is { } currentUser)
        {
            effectiveRequest = effectiveRequest with
            {
                UserId = currentUser.Id,
                UserNameSnapshot = currentUser.FullName,
            };
        }

        return _repository.ConfirmRecurringPaymentAsync(effectiveRequest, _timeProvider.GetUtcNow(), cancellationToken);
    }
}
