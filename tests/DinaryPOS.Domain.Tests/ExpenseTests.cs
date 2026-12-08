using DinaryPOS.Domain.Expenses;
using Xunit;

namespace DinaryPOS.Domain.Tests;

public sealed class ExpenseTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ExpenseCategory_CreateAndRename_ShouldValidateAndTrimName()
    {
        var empty = ExpenseCategory.Create("   ", Now);
        Assert.True(empty.IsFailure);

        var tooLong = ExpenseCategory.Create(new string('A', 81), Now);
        Assert.True(tooLong.IsFailure);

        var created = ExpenseCategory.Create("  Servicios  ", Now);
        Assert.True(created.IsSuccess);
        Assert.Equal("Servicios", created.Value.Name);

        var renamed = created.Value.Rename("  Servicios básicos ", Now.AddMinutes(5));
        Assert.True(renamed.IsSuccess);
        Assert.Equal("Servicios básicos", created.Value.Name);
    }

    [Fact]
    public void Expense_CreateAndUpdate_ShouldEnforcePositiveAmountAndRoundCurrency()
    {
        var invalidAmount = Expense.Create(
            "Internet",
            null,
            0m,
            new DateOnly(2026, 12, 8),
            ExpenseFrequency.FixedMonthly,
            null,
            Now);
        Assert.True(invalidAmount.IsFailure);

        var created = Expense.Create(
            "  Bolsas camiseta  ",
            null,
            125.456m,
            new DateOnly(2026, 12, 8),
            ExpenseFrequency.OneTime,
            "  Proveedor centro  ",
            Now);
        Assert.True(created.IsSuccess);
        Assert.Equal("Bolsas camiseta", created.Value.Concept);
        Assert.Equal(125.46m, created.Value.Amount);
        Assert.Equal("Proveedor centro", created.Value.Notes);

        var updated = created.Value.Update(
            "Bolsas biodegradables",
            null,
            150m,
            new DateOnly(2026, 12, 9),
            ExpenseFrequency.VariableMonthly,
            null,
            Now.AddHours(1));
        Assert.True(updated.IsSuccess);
        Assert.Equal("Bolsas biodegradables", created.Value.Concept);
        Assert.Equal(150m, created.Value.Amount);
        Assert.Equal(ExpenseFrequency.VariableMonthly, created.Value.Frequency);
        Assert.Null(created.Value.Notes);
    }

    [Fact]
    public void RecurringExpense_FixedRequiresPositiveAmount_VariableAllowsNull()
    {
        var fixedMissing = RecurringExpense.Create(
            "Internet",
            null,
            isFixedAmount: true,
            defaultAmount: null,
            period: RecurrencePeriod.Monthly,
            nextDueDate: new DateOnly(2026, 12, 15),
            autoRegister: true,
            notes: null,
            utcNow: Now);
        Assert.True(fixedMissing.IsFailure);

        var variableNoAmount = RecurringExpense.Create(
            "Luz CFE",
            null,
            isFixedAmount: false,
            defaultAmount: null,
            period: RecurrencePeriod.Bimonthly,
            nextDueDate: new DateOnly(2026, 12, 20),
            autoRegister: true,
            notes: null,
            utcNow: Now);
        Assert.True(variableNoAmount.IsSuccess);
        Assert.False(variableNoAmount.Value.AutoRegister);
        Assert.Equal(ExpenseFrequency.VariableMonthly, variableNoAmount.Value.DefaultExpenseFrequency);
    }

    [Fact]
    public void RecurrenceScheduleCalculator_ShouldHandleMonthlyEndOfMonthClampingAndAllPeriods()
    {
        // Anchor on 31st: Jan 31 -> Feb 28 (non-leap 2026) -> Mar 31
        var jan31 = new DateOnly(2026, 1, 31);
        var feb = RecurrenceScheduleCalculator.ComputeNextDueDate(jan31, RecurrencePeriod.Monthly, 31);
        Assert.Equal(new DateOnly(2026, 2, 28), feb);

        var mar = RecurrenceScheduleCalculator.ComputeNextDueDate(feb, RecurrencePeriod.Monthly, 31);
        Assert.Equal(new DateOnly(2026, 3, 31), mar);

        Assert.Equal(new DateOnly(2026, 2, 7), RecurrenceScheduleCalculator.ComputeNextDueDate(jan31, RecurrencePeriod.Weekly, 31));
        Assert.Equal(new DateOnly(2026, 2, 14), RecurrenceScheduleCalculator.ComputeNextDueDate(jan31, RecurrencePeriod.Biweekly, 31));
        Assert.Equal(new DateOnly(2026, 3, 31), RecurrenceScheduleCalculator.ComputeNextDueDate(jan31, RecurrencePeriod.Bimonthly, 31));
        Assert.Equal(new DateOnly(2027, 1, 31), RecurrenceScheduleCalculator.ComputeNextDueDate(jan31, RecurrencePeriod.Annual, 31));
    }

    [Fact]
    public void RecurrenceScheduleCalculator_ReminderWindow_ShouldIncludeThreeDaysAhead()
    {
        var today = new DateOnly(2026, 12, 8);
        Assert.True(RecurrenceScheduleCalculator.IsWithinReminderWindow(new DateOnly(2026, 12, 11), today));
        Assert.True(RecurrenceScheduleCalculator.IsWithinReminderWindow(new DateOnly(2026, 12, 6), today));
        Assert.False(RecurrenceScheduleCalculator.IsWithinReminderWindow(new DateOnly(2026, 12, 12), today));
    }

    [Fact]
    public void RecurrenceScheduleCalculator_ShouldHandleLeapYearsAndBimonthlyClamping()
    {
        var feb29 = new DateOnly(2028, 2, 29);
        var next2029 = RecurrenceScheduleCalculator.ComputeNextDueDate(feb29, RecurrencePeriod.Annual, 29);
        Assert.Equal(new DateOnly(2029, 2, 28), next2029);

        var aug31 = new DateOnly(2026, 8, 31);
        var oct31 = RecurrenceScheduleCalculator.ComputeNextDueDate(aug31, RecurrencePeriod.Bimonthly, 31);
        Assert.Equal(new DateOnly(2026, 10, 31), oct31);
    }

    [Fact]
    public void RecurringExpense_Reactivate_ShouldSkipPausedMonthsAndKeepAnchorDay()
    {
        var rule = RecurringExpense.Create(
            "Internet",
            null,
            isFixedAmount: true,
            defaultAmount: 350m,
            period: RecurrencePeriod.Monthly,
            nextDueDate: new DateOnly(2026, 1, 15),
            autoRegister: true,
            notes: null,
            utcNow: Now).Value;

        rule.Deactivate(Now.AddDays(1));
        Assert.False(rule.IsActive);

        // Reactivate on April 20 -> Jan 15, Feb 15, Mar 15, Apr 15 are past; next valid due date is May 15
        rule.Reactivate(new DateOnly(2026, 4, 20), Now.AddMonths(3));
        Assert.True(rule.IsActive);
        Assert.Equal(new DateOnly(2026, 5, 15), rule.NextDueDate);

        // Reactivating when already due today or future keeps exact NextDueDate
        rule.Deactivate(Now.AddMonths(3).AddDays(1));
        rule.Reactivate(new DateOnly(2026, 5, 15), Now.AddMonths(3).AddDays(2));
        Assert.Equal(new DateOnly(2026, 5, 15), rule.NextDueDate);
    }

    [Fact]
    public void Expense_ShouldRejectEmptyConceptAndOverlongNotes()
    {
        var emptyConcept = Expense.Create(" ", null, 50m, new DateOnly(2026, 12, 8), ExpenseFrequency.OneTime, null, Now);
        Assert.True(emptyConcept.IsFailure);

        var longNotes = Expense.Create("Bolsas", null, 50m, new DateOnly(2026, 12, 8), ExpenseFrequency.OneTime, new string('x', 501), Now);
        Assert.True(longNotes.IsFailure);
    }
}
