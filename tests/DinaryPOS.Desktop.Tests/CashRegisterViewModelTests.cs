using DinaryPOS.Application.Features.CashRegister.CloseCashRegister;
using DinaryPOS.Application.Features.CashRegister.GetCashRegisterCutDetail;
using DinaryPOS.Application.Features.CashRegister.GetCashRegisterCuts;
using DinaryPOS.Desktop.Features.CashRegister;
using DinaryPOS.Domain.CashRegister;
using Xunit;

namespace DinaryPOS.Desktop.Tests;

public sealed class CashRegisterViewModelTests
{
    [Fact]
    public async Task OpenAndClosedTabs_ViewDetailAndCloseShift_ShouldReconcileAndMoveShiftToClosed()
    {
        var repo = new FakeCashRegisterRepository();
        var active = repo.SeedOpenShift(openingFund: 400m, userId: Guid.NewGuid(), userName: "Ana");
        repo.ShiftSales.Add((active.ShiftId, Cash: 150m, Card: 50m, Transfer: 25m));
        await repo.DepositCashAsync(active.ShiftId, 100m, "Cambio", null, DateTimeOffset.UtcNow, active.UserId, active.UserName);
        await repo.WithdrawCashAsync(
            new Application.Features.CashRegister.WithdrawCashCommand(
                active.ShiftId,
                CashWithdrawalReason.GeneralWithdrawal,
                50m,
                "Retiro parcial",
                null,
                new DateOnly(2026, 12, 14),
                active.UserId,
                active.UserName),
            DateTimeOffset.UtcNow);

        var toast = new FakeToastService();
        var vm = new CashRegisterViewModel(
            new GetCashRegisterCutsHandler(repo),
            new GetCashRegisterCutDetailHandler(repo),
            new CloseCashRegisterHandler(repo, TimeProvider.System),
            toast);

        await vm.LoadActiveTabAsync();
        Assert.True(vm.IsOpenTab);
        var openRow = Assert.Single(vm.OpenShifts);
        Assert.Equal("$600.00", openRow.ExpectedCashText); // 400 + 100 + 150 - 50
        Assert.Equal("$50.00", openRow.ExpectedCardText);

        await openRow.CloseCutCommand.ExecuteAsync(null);
        Assert.True(vm.CutModal.IsOpen);
        Assert.True(vm.CutModal.IsClosingMode);
        Assert.Single(vm.CutModal.DepositsList);
        Assert.Single(vm.CutModal.WithdrawalsList);

        vm.CutModal.CountedCashInputText = "590";
        vm.CutModal.CountedCardInputText = "50";
        vm.CutModal.CountedTransferInputText = "25";
        Assert.Equal("-$10.00", vm.CutModal.LiveDifferenceTotalText);

        await vm.CutModal.ConfirmCloseShiftCommand.ExecuteAsync(null);
        Assert.False(vm.CutModal.IsOpen);
        Assert.Empty(vm.OpenShifts);

        vm.SelectTabCommand.Execute("closed");
        await vm.LoadActiveTabAsync();
        Assert.True(vm.IsClosedTab);
        var closedRow = Assert.Single(vm.ClosedShifts);
        Assert.Equal("-$10.00", closedRow.CashDifferenceText);
        Assert.True(closedRow.IsCashDifferenceNegative);
    }
}
