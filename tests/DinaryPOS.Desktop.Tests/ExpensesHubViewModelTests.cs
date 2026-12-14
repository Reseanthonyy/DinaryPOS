using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Application.Features.Expenses.ConfirmRecurringPayment;
using DinaryPOS.Application.Features.Expenses.DeleteExpense;
using DinaryPOS.Application.Features.Expenses.DeleteExpenseCategory;
using DinaryPOS.Application.Features.Expenses.DeleteRecurringExpense;
using DinaryPOS.Application.Features.Expenses.GetExpenseCategories;
using DinaryPOS.Application.Features.Expenses.GetExpenses;
using DinaryPOS.Application.Features.Expenses.GetRecurringExpenses;
using DinaryPOS.Application.Features.Expenses.ProcessDueRecurringExpenses;
using DinaryPOS.Application.Features.Expenses.SaveExpense;
using DinaryPOS.Application.Features.Expenses.SaveExpenseCategory;
using DinaryPOS.Application.Features.Expenses.SaveRecurringExpense;
using DinaryPOS.Application.Features.Expenses.SkipRecurringPeriod;
using DinaryPOS.Application.Features.Expenses.ToggleRecurringExpense;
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
        public List<RecurringExpense> RecurringRules { get; } = [];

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
                    e.Frequency,
                    e.Notes,
                    e.RecurringExpenseId,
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
            var res = Expense.Create(request.Concept, request.CategoryId, request.Amount, request.ExpenseDate, request.Frequency, request.Notes, utcNow);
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

        public Task<IReadOnlyList<RecurringExpenseDto>> GetRecurringExpensesAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<RecurringExpenseDto>>(RecurringRules
                .Select(r => new RecurringExpenseDto(r.Id, r.Concept, r.ExpenseCategoryId, "Servicios", r.IsFixedAmount, r.DefaultAmount, r.Period, r.NextDueDate, r.AutoRegister, r.IsActive, r.Notes, r.LastProcessedDueDate))
                .ToList());

        public Task<Result<Guid>> SaveRecurringExpenseAsync(SaveRecurringExpenseRequest request, DateOnly localToday, DateTimeOffset utcNow, CancellationToken cancellationToken = default)
        {
            if (!request.Id.HasValue && request.NextDueDate < localToday)
            {
                return Task.FromResult(Result.Failure<Guid>(
                    DomainError.Validation("RecurringExpense.PastDueDate", "La fecha del próximo vencimiento no puede ser anterior a hoy.")));
            }

            var res = RecurringExpense.Create(request.Concept, request.CategoryId, request.IsFixedAmount, request.DefaultAmount, request.Period, request.NextDueDate, request.AutoRegister, request.Notes, utcNow);
            if (res.IsFailure)
            {
                return Task.FromResult(Result.Failure<Guid>(res.Error));
            }

            RecurringRules.Add(res.Value);
            return Task.FromResult(Result.Success(res.Value.Id));
        }

        public Task<Result> DeleteRecurringExpenseAsync(Guid recurringExpenseId, CancellationToken cancellationToken = default)
        {
            RecurringRules.RemoveAll(r => r.Id == recurringExpenseId);
            return Task.FromResult(Result.Success());
        }

        public Task<Result> SetRecurringActiveAsync(Guid recurringExpenseId, bool isActive, DateOnly localToday, DateTimeOffset utcNow, CancellationToken cancellationToken = default)
        {
            var rule = RecurringRules.First(r => r.Id == recurringExpenseId);
            if (isActive)
            {
                rule.Reactivate(localToday, utcNow);
            }
            else
            {
                rule.Deactivate(utcNow);
            }

            return Task.FromResult(Result.Success());
        }

        public Task<RecurringProcessSummaryDto> ProcessDueRecurringExpensesAsync(DateOnly localToday, DateTimeOffset utcNow, CancellationToken cancellationToken = default)
        {
            var autoCount = 0;
            var autoTotal = 0m;
            var reminders = new List<DueRecurringExpenseDto>();

            foreach (var r in RecurringRules.Where(x => x.IsActive))
            {
                if (r.IsFixedAmount && r.AutoRegister && r.DefaultAmount is > 0m && r.NextDueDate <= localToday)
                {
                    var exp = Expense.Create(r.Concept, r.ExpenseCategoryId, r.DefaultAmount.Value, r.NextDueDate, r.DefaultExpenseFrequency, r.Notes, utcNow, r.Id, r.NextDueDate).Value;
                    Expenses.Add(exp);
                    r.AdvanceDueDate(r.NextDueDate, utcNow);
                    autoCount++;
                    autoTotal += exp.Amount;
                }
                else if (!(r.IsFixedAmount && r.AutoRegister) && RecurrenceScheduleCalculator.IsWithinReminderWindow(r.NextDueDate, localToday))
                {
                    reminders.Add(new DueRecurringExpenseDto(r.Id, r.Concept, r.ExpenseCategoryId, "Servicios", r.IsFixedAmount, r.DefaultAmount, r.Period, r.NextDueDate, r.NextDueDate < localToday, r.Notes));
                }
            }

            return Task.FromResult(new RecurringProcessSummaryDto(autoCount, autoTotal, reminders));
        }

        public Task<Result<Guid>> ConfirmRecurringPaymentAsync(ConfirmRecurringPaymentRequest request, DateTimeOffset utcNow, CancellationToken cancellationToken = default)
        {
            var rule = RecurringRules.First(r => r.Id == request.RecurringExpenseId);
            var exp = Expense.Create(rule.Concept, rule.ExpenseCategoryId, request.Amount, request.ExpenseDate, rule.DefaultExpenseFrequency, request.Notes, utcNow, rule.Id, rule.NextDueDate);
            if (exp.IsFailure)
            {
                return Task.FromResult(Result.Failure<Guid>(exp.Error));
            }

            Expenses.Add(exp.Value);
            rule.AdvanceDueDate(rule.NextDueDate, utcNow);
            return Task.FromResult(Result.Success(exp.Value.Id));
        }

        public Task<Result> SkipRecurringPeriodAsync(Guid recurringExpenseId, DateTimeOffset utcNow, CancellationToken cancellationToken = default)
        {
            var rule = RecurringRules.First(r => r.Id == recurringExpenseId);
            rule.AdvanceDueDate(rule.NextDueDate, utcNow);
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
            new ProcessDueRecurringExpensesHandler(repo, tp),
            new ConfirmRecurringPaymentHandler(repo, tp),
            new SkipRecurringPeriodHandler(repo, tp),
            tp,
            toast);

        var recurring = new RecurringExpensesViewModel(
            new GetRecurringExpensesHandler(repo),
            new GetExpenseCategoriesHandler(repo),
            new SaveRecurringExpenseHandler(repo, tp),
            new ToggleRecurringExpenseHandler(repo, tp),
            new DeleteRecurringExpenseHandler(repo),
            tp,
            toast);

        var categories = new ExpenseCategoriesViewModel(
            new GetExpenseCategoriesHandler(repo),
            new SaveExpenseCategoryHandler(repo, tp),
            new DeleteExpenseCategoryHandler(repo),
            toast);

        var hub = new ExpensesHubViewModel(history, recurring, categories);
        return (hub, history, repo, toast);
    }

    [Fact]
    public async Task LoadAll_ShouldAutoRegisterDueFixedExpenseAndShowVariableReminders()
    {
        var (hub, history, repo, toast) = CreateHarness();
        repo.Categories.Add(ExpenseCategory.Create("Servicios", FixedUtcNow, true).Value);

        // Due fixed auto expense (Dec 5 <= Dec 8)
        repo.RecurringRules.Add(RecurringExpense.Create("Internet", null, true, 350m, RecurrencePeriod.Monthly, new DateOnly(2026, 12, 5), true, null, FixedUtcNow).Value);
        // Upcoming variable expense (Dec 10 within 3 days of Dec 8)
        var luz = RecurringExpense.Create("Luz CFE", null, false, null, RecurrencePeriod.Bimonthly, new DateOnly(2026, 12, 10), false, null, FixedUtcNow).Value;
        repo.RecurringRules.Add(luz);

        await history.LoadAllAsync();

        Assert.Single(history.Expenses);
        Assert.Equal("$350.00", history.TotalAmountText);
        Assert.True(history.HasDueReminders);
        var reminder = Assert.Single(history.DueReminders);
        Assert.Equal("Luz CFE", reminder.Concept);
        Assert.Contains("registró automáticamente", toast.Message, StringComparison.OrdinalIgnoreCase);

        // Confirm variable reminder payment
        await reminder.ConfirmPaymentCommand.ExecuteAsync(null);
        Assert.True(history.IsEditorOpen);
        history.EditorAmountText = "620.50";
        await history.SaveExpenseCommand.ExecuteAsync(null);

        Assert.False(history.IsEditorOpen);
        Assert.False(history.HasDueReminders);
        Assert.Equal(2, history.ExpensesCount);
        Assert.Equal("$970.50", history.TotalAmountText);
        Assert.True(hub.IsHistoryTab);
    }

    [Fact]
    public async Task RepeatExpense_ShouldPrefillTodayDateAndCloneRecordOnSave()
    {
        var (_, history, repo, _) = CreateHarness();
        repo.Expenses.Add(Expense.Create("Bolsas", null, 95m, new DateOnly(2026, 12, 1), ExpenseFrequency.OneTime, "Nota", FixedUtcNow).Value);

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
    public async Task SameDayDuplicateExpensesAndSkipReminder_ShouldWorkAsExpected()
    {
        var (hub, history, repo, _) = CreateHarness();
        var luz = RecurringExpense.Create("Luz CFE", null, false, null, RecurrencePeriod.Bimonthly, new DateOnly(2026, 12, 10), false, null, FixedUtcNow).Value;
        repo.RecurringRules.Add(luz);

        await history.LoadAllAsync();
        var reminder = Assert.Single(history.DueReminders);
        await reminder.SkipPeriodCommand.ExecuteAsync(null);
        Assert.False(history.HasDueReminders);
        Assert.Equal(new DateOnly(2027, 2, 10), luz.NextDueDate);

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

        // Switch to recurring tab and test pausing/reactivating
        hub.SelectTabCommand.Execute("recurring");
        Assert.True(hub.IsRecurringTab);
        var recurringVm = (RecurringExpensesViewModel)hub.ActiveTabViewModel;
        await recurringVm.LoadAsync();
        var ruleRow = Assert.Single(recurringVm.Rules);
        await ruleRow.ToggleActiveCommand.ExecuteAsync(null);
        Assert.False(luz.IsActive);

        ruleRow = Assert.Single(recurringVm.Rules);
        Assert.False(ruleRow.IsActive);
        await ruleRow.ToggleActiveCommand.ExecuteAsync(null);
        Assert.True(luz.IsActive);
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
            repo.Expenses.Add(Expense.Create($"Gasto {i:00}", null, 10m, new DateOnly(2026, 12, day), ExpenseFrequency.OneTime, null, FixedUtcNow).Value);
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
        var categoriesVm = (ExpenseCategoriesViewModel)hub.ActiveTabViewModel;
        await categoriesVm.LoadAsync();
        Assert.Equal(2, categoriesVm.Categories.Count);

        categoriesVm.SearchText = "telefonia";
        var matchedCat = Assert.Single(categoriesVm.Categories);
        Assert.Equal("Telefonía e Internet", matchedCat.Name);
    }
}
