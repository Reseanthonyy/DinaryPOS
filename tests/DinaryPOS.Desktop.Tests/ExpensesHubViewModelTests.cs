using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Application.Features.Expenses.DeleteExpense;
using DinaryPOS.Application.Features.Expenses.DeleteExpenseCategory;
using DinaryPOS.Application.Features.Expenses.GetExpenseCategories;
using DinaryPOS.Application.Features.Expenses.GetExpenses;
using DinaryPOS.Application.Features.Expenses.SaveExpense;
using DinaryPOS.Application.Features.Expenses.SaveExpenseCategory;
using DinaryPOS.Desktop.Features.Expenses;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Expenses;
using Xunit;

namespace DinaryPOS.Desktop.Tests;

public sealed class ExpensesHubViewModelTests
{
    private static readonly DateTimeOffset FixedUtcNow = new(2026, 12, 8, 18, 0, 0, TimeSpan.Zero);

    private sealed class FixedTimeProvider : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => FixedUtcNow;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private sealed class FakeExpenseRepository : IExpenseRepository
    {
        public List<ExpenseCategory> Categories { get; } = [];
        public List<Expense> Expenses { get; } = [];

        public Task<IReadOnlyList<ExpenseCategoryDto>> GetCategoriesAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<ExpenseCategoryDto>>(Categories
                .Select(c => new ExpenseCategoryDto(c.Id, c.Name, c.IsSystem, Expenses.Count(e => e.ExpenseCategoryId == c.Id)))
                .ToList());

        public Task<Result<Guid>> SaveCategoryAsync(SaveExpenseCategoryRequest request, DateTimeOffset utcNow, CancellationToken cancellationToken = default)
        {
            if (request.Id.HasValue)
            {
                var cat = Categories.First(c => c.Id == request.Id.Value);
                cat.Rename(request.Name, utcNow);
                return Task.FromResult(Result.Success(cat.Id));
            }

            var created = ExpenseCategory.Create(request.Name, utcNow);
            if (created.IsFailure)
            {
                return Task.FromResult(Result.Failure<Guid>(created.Error));
            }

            Categories.Add(created.Value);
            return Task.FromResult(Result.Success(created.Value.Id));
        }

        public Task<Result> DeleteCategoryAsync(Guid categoryId, CancellationToken cancellationToken = default)
        {
            Categories.RemoveAll(c => c.Id == categoryId);
            return Task.FromResult(Result.Success());
        }

        public Task<ExpensesQueryResult> GetExpensesAsync(
            ExpensesFilter filter,
            PageRequest? pageRequest = null,
            CancellationToken cancellationToken = default)
        {
            var rows = Expenses
                .Where(e => (!filter.FromDate.HasValue || e.ExpenseDate >= filter.FromDate.Value) &&
                            (!filter.ToDate.HasValue || e.ExpenseDate <= filter.ToDate.Value) &&
                            (!filter.CategoryId.HasValue || e.ExpenseCategoryId == filter.CategoryId.Value))
                .OrderByDescending(e => e.ExpenseDate)
                .ThenByDescending(e => e.CreatedAtUtc)
                .Select(e => new ExpenseDto(
                    e.Id,
                    e.Concept,
                    e.ExpenseCategoryId,
                    Categories.FirstOrDefault(c => c.Id == e.ExpenseCategoryId)?.Name ?? "Sin categoría",
                    e.Amount,
                    e.ExpenseDate,
                    e.Notes,
                    e.UserNameSnapshot))
                .ToList();

            if (!string.IsNullOrWhiteSpace(filter.SearchText))
            {
                var term = filter.SearchText.Trim();
                rows = rows.Where(r =>
                    r.Concept.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    r.CategoryName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    (r.UserName?.Contains(term, StringComparison.OrdinalIgnoreCase) == true) ||
                    (r.Notes?.Contains(term, StringComparison.OrdinalIgnoreCase) == true))
                    .ToList();
            }

            var totalCount = rows.Count;
            var totalAmount = Math.Round(rows.Sum(r => r.Amount), 2, MidpointRounding.AwayFromZero);
            var pageSize = pageRequest?.NormalizedPageSize;
            var requestedPage = pageRequest?.NormalizedPageNumber ?? 1;
            var totalPages = pageSize is > 0 && totalCount > 0
                ? (int)Math.Ceiling(totalCount / (double)pageSize.Value)
                : 1;
            var clampedPage = Math.Clamp(requestedPage, 1, totalPages);

            var pagedRows = pageSize is > 0
                ? rows.Skip((clampedPage - 1) * pageSize.Value).Take(pageSize.Value).ToList()
                : rows;

            return Task.FromResult(new ExpensesQueryResult(pagedRows, totalCount, totalAmount, clampedPage, pageSize));
        }

