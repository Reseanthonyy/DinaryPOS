using DinaryPOS.Application;
using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Features.Expenses.DeleteExpense;
using DinaryPOS.Application.Features.Expenses.DeleteExpenseCategory;
using DinaryPOS.Application.Features.Expenses.GetExpenseCategories;
using DinaryPOS.Application.Features.Expenses.GetExpenses;
using DinaryPOS.Application.Features.Expenses.Recurring;
using DinaryPOS.Application.Features.Expenses.SaveExpense;
using DinaryPOS.Application.Features.Expenses.SaveExpenseCategory;
using DinaryPOS.Domain.Expenses;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DinaryPOS.Infrastructure.Tests;

public sealed class ExpensesIntegrationTests : IAsyncLifetime
{
    private readonly string _tempDir;
    private readonly ServiceProvider _services;

    public ExpensesIntegrationTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"dinarypos-expenses-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        var dbPath = Path.Combine(_tempDir, "test.db");

        var collection = new ServiceCollection();
        collection
            .AddApplication()
            .AddInfrastructure(
                sqliteConnectionString: $"Data Source={dbPath}",
                dataDirectory: _tempDir);

        _services = collection.BuildServiceProvider();
    }

    public async Task InitializeAsync()
    {
        var initializer = _services.GetRequiredService<IDatabaseInitializer>();
        await initializer.InitializeAsync();
    }

    public async Task DisposeAsync()
    {
        await _services.DisposeAsync();
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task SeedCategories_SaveEditAndDeleteCategory_ShouldSetNullOnExistingExpenses()
    {
        var getCategories = _services.GetRequiredService<GetExpenseCategoriesHandler>();
        var saveCategory = _services.GetRequiredService<SaveExpenseCategoryHandler>();
        var deleteCategory = _services.GetRequiredService<DeleteExpenseCategoryHandler>();
        var saveExpense = _services.GetRequiredService<SaveExpenseHandler>();
        var getExpenses = _services.GetRequiredService<GetExpensesHandler>();

        var seeded = await getCategories.HandleAsync();
        Assert.Contains(seeded, c => c.Name == "Renta");
        Assert.Contains(seeded, c => c.Name == "Servicios");
        Assert.Contains(seeded, c => c.Name == "Insumos y bolsas");

        var catResult = await saveCategory.HandleAsync(new SaveExpenseCategoryRequest(null, "Papelería"));
        Assert.True(catResult.IsSuccess);

        var expResult = await saveExpense.HandleAsync(new SaveExpenseRequest(
            Id: null,
            Concept: "Rollos térmicos",
            CategoryId: catResult.Value,
            Amount: 180m,
            ExpenseDate: new DateOnly(2026, 12, 8),
            Frequency: ExpenseFrequency.OneTime,
            Notes: "Paquete de 10"));
        Assert.True(expResult.IsSuccess);

        var deleteCatResult = await deleteCategory.HandleAsync(catResult.Value);
        Assert.True(deleteCatResult.IsSuccess);

        var expenses = await getExpenses.HandleAsync(new ExpensesFilter());
        var row = Assert.Single(expenses.Rows);
        Assert.Null(row.CategoryId);
        Assert.Equal("Sin categoría", row.CategoryName);
        Assert.Equal(180m, expenses.TotalAmount);
    }

    [Fact]
    public async Task FixedAutoRecurring_ShouldAutoRegisterOnceAndNotRegenerateAfterManualDelete()
    {
        var saveRecurring = _services.GetRequiredService<SaveRecurringExpenseHandler>();
        var processRecurring = _services.GetRequiredService<ProcessDueRecurringExpensesHandler>();
        var getExpenses = _services.GetRequiredService<GetExpensesHandler>();
        var deleteExpense = _services.GetRequiredService<DeleteExpenseHandler>();

        var dueDay = new DateOnly(2026, 12, 5);
        var ruleResult = await saveRecurring.HandleAsync(
            new SaveRecurringExpenseRequest(
                Id: null,
                Concept: "Internet tienda",
                CategoryId: null,
                IsFixedAmount: true,
                DefaultAmount: 350m,
                Period: RecurrencePeriod.Monthly,
                NextDueDate: dueDay,
                AutoRegister: true,
                Notes: "Telmex"),
            localToday: dueDay);
        Assert.True(ruleResult.IsSuccess);

        // Process on Dec 8 -> auto-registers Dec 5, advances NextDueDate to Jan 5
        var firstRun = await processRecurring.HandleAsync(new DateOnly(2026, 12, 8));
        Assert.Equal(1, firstRun.AutoRegisteredCount);
        Assert.Equal(350m, firstRun.AutoRegisteredTotal);
        Assert.Empty(firstRun.PendingReminders);

        // Re-running on same day does not duplicate
        var secondRun = await processRecurring.HandleAsync(new DateOnly(2026, 12, 8));
        Assert.Equal(0, secondRun.AutoRegisteredCount);

        var history = await getExpenses.HandleAsync(new ExpensesFilter());
        var generated = Assert.Single(history.Rows);
        Assert.Equal(dueDay, generated.ExpenseDate);
        Assert.Equal(350m, generated.Amount);

        // If user deletes generated expense manually, next run on Dec 8 must NOT regenerate Dec 5
        var del = await deleteExpense.HandleAsync(generated.Id);
        Assert.True(del.IsSuccess);

        var thirdRun = await processRecurring.HandleAsync(new DateOnly(2026, 12, 8));
        Assert.Equal(0, thirdRun.AutoRegisteredCount);

        var historyAfterDelete = await getExpenses.HandleAsync(new ExpensesFilter());
        Assert.Empty(historyAfterDelete.Rows);
    }

    [Fact]
    public async Task VariableReminder_ConfirmPaymentAndSkipPeriod_ShouldCreateExpenseAndAdvanceSchedule()
    {
        var saveRecurring = _services.GetRequiredService<SaveRecurringExpenseHandler>();
        var processRecurring = _services.GetRequiredService<ProcessDueRecurringExpensesHandler>();
        var confirmPayment = _services.GetRequiredService<ConfirmRecurringPaymentHandler>();
        var skipPeriod = _services.GetRequiredService<SkipRecurringPeriodHandler>();
        var getExpenses = _services.GetRequiredService<GetExpensesHandler>();

        var ruleResult = await saveRecurring.HandleAsync(
            new SaveRecurringExpenseRequest(
                Id: null,
                Concept: "Recibo de luz",
                CategoryId: null,
                IsFixedAmount: false,
                DefaultAmount: null,
                Period: RecurrencePeriod.Monthly,
                NextDueDate: new DateOnly(2026, 12, 10),
                AutoRegister: false,
                Notes: "CFE"),
            localToday: new DateOnly(2026, 12, 8));
        Assert.True(ruleResult.IsSuccess);

        // Dec 8 is 2 days before Dec 10 (within 3-day reminder window)
        var dueCheck = await processRecurring.HandleAsync(new DateOnly(2026, 12, 8));
        Assert.Equal(0, dueCheck.AutoRegisteredCount);
        var reminder = Assert.Single(dueCheck.PendingReminders);
        Assert.Equal("Recibo de luz", reminder.Concept);
        Assert.False(reminder.IsOverdue);

        var confirm = await confirmPayment.HandleAsync(new ConfirmRecurringPaymentRequest(
            RecurringExpenseId: ruleResult.Value,
            Amount: 642.50m,
            ExpenseDate: new DateOnly(2026, 12, 8),
            Notes: "Pagado en efectivo"));
        Assert.True(confirm.IsSuccess);

        var afterConfirm = await processRecurring.HandleAsync(new DateOnly(2026, 12, 8));
        Assert.Empty(afterConfirm.PendingReminders);

        // Check next month reminder (Jan 10) when today is Jan 9, then skip period -> moves to Feb 10
        var janCheck = await processRecurring.HandleAsync(new DateOnly(2027, 1, 9));
        Assert.Single(janCheck.PendingReminders);

        var skip = await skipPeriod.HandleAsync(ruleResult.Value);
        Assert.True(skip.IsSuccess);

        var afterSkip = await processRecurring.HandleAsync(new DateOnly(2027, 1, 9));
        Assert.Empty(afterSkip.PendingReminders);

        var expenses = await getExpenses.HandleAsync(new ExpensesFilter());
        var row = Assert.Single(expenses.Rows);
        Assert.Equal(642.50m, row.Amount);
        Assert.Equal("Pagado en efectivo", row.Notes);
    }

    [Fact]
    public async Task CreatingRuleWithPastDueDate_ShouldBeRejected_WhileCatchUpRespects12PeriodCap()
    {
        var saveRecurring = _services.GetRequiredService<SaveRecurringExpenseHandler>();
        var processRecurring = _services.GetRequiredService<ProcessDueRecurringExpensesHandler>();
        var getExpenses = _services.GetRequiredService<GetExpensesHandler>();

        // Reject creating new rule in the past
        var pastCreate = await saveRecurring.HandleAsync(
            new SaveRecurringExpenseRequest(
                Id: null,
                Concept: "Renta",
                CategoryId: null,
                IsFixedAmount: true,
                DefaultAmount: 4000m,
                Period: RecurrencePeriod.Monthly,
                NextDueDate: new DateOnly(2026, 10, 1),
                AutoRegister: true,
                Notes: null),
            localToday: new DateOnly(2026, 12, 8));
        Assert.True(pastCreate.IsFailure);
        Assert.Equal("RecurringExpense.PastDueDate", pastCreate.Error.Code);

        // Valid rule created in Jan 2026, then app opens 3 months later -> generates 3 periods
        var threeMonthRule = await saveRecurring.HandleAsync(
            new SaveRecurringExpenseRequest(
                Id: null,
                Concept: "Internet",
                CategoryId: null,
                IsFixedAmount: true,
                DefaultAmount: 350m,
                Period: RecurrencePeriod.Monthly,
                NextDueDate: new DateOnly(2026, 1, 15),
                AutoRegister: true,
                Notes: null),
            localToday: new DateOnly(2026, 1, 10));
        Assert.True(threeMonthRule.IsSuccess);

        var after3Months = await processRecurring.HandleAsync(new DateOnly(2026, 3, 20));
        Assert.Equal(3, after3Months.AutoRegisteredCount);
        Assert.Equal(1050m, after3Months.AutoRegisteredTotal);

        // If 18 months pass without opening app, safety cap limits auto-catchup to 12 periods
        var after18Months = await processRecurring.HandleAsync(new DateOnly(2027, 10, 1));
        Assert.Equal(12, after18Months.AutoRegisteredCount);
        Assert.Equal(15, (await getExpenses.HandleAsync(new ExpensesFilter())).Count);
    }

    [Fact]
    public async Task PausingAndReactivatingRule_AndChangingFixedAmount_ShouldKeepHistoryClean()
    {
        var saveRecurring = _services.GetRequiredService<SaveRecurringExpenseHandler>();
        var toggleRecurring = _services.GetRequiredService<ToggleRecurringExpenseHandler>();
        var processRecurring = _services.GetRequiredService<ProcessDueRecurringExpensesHandler>();
        var getExpenses = _services.GetRequiredService<GetExpensesHandler>();
        var deleteRecurring = _services.GetRequiredService<DeleteRecurringExpenseHandler>();

        var ruleId = (await saveRecurring.HandleAsync(
            new SaveRecurringExpenseRequest(null, "Agua", null, true, 350m, RecurrencePeriod.Monthly, new DateOnly(2026, 1, 15), true, null),
            localToday: new DateOnly(2026, 1, 1))).Value;

        // First period runs Jan 15 -> $350
        Assert.Equal(1, (await processRecurring.HandleAsync(new DateOnly(2026, 1, 15))).AutoRegisteredCount);

        // Pause in Jan, reactivate in Apr 20 -> NextDueDate advances to May 15 (Feb/Mar/Apr skipped)
        Assert.True((await toggleRecurring.HandleAsync(ruleId, isActive: false, localToday: new DateOnly(2026, 1, 20))).IsSuccess);
        Assert.True((await toggleRecurring.HandleAsync(ruleId, isActive: true, localToday: new DateOnly(2026, 4, 20))).IsSuccess);

        var runOnApr20 = await processRecurring.HandleAsync(new DateOnly(2026, 4, 20));
        Assert.Equal(0, runOnApr20.AutoRegisteredCount);

        // Price increase to $400 starting May 15
        Assert.True((await saveRecurring.HandleAsync(
            new SaveRecurringExpenseRequest(ruleId, "Agua", null, true, 400m, RecurrencePeriod.Monthly, new DateOnly(2026, 5, 15), true, null),
            localToday: new DateOnly(2026, 4, 20))).IsSuccess);

        var runOnMay15 = await processRecurring.HandleAsync(new DateOnly(2026, 5, 15));
        Assert.Equal(1, runOnMay15.AutoRegisteredCount);

        // Delete rule -> recorded expenses stay intact (SetNull)
        Assert.True((await deleteRecurring.HandleAsync(ruleId)).IsSuccess);

        var history = await getExpenses.HandleAsync(new ExpensesFilter());
        Assert.Equal(2, history.Count);
        Assert.Contains(history.Rows, r => r.Amount == 350m && r.ExpenseDate == new DateOnly(2026, 1, 15));
        Assert.Contains(history.Rows, r => r.Amount == 400m && r.ExpenseDate == new DateOnly(2026, 5, 15));
    }

    [Fact]
    public async Task ManualDatesSearchInvertedRangeAndDuplicateCategories_ShouldBehaveConsistently()
    {
        var saveCategory = _services.GetRequiredService<SaveExpenseCategoryHandler>();
        var saveExpense = _services.GetRequiredService<SaveExpenseHandler>();
        var getExpenses = _services.GetRequiredService<GetExpensesHandler>();

        // Duplicate category with different casing/accents should be rejected
        var dup = await saveCategory.HandleAsync(new SaveExpenseCategoryRequest(null, "  servícios "));
        Assert.True(dup.IsFailure);

        // Past and future manual dates allowed
        Assert.True((await saveExpense.HandleAsync(new SaveExpenseRequest(null, "Bolsas plásticas", null, 80m, new DateOnly(2026, 11, 20), ExpenseFrequency.OneTime, "Mayo"))).IsSuccess);
        Assert.True((await saveExpense.HandleAsync(new SaveExpenseRequest(null, "Renta adelantada", null, 3000m, new DateOnly(2027, 1, 1), ExpenseFrequency.FixedMonthly, null))).IsSuccess);

        // Accent-insensitive search
        var searchBolsas = await getExpenses.HandleAsync(new ExpensesFilter(SearchText: "plasticas"));
        var found = Assert.Single(searchBolsas.Rows);
        Assert.Equal("Bolsas plásticas", found.Concept);

        // Inverted custom date range returns empty with $0.00
        var inverted = await getExpenses.HandleAsync(new ExpensesFilter(
            FromDate: new DateOnly(2026, 12, 31),
            ToDate: new DateOnly(2026, 12, 1)));
        Assert.Empty(inverted.Rows);
        Assert.Equal(0m, inverted.TotalAmount);
    }
}
