using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Abstractions.Security;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Expenses;

namespace DinaryPOS.Application.Features.Expenses.SaveExpense;

public sealed record SaveExpenseRequest(
    Guid? Id,
    string Concept,
    Guid? CategoryId,
    decimal Amount,
    DateOnly ExpenseDate,
    ExpenseFrequency Frequency,
    string? Notes,
    Guid? UserId = null,
    string? UserNameSnapshot = null);

public sealed class SaveExpenseHandler
{
    private readonly IExpenseRepository _repository;
    private readonly TimeProvider _timeProvider;
    private readonly ICurrentUserService? _currentUserService;

    public SaveExpenseHandler(
        IExpenseRepository repository,
        TimeProvider timeProvider,
        ICurrentUserService? currentUserService = null)
    {
        _repository = repository;
        _timeProvider = timeProvider;
        _currentUserService = currentUserService;
    }

    public Task<Result<Guid>> HandleAsync(
        SaveExpenseRequest request,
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

        return _repository.SaveExpenseAsync(effectiveRequest, _timeProvider.GetUtcNow(), cancellationToken);
    }
}
