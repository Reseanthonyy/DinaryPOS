using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Abstractions.Security;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Expenses;

namespace DinaryPOS.Application.Features.Expenses.Recurring;

public sealed record RecurringExpenseDto(
    Guid Id,
    string Concept,
    Guid? CategoryId,
    string CategoryName,
    bool IsFixedAmount,
    decimal? DefaultAmount,
    RecurrencePeriod Period,
    DateOnly NextDueDate,
    bool AutoRegister,
    bool IsActive,
    string? Notes,
    DateOnly? LastProcessedDueDate);

public sealed record SaveRecurringExpenseRequest(
    Guid? Id,
    string Concept,
    Guid? CategoryId,
    bool IsFixedAmount,
    decimal? DefaultAmount,
    RecurrencePeriod Period,
    DateOnly NextDueDate,
    bool AutoRegister,
    string? Notes);

public sealed record DueRecurringExpenseDto(
    Guid Id,
    string Concept,
    Guid? CategoryId,
    string CategoryName,
    bool IsFixedAmount,
    decimal? DefaultAmount,
    RecurrencePeriod Period,
    DateOnly DueDate,
    bool IsOverdue,
    string? Notes);

public sealed record RecurringProcessSummaryDto(
    int AutoRegisteredCount,
    decimal AutoRegisteredTotal,
    IReadOnlyList<DueRecurringExpenseDto> PendingReminders);

public sealed record ConfirmRecurringPaymentRequest(
    Guid RecurringExpenseId,
    decimal Amount,
    DateOnly ExpenseDate,
    string? Notes,
    Guid? UserId = null,
    string? UserNameSnapshot = null);

public sealed class GetRecurringExpensesHandler
{
    private readonly IExpenseRepository _repository;

    public GetRecurringExpensesHandler(IExpenseRepository repository)
    {
        _repository = repository;
    }

    public Task<IReadOnlyList<RecurringExpenseDto>> HandleAsync(CancellationToken cancellationToken = default)
        => _repository.GetRecurringExpensesAsync(cancellationToken);
}

public sealed class SaveRecurringExpenseHandler
{
    private readonly IExpenseRepository _repository;
    private readonly TimeProvider _timeProvider;

    public SaveRecurringExpenseHandler(
        IExpenseRepository repository,
        TimeProvider timeProvider)
    {
        _repository = repository;
        _timeProvider = timeProvider;
    }

    public Task<Result<Guid>> HandleAsync(
        SaveRecurringExpenseRequest request,
        DateOnly? localToday = null,
        CancellationToken cancellationToken = default)
    {
        var today = localToday ?? DateOnly.FromDateTime(_timeProvider.GetLocalNow().DateTime);
        return _repository.SaveRecurringExpenseAsync(request, today, _timeProvider.GetUtcNow(), cancellationToken);
    }
}

public sealed class DeleteRecurringExpenseHandler
{
    private readonly IExpenseRepository _repository;

    public DeleteRecurringExpenseHandler(IExpenseRepository repository)
    {
        _repository = repository;
    }

    public Task<Result> HandleAsync(Guid id, CancellationToken cancellationToken = default)
        => _repository.DeleteRecurringExpenseAsync(id, cancellationToken);
}

public sealed class ToggleRecurringExpenseHandler
{
    private readonly IExpenseRepository _repository;
    private readonly TimeProvider _timeProvider;

    public ToggleRecurringExpenseHandler(
        IExpenseRepository repository,
        TimeProvider timeProvider)
    {
        _repository = repository;
        _timeProvider = timeProvider;
    }

    public Task<Result> HandleAsync(
        Guid id,
        bool isActive,
        DateOnly? localToday = null,
        CancellationToken cancellationToken = default)
    {
        var today = localToday ?? DateOnly.FromDateTime(_timeProvider.GetLocalNow().DateTime);
        return _repository.SetRecurringActiveAsync(id, isActive, today, _timeProvider.GetUtcNow(), cancellationToken);
    }
}

public sealed class ProcessDueRecurringExpensesHandler
{
    private readonly IExpenseRepository _repository;
    private readonly TimeProvider _timeProvider;

    public ProcessDueRecurringExpensesHandler(
        IExpenseRepository repository,
        TimeProvider timeProvider)
    {
        _repository = repository;
        _timeProvider = timeProvider;
    }

    public Task<RecurringProcessSummaryDto> HandleAsync(
        DateOnly? localToday = null,
        CancellationToken cancellationToken = default)
    {
        var utcNow = _timeProvider.GetUtcNow();
        var today = localToday ?? DateOnly.FromDateTime(_timeProvider.GetLocalNow().DateTime);
        return _repository.ProcessDueRecurringExpensesAsync(today, utcNow, cancellationToken);
    }
}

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
