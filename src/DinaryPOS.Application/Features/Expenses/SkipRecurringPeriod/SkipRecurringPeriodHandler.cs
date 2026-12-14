using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Domain.Common;

namespace DinaryPOS.Application.Features.Expenses.SkipRecurringPeriod;

public sealed class SkipRecurringPeriodHandler
{
    private readonly IExpenseRepository _repository;
    private readonly TimeProvider _timeProvider;

    public SkipRecurringPeriodHandler(
        IExpenseRepository repository,
        TimeProvider timeProvider)
    {
        _repository = repository;
        _timeProvider = timeProvider;
    }

    public Task<Result> HandleAsync(Guid recurringExpenseId, CancellationToken cancellationToken = default)
        => _repository.SkipRecurringPeriodAsync(recurringExpenseId, _timeProvider.GetUtcNow(), cancellationToken);
}