        public Task<Result<Guid>> SaveExpenseAsync(SaveExpenseRequest request, DateTimeOffset utcNow, CancellationToken cancellationToken = default)
        {
            if (request.Id.HasValue)
            {
                var existing = Expenses.First(e => e.Id == request.Id.Value);
                var upd = existing.Update(request.Concept, request.CategoryId, request.Amount, request.ExpenseDate, request.Notes, utcNow);
                return Task.FromResult(upd.IsFailure ? Result.Failure<Guid>(upd.Error) : Result.Success(existing.Id));
            }

            var res = Expense.Create(request.Concept, request.CategoryId, request.Amount, request.ExpenseDate, request.Notes, utcNow);
            if (res.IsFailure)
            {
                return Task.FromResult(Result.Failure<Guid>(res.Error));
            }

            Expenses.Add(res.Value);
            return Task.FromResult(Result.Success(res.Value.Id));
        }

        public Task<Result> DeleteExpenseAsync(Guid expenseId, CancellationToken cancellationToken = default)
        {
            Expenses.RemoveAll(e => e.Id == expenseId);
            return Task.FromResult(Result.Success());
        }
    }

    private static (ExpensesHubViewModel Hub, ExpenseHistoryViewModel History, FakeExpenseRepository Repo, FakeToastService Toast) CreateHarness()
    {
        var repo = new FakeExpenseRepository();
        var tp = new FixedTimeProvider();
        var toast = new FakeToastService();

        var history = new ExpenseHistoryViewModel(
            new GetExpensesHandler(repo),
            new GetExpenseCategoriesHandler(repo),
            new SaveExpenseHandler(repo, tp),
            new DeleteExpenseHandler(repo),
            tp,
            toast);

        var categories = new ExpenseCategoriesViewModel(
            new GetExpenseCategoriesHandler(repo),
            new SaveExpenseCategoryHandler(repo, tp),
            new DeleteExpenseCategoryHandler(repo),
            toast);

        var hub = new ExpensesHubViewModel(history, categories);
        return (hub, history, repo, toast);
    }

    [Fact]
    public async Task CreateEditAndDeleteExpense_ShouldUpdateHistoryAndTotals()
    {
        var (hub, history, repo, toast) = CreateHarness();
        repo.Categories.Add(ExpenseCategory.Create("Servicios", FixedUtcNow, true).Value);

        await history.LoadAllAsync();
        Assert.True(hub.IsHistoryTab);
        Assert.Empty(history.Expenses);

        // Create expense
        history.OpenNewExpenseCommand.Execute(null);
        history.EditorConcept = "Internet";
        history.EditorAmountText = "350.00";
        await history.SaveExpenseCommand.ExecuteAsync(null);

        Assert.False(history.IsEditorOpen);
        Assert.Single(history.Expenses);
        Assert.Equal("$350.00", history.TotalAmountText);
        Assert.Equal("Gasto registrado.", toast.Message);

        // Edit expense
        var row = Assert.Single(history.Expenses);
        row.EditCommand.Execute(null);
        history.EditorAmountText = "400.00";
        await history.SaveExpenseCommand.ExecuteAsync(null);
        Assert.Equal("$400.00", history.TotalAmountText);
        Assert.Equal("Gasto actualizado.", toast.Message);

        // Delete with confirmation
        row = Assert.Single(history.Expenses);
        row.RequestDeleteCommand.Execute(null);
        Assert.True(history.IsDeleteConfirmOpen);
        await history.ConfirmDeleteCommand.ExecuteAsync(null);

        Assert.Empty(repo.Expenses);
        Assert.Empty(history.Expenses);
        Assert.Equal("$0.00", history.TotalAmountText);
    }

