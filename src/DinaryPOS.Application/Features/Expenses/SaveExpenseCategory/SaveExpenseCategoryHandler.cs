using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Domain.Common;

namespace DinaryPOS.Application.Features.Expenses.SaveExpenseCategory;

public sealed record SaveExpenseCategoryRequest(
    Guid? Id,
    string Name);

public sealed class SaveExpenseCategoryHandler
{
    private readonly IExpenseRepository _repository;
    private readonly TimeProvider _timeProvider;

    public SaveExpenseCategoryHandler(
        IExpenseRepository repository,
        TimeProvider timeProvider)
    {
        _repository = repository;
        _timeProvider = timeProvider;
    }

    public Task<Result<Guid>> HandleAsync(
        SaveExpenseCategoryRequest request,
        CancellationToken cancellationToken = default)
        => _repository.SaveCategoryAsync(request, _timeProvider.GetUtcNow(), cancellationToken);
}
