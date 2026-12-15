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
            null,
            Now);
        Assert.True(invalidAmount.IsFailure);

        var created = Expense.Create(
            "  Bolsas camiseta  ",
            null,
            125.456m,
            new DateOnly(2026, 12, 8),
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
            null,
            Now.AddHours(1));
        Assert.True(updated.IsSuccess);
        Assert.Equal("Bolsas biodegradables", created.Value.Concept);
        Assert.Equal(150m, created.Value.Amount);
        Assert.Null(created.Value.Notes);
    }

    [Fact]
    public void Expense_ShouldRejectEmptyConceptAndOverlongNotes()
    {
        var emptyConcept = Expense.Create(" ", null, 50m, new DateOnly(2026, 12, 8), null, Now);
        Assert.True(emptyConcept.IsFailure);

        var longNotes = Expense.Create("Bolsas", null, 50m, new DateOnly(2026, 12, 8), new string('x', 501), Now);
        Assert.True(longNotes.IsFailure);
    }
}