    [Fact]
    public async Task RepeatExpense_ShouldPrefillTodayDateAndCloneRecordOnSave()
    {
        var (_, history, repo, _) = CreateHarness();
        repo.Expenses.Add(Expense.Create("Bolsas", null, 95m, new DateOnly(2026, 12, 1), "Nota", FixedUtcNow).Value);

        await history.LoadAllAsync();
        var row = Assert.Single(history.Expenses);

        row.RepeatCommand.Execute(null);
        Assert.True(history.IsEditorOpen);
        Assert.Equal("Repetir gasto", history.EditorTitle);
        Assert.Equal(FixedUtcNow.Date, history.EditorDate?.Date);

        await history.SaveExpenseCommand.ExecuteAsync(null);

        Assert.Equal(2, repo.Expenses.Count);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("-50")]
    [InlineData("0")]
    public async Task SaveExpense_WithInvalidAmounts_ShouldShowErrorAndKeepModalOpen(string badAmount)
    {
        var (_, history, repo, _) = CreateHarness();
        await history.LoadAllAsync();

        history.OpenNewExpenseCommand.Execute(null);
        history.EditorConcept = "Flete";
        history.EditorAmountText = badAmount;

        await history.SaveExpenseCommand.ExecuteAsync(null);

        Assert.True(history.IsEditorOpen);
        Assert.True(history.HasEditorError);
        Assert.Empty(repo.Expenses);
    }

    [Fact]
    public async Task SameDayDuplicateExpenses_ShouldBothPersist()
    {
        var (_, history, repo, _) = CreateHarness();
        await history.LoadAllAsync();

        // Two identical expenses on the same day should both persist
        for (var i = 0; i < 2; i++)
        {
            history.OpenNewExpenseCommand.Execute(null);
            history.EditorConcept = "Bolsas";
            history.EditorAmountText = "45.00";
            await history.SaveExpenseCommand.ExecuteAsync(null);
        }

        Assert.Equal(2, repo.Expenses.Count);
        Assert.Equal("$90.00", history.TotalAmountText);
    }

    [Fact]
    public async Task HistoryPaginationAndCategoryAccentInsensitiveSearch_ShouldWorkCorrectly()
    {
        var (hub, history, repo, _) = CreateHarness();
        repo.Categories.Add(ExpenseCategory.Create("Telefonía e Internet", FixedUtcNow, false).Value);
        repo.Categories.Add(ExpenseCategory.Create("Renta", FixedUtcNow, true).Value);

        // Add 30 expenses in Dec 2026 ($10 each -> total $300 across all pages)
        for (var i = 1; i <= 30; i++)
        {
            var day = Math.Min(28, i);
            repo.Expenses.Add(Expense.Create($"Gasto {i:00}", null, 10m, new DateOnly(2026, 12, day), null, FixedUtcNow).Value);
        }

        await history.LoadAllAsync();

        Assert.Equal(30, history.ExpensesCount);
        Assert.Equal("$300.00", history.TotalAmountText);
        Assert.Equal(25, history.Expenses.Count);
        Assert.Equal(30, history.Pagination.TotalCount);
        Assert.Equal(2, history.Pagination.TotalPages);
        Assert.Equal(1, history.Pagination.CurrentPage);

        history.Pagination.NextPageCommand.Execute(null);
        await Task.Delay(50);
        Assert.Equal(2, history.Pagination.CurrentPage);
        Assert.Equal(5, history.Expenses.Count);
        Assert.Equal(30, history.ExpensesCount);
        Assert.Equal("$300.00", history.TotalAmountText);

        // Categories tab accent-insensitive filter
        hub.SelectTabCommand.Execute("categories");
        Assert.True(hub.IsCategoriesTab);
        var categoriesVm = (ExpenseCategoriesViewModel)hub.ActiveTabViewModel;
        await categoriesVm.LoadAsync();
        Assert.Equal(2, categoriesVm.Categories.Count);

        categoriesVm.SearchText = "telefonia";
        var matchedCat = Assert.Single(categoriesVm.Categories);
        Assert.Equal("Telefonía e Internet", matchedCat.Name);

        // Year date preset ("Este año") includes expenses from Jan..Dec of current year
        repo.Expenses.Add(Expense.Create("Anualidad enero", null, 50m, new DateOnly(2026, 1, 15), null, FixedUtcNow).Value);
        hub.SelectTabCommand.Execute("history");
        history.SetDatePresetCommand.Execute("year");
        await Task.Delay(50);
        Assert.True(history.IsYearSelected);
        Assert.Equal(31, history.ExpensesCount);
        Assert.Equal("$350.00", history.TotalAmountText);
    }
}
