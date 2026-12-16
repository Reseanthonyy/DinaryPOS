using DinaryPOS.Application.Features.CashRegister;
using DinaryPOS.Application.Features.CashRegister.CloseCashRegister;
using DinaryPOS.Application.Features.CashRegister.GetCashRegisterCutDetail;
using DinaryPOS.Application.Features.CashRegister.GetCashRegisterCuts;
using DinaryPOS.Application.Features.Purchases.GetPurchaseDetail;
using DinaryPOS.Application.Features.Reports.CancelSale;
using DinaryPOS.Application.Features.Reports.GetSaleDetail;
using DinaryPOS.Application.Features.Reports.ReturnSaleItem;
using DinaryPOS.Desktop.Features.CashRegister;
using DinaryPOS.Domain.CashRegister;
using DinaryPOS.Domain.Purchases;
using DinaryPOS.Domain.Sales;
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

    [Fact]
    public async Task CutDetailModal_SettledSalesDrillDown_ShouldSearchOpenSaleDetailAndReturnItem()
    {
        var cashRepo = new FakeCashRegisterRepository();
        var salesRepo = new FakeSalesReportRepository();
        var purchaseRepo = new FakePurchaseRepository();
        var toast = new FakeToastService();

        var active = cashRepo.SeedOpenShift(openingFund: 500m, userId: Guid.NewGuid(), userName: "Ana");
        var sale1Id = Guid.CreateVersion7();
        var sale1ItemId = Guid.CreateVersion7();
        var sale2Id = Guid.CreateVersion7();
        var now = new DateTimeOffset(2026, 12, 15, 16, 0, 0, TimeSpan.Zero);

        salesRepo.Sales.Add(new SaleDetailDto(
            Id: sale1Id,
            Folio: 12,
            FolioDisplay: "#000012",
            SoldAtUtc: now.AddMinutes(-10),
            CustomerName: "José Pérez",
            PaymentMethod: PaymentMethod.Cash,
            Status: SaleStatus.Completed,
            Subtotal: 120m,
            TaxTotal: 0m,
            DiscountTotal: 0m,
            Total: 120m,
            CashAmount: 150m,
            CardAmount: 0m,
            TransferAmount: 0m,
            ChangeAmount: 30m,
            RefundedAmount: 0m,
            TotalProfit: 40m,
            Notes: null,
            Items:
            [
                new SaleDetailItemDto(sale1ItemId, "Azúcar 1kg", null, "pz", 2m, 0m, 60m, null, 0m, null, 120m, 0m, 120m, 40m, false),
            ],
            UserName: "Ana"));

        salesRepo.Sales.Add(new SaleDetailDto(
            Id: sale2Id,
            Folio: 13,
            FolioDisplay: "#000013",
            SoldAtUtc: now,
            CustomerName: "Público en general",
            PaymentMethod: PaymentMethod.Card,
            Status: SaleStatus.Completed,
            Subtotal: 80m,
            TaxTotal: 0m,
            DiscountTotal: 0m,
            Total: 80m,
            CashAmount: 0m,
            CardAmount: 80m,
            TransferAmount: 0m,
            ChangeAmount: 0m,
            RefundedAmount: 0m,
            TotalProfit: 20m,
            Notes: null,
            Items: [],
            UserName: "Ana"));

        cashRepo.ShiftSales.Add((active.ShiftId, Cash: 120m, Card: 80m, Transfer: 0m));
        cashRepo.SettledSales.Add((active.ShiftId, new CashRegisterSettledSaleDto(
            sale1Id, 12, "#000012", now.AddMinutes(-10), "José Pérez", "Ana", PaymentMethod.Cash, SaleStatus.Completed, 120m, 0m)));
        cashRepo.SettledSales.Add((active.ShiftId, new CashRegisterSettledSaleDto(
            sale2Id, 13, "#000013", now, null, "Ana", PaymentMethod.Card, SaleStatus.Completed, 80m, 0m)));

        var vm = new CashRegisterViewModel(
            new GetCashRegisterCutsHandler(cashRepo),
            new GetCashRegisterCutDetailHandler(cashRepo),
            new CloseCashRegisterHandler(cashRepo, TimeProvider.System),
            toast,
            new GetSaleDetailHandler(salesRepo),
            new CancelSaleHandler(salesRepo, TimeProvider.System),
            new ReturnSaleItemHandler(salesRepo, TimeProvider.System),
            new GetPurchaseDetailHandler(purchaseRepo));

        await vm.LoadActiveTabAsync();
        var openRow = Assert.Single(vm.OpenShifts);
        await openRow.ViewDetailCommand.ExecuteAsync(null);

        var settledRow = Assert.Single(vm.CutModal.SummaryRows, r => r.Label == "Ventas liquidadas");
        Assert.True(settledRow.HasAction);
        Assert.Equal("Ver (2)", settledRow.ActionLabel);

        settledRow.ActionCommand!.Execute(null);
        Assert.True(vm.CutModal.IsSettledSalesOpen);
        Assert.Equal(2, vm.CutModal.FilteredSettledSales.Count);

        // Accent-insensitive customer filter
        vm.CutModal.SettledSalesSearchText = "jose perez";
        var matched = Assert.Single(vm.CutModal.FilteredSettledSales);
        Assert.Equal("#000012", matched.FolioDisplay);

        // Open Ticket Detail modal & execute a return
        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)matched.ViewDetailCommand).ExecuteAsync(null);
        Assert.True(vm.CutModal.SaleDetailModal.IsDetailOpen);
        Assert.Equal("Ticket #000012", vm.CutModal.SaleDetailModal.SelectedDetail!.Title);

        vm.CutModal.SaleDetailModal.SelectedDetail.Items[0].ReturnCommand.Execute(null);
        Assert.True(vm.CutModal.SaleDetailModal.IsConfirmActionOpen);
        await vm.CutModal.SaleDetailModal.ConfirmReturnOrCancelCommand.ExecuteAsync(null);

        Assert.Single(salesRepo.ReturnedItems);
        Assert.True(vm.CutModal.IsSettledSalesOpen);
    }

    [Fact]
    public async Task CutDetailModal_Withdrawals_ShouldShowPurchaseDetailOnlyForPurchasePayments()
    {
        var cashRepo = new FakeCashRegisterRepository();
        var salesRepo = new FakeSalesReportRepository();
        var purchaseRepo = new FakePurchaseRepository();
        var toast = new FakeToastService();

        var active = cashRepo.SeedOpenShift(openingFund: 2000m, userId: Guid.NewGuid(), userName: "Ana");
        var purchaseId = Guid.CreateVersion7();
        cashRepo.UnpaidPurchases.Add(new UnpaidPurchaseOptionDto(
            purchaseId,
            Folio: 7,
            FolioDisplay: "#C00007",
            CompletedAtUtc: DateTimeOffset.UtcNow,
            SupplierName: "Abarrotes Centro",
            Total: 450m));

        purchaseRepo.Stored.Add(new PurchaseDetailDto(
            Id: purchaseId,
            Folio: 7,
            FolioDisplay: "#C00007",
            Status: PurchaseStatus.Completed,
            CreatedAtUtc: DateTimeOffset.UtcNow,
            UpdatedAtUtc: DateTimeOffset.UtcNow,
            CompletedAtUtc: DateTimeOffset.UtcNow,
            SupplierId: null,
            SupplierName: "Abarrotes Centro",
            Notes: "Entrega semanal",
            AveragePurchasePrice: true,
            Total: 450m,
            Items:
            [
                new PurchaseDetailItemDto(
                    Id: Guid.CreateVersion7(),
                    ProductId: Guid.CreateVersion7(),
                    ProductName: "Frijol negro",
                    BarcodeSnapshot: null,
                    UnitSymbol: "kg",
                    Quantity: 10m,
                    BonusQuantity: 0m,
                    TotalReceivedQuantity: 10m,
                    ProrateBonusIntoCost: false,
                    UnitCost: 45m,
                    EffectiveUnitCost: 45m,
                    SalePrice: 60m,
                    Subtotal: 450m,
                    PreviousStockSnapshot: 0m,
                    PreviousPurchasePriceSnapshot: null,
                    AppliedPurchasePrice: 45m,
                    IsProductActive: true),
            ],
            UserName: "Ana"));

        await cashRepo.WithdrawCashAsync(
            new WithdrawCashCommand(active.ShiftId, CashWithdrawalReason.PurchasePayment, 450m, "Pago compra #C00007", null, new DateOnly(2026, 12, 15), active.UserId, active.UserName, PurchaseId: purchaseId),
            DateTimeOffset.UtcNow);
        await cashRepo.WithdrawCashAsync(
            new WithdrawCashCommand(active.ShiftId, CashWithdrawalReason.OperatingExpense, 100m, "Hielo", null, new DateOnly(2026, 12, 15), active.UserId, active.UserName),
            DateTimeOffset.UtcNow);
        await cashRepo.WithdrawCashAsync(
            new WithdrawCashCommand(active.ShiftId, CashWithdrawalReason.GeneralWithdrawal, 200m, "Traslado a caja fuerte", null, new DateOnly(2026, 12, 15), active.UserId, active.UserName),
            DateTimeOffset.UtcNow);

        var refund = CashRegisterMovement.CreateSaleRefund(
            active.ShiftId, CashPaymentChannel.Cash, 50m, Guid.CreateVersion7(), "#000005", "Devolución ticket #000005", DateTimeOffset.UtcNow, active.UserId, active.UserName).Value;
        cashRepo.Movements.Add(refund);

        var vm = new CashRegisterViewModel(
            new GetCashRegisterCutsHandler(cashRepo),
            new GetCashRegisterCutDetailHandler(cashRepo),
            new CloseCashRegisterHandler(cashRepo, TimeProvider.System),
            toast,
            new GetSaleDetailHandler(salesRepo),
            new CancelSaleHandler(salesRepo, TimeProvider.System),
            new ReturnSaleItemHandler(salesRepo, TimeProvider.System),
            new GetPurchaseDetailHandler(purchaseRepo));

        await vm.LoadActiveTabAsync();
        await vm.OpenShifts[0].ViewDetailCommand.ExecuteAsync(null);

        Assert.All(vm.CutModal.RefundsList, r => Assert.False(r.CanViewPurchaseDetail));
        Assert.Equal(3, vm.CutModal.WithdrawalsList.Count);

        var purchaseRow = Assert.Single(vm.CutModal.WithdrawalsList, w => w.Dto.WithdrawalReason == CashWithdrawalReason.PurchasePayment);
        var expenseRow = Assert.Single(vm.CutModal.WithdrawalsList, w => w.Dto.WithdrawalReason == CashWithdrawalReason.OperatingExpense);
        var generalRow = Assert.Single(vm.CutModal.WithdrawalsList, w => w.Dto.WithdrawalReason == CashWithdrawalReason.GeneralWithdrawal);

        Assert.True(purchaseRow.CanViewPurchaseDetail);
        Assert.NotNull(purchaseRow.ViewPurchaseDetailCommand);
        Assert.False(expenseRow.CanViewPurchaseDetail);
        Assert.False(generalRow.CanViewPurchaseDetail);

        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)purchaseRow.ViewPurchaseDetailCommand!).ExecuteAsync(null);
        Assert.True(vm.CutModal.PurchaseDetailModal.IsDetailOpen);
        Assert.Equal("Compra #C00007", vm.CutModal.PurchaseDetailModal.SelectedDetail!.Title);
        var item = Assert.Single(vm.CutModal.PurchaseDetailModal.SelectedDetail.Items);
        Assert.Equal("Frijol negro", item.ProductName);
        Assert.Equal("$450.00", item.SubtotalText);
    }
}
