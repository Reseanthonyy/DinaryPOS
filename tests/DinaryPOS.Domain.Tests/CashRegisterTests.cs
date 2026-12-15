using DinaryPOS.Domain.CashRegister;
using DinaryPOS.Domain.Expenses;
using Xunit;

namespace DinaryPOS.Domain.Tests;

public sealed class CashRegisterTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Open_WithValidAndInvalidOpeningFund_ShouldValidateAndFormatFolio()
    {
        var invalidFolio = CashRegisterShift.Open(0, 500m, Now);
        Assert.True(invalidFolio.IsFailure);
        Assert.Equal("CashRegister.InvalidFolio", invalidFolio.Error.Code);

        var negativeFund = CashRegisterShift.Open(1, -10m, Now);
        Assert.True(negativeFund.IsFailure);
        Assert.Equal("CashRegister.NegativeOpeningFund", negativeFund.Error.Code);

        var opened = CashRegisterShift.Open(1, 500.126m, Now, Guid.CreateVersion7(), "María");
        Assert.True(opened.IsSuccess);
        Assert.Equal("#CJ0001", opened.Value.FolioDisplay);
        Assert.Equal(500.13m, opened.Value.OpeningFund);
        Assert.Equal(CashRegisterShiftStatus.Open, opened.Value.Status);
    }

    [Fact]
    public void Close_ShouldComputeDifferencesAndRejectNegativeOrDoubleClose()
    {
        var shift = CashRegisterShift.Open(1, 500m, Now, Guid.CreateVersion7(), "María").Value;

        var negativeCounted = shift.Close(
            expectedCash: 1000m,
            expectedCard: 200m,
            expectedTransfer: 0m,
            countedCash: -1m,
            countedCard: 200m,
            countedTransfer: 0m,
            closingNotes: null,
            utcNow: Now.AddHours(4));
        Assert.True(negativeCounted.IsFailure);
        Assert.Equal("CashRegister.NegativeCounted", negativeCounted.Error.Code);

        var closed = shift.Close(
            expectedCash: 1000m,
            expectedCard: 200m,
            expectedTransfer: 150m,
            countedCash: 990m,
            countedCard: 200m,
            countedTransfer: 160m,
            closingNotes: "Faltaron $10 en monedas",
            utcNow: Now.AddHours(4));
        Assert.True(closed.IsSuccess);
        Assert.Equal(CashRegisterShiftStatus.Closed, shift.Status);
        Assert.Equal(-10.00m, shift.CashDifference);
        Assert.Equal(0.00m, shift.CardDifference);
        Assert.Equal(10.00m, shift.TransferDifference);

        var secondClose = shift.Close(1000m, 200m, 150m, 1000m, 200m, 150m, null, Now.AddHours(5));
        Assert.True(secondClose.IsFailure);
        Assert.Equal("CashRegister.AlreadyClosed", secondClose.Error.Code);
    }

    [Fact]
    public void MovementFactories_AndCashOriginatedExpenseAmountLock_ShouldEnforceInvariants()
    {
        var shiftId = Guid.CreateVersion7();
        var badDeposit = CashRegisterMovement.CreateDeposit(shiftId, 0m, "Cambio", null, Now);
        Assert.True(badDeposit.IsFailure);
        Assert.Equal("CashRegister.InvalidAmount", badDeposit.Error.Code);

        var withdrawal = CashRegisterMovement.CreateWithdrawal(
            shiftId: shiftId,
            reason: CashWithdrawalReason.OperatingExpense,
            amount: 250m,
            concept: "Recibo de agua",
            notes: "Folio 123",
            utcNow: Now,
            expenseCategoryNameSnapshot: "Servicios").Value;

        var expense = Expense.Create(
            concept: withdrawal.Concept,
            expenseCategoryId: Guid.CreateVersion7(),
            amount: withdrawal.Amount,
            expenseDate: new DateOnly(2026, 12, 14),
            frequency: ExpenseFrequency.OneTime,
            notes: withdrawal.Notes,
            utcNow: Now,
            cashRegisterMovementId: withdrawal.Id,
            cashRegisterFolioSnapshot: "#CJ0001").Value;

        Assert.True(expense.IsFromCashRegister);

        // Changing amount on cash-originated expense MUST be rejected
        var amountChange = expense.Update(
            concept: "Recibo de agua potable",
            expenseCategoryId: expense.ExpenseCategoryId,
            amount: 300m,
            expenseDate: expense.ExpenseDate,
            frequency: ExpenseFrequency.OneTime,
            notes: expense.Notes,
            utcNow: Now.AddMinutes(5));
        Assert.True(amountChange.IsFailure);
        Assert.Equal("Expense.CashRegisterAmountLocked", amountChange.Error.Code);

        // Editing concept/category/notes with identical amount succeeds
        var metadataEdit = expense.Update(
            concept: "Recibo de agua potable",
            expenseCategoryId: null,
            amount: 250m,
            expenseDate: expense.ExpenseDate,
            frequency: ExpenseFrequency.OneTime,
            notes: "Actualizado",
            utcNow: Now.AddMinutes(6));
        Assert.True(metadataEdit.IsSuccess);
        Assert.Equal("Recibo de agua potable", expense.Concept);
    }
}
