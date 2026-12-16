using DinaryPOS.Application;
using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Application.Features.CashRegister.CloseCashRegister;
using DinaryPOS.Application.Features.CashRegister.DepositCash;
using DinaryPOS.Application.Features.CashRegister.GetActiveCashRegister;
using DinaryPOS.Application.Features.CashRegister.GetCashRegisterCutDetail;
using DinaryPOS.Application.Features.CashRegister.GetCashRegisterCuts;
using DinaryPOS.Application.Features.CashRegister.GetUnpaidPurchasesForCash;
using DinaryPOS.Application.Features.CashRegister.OpenCashRegister;
using DinaryPOS.Application.Features.CashRegister.WithdrawCash;
using DinaryPOS.Application.Features.Expenses.DeleteExpense;
using DinaryPOS.Application.Features.Expenses.GetExpenseCategories;
using DinaryPOS.Application.Features.Expenses.GetExpenses;
using DinaryPOS.Application.Features.Expenses.SaveExpense;
using DinaryPOS.Application.Features.Inventory.SaveProduct;
using DinaryPOS.Application.Features.Purchases.SavePurchase;
using DinaryPOS.Application.Features.Reports.CancelSale;
using DinaryPOS.Application.Features.Reports.GetMonthlyProfit;
using DinaryPOS.Application.Features.Sales.CompleteSale;
using DinaryPOS.Application.Features.Users;
using DinaryPOS.Domain.CashRegister;
using DinaryPOS.Domain.Users;
using DinaryPOS.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DinaryPOS.Infrastructure.Tests;

public sealed class CashRegisterIntegrationTests : IAsyncLifetime
{
    private readonly string _tempDir;
    private readonly ServiceProvider _services;

    public CashRegisterIntegrationTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"dinarypos-cash-tests-{Guid.NewGuid():N}");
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
            try
            {
                Directory.Delete(_tempDir, recursive: true);
            }
            catch (IOException)
            {
                // Ignore transient cleanup locks
            }
        }
    }

    [Fact]
    public async Task FullCashRegisterLifecycle_PurchasesExpensesSalesRefundsAndClosure_ShouldReconcileAndEnforceGuards()
    {
        var saveUser = _services.GetRequiredService<SaveUserHandler>();
        var saveProduct = _services.GetRequiredService<SaveProductHandler>();
        var savePurchase = _services.GetRequiredService<SavePurchaseHandler>();
        var getExpenseCategories = _services.GetRequiredService<GetExpenseCategoriesHandler>();
        var getExpenses = _services.GetRequiredService<GetExpensesHandler>();
        var saveExpense = _services.GetRequiredService<SaveExpenseHandler>();
        var deleteExpense = _services.GetRequiredService<DeleteExpenseHandler>();
        var getMonthlyProfit = _services.GetRequiredService<GetMonthlyProfitHandler>();
        var completeSale = _services.GetRequiredService<CompleteSaleHandler>();
        var cancelSale = _services.GetRequiredService<CancelSaleHandler>();

        var openShift = _services.GetRequiredService<OpenCashRegisterHandler>();
        var getActive = _services.GetRequiredService<GetActiveCashRegisterHandler>();
        var deposit = _services.GetRequiredService<DepositCashHandler>();
        var withdraw = _services.GetRequiredService<WithdrawCashHandler>();
        var closeCut = _services.GetRequiredService<CloseCashRegisterHandler>();
        var getCuts = _services.GetRequiredService<GetCashRegisterCutsHandler>();
        var getDetail = _services.GetRequiredService<GetCashRegisterCutDetailHandler>();
        var getUnpaidPurchases = _services.GetRequiredService<GetUnpaidPurchasesForCashHandler>();

        var user1 = await saveUser.HandleAsync(new SaveUserRequest(null, "María Dueña", "maria", null, UserRole.Administrator, "1234"));
        var user2 = await saveUser.HandleAsync(new SaveUserRequest(null, "Luis Cajero", "luis", null, UserRole.Cashier, "5678"));
        Assert.True(user1.IsSuccess);
        Assert.True(user2.IsSuccess);

        var prodResult = await saveProduct.CreateAsync(new SaveProductRequest(
            Name: "Sabritas Clásicas",
            Description: null,
            LocationReference: null,
            Barcode: "75011110001",
            CurrentStock: 30m,
            MinStock: 5m,
            MaxStock: null,
            UnitOfMeasureId: Guid.Empty,
            CategoryId: null,
            SupplierId: null,
            PurchasePrice: 12m,
            SalePrice: 20m,
            WholesaleMinQuantity: null,
            WholesalePrice: null,
            TaxRate: null,
            SourceImageFilePath: null,
            RemoveExistingImage: false,
            SalesGroupIds: []));
        Assert.True(prodResult.IsSuccess);
        var productId = prodResult.Value;

        // Completed purchase #C00001 for $900 (50 units @ $18)
        var purchaseResult = await savePurchase.HandleAsync(new SavePurchaseRequest(
            PurchaseId: null,
            SupplierId: null,
            Notes: "Sabritas",
            AveragePurchasePrice: false,
            CompleteNow: true,
            Items: [new SavePurchaseItemRequest(productId, 50m, 0m, false, 18m, 25m)]));
        Assert.True(purchaseResult.IsSuccess);
        var purchaseId = purchaseResult.Value.PurchaseId;

        // 1. Open shift #CJ0001 for User 1 with $500 opening fund; cannot open a second concurrent shift for User 1
        var shift1 = await openShift.HandleAsync(new OpenCashRegisterRequest(500m, user1.Value, "María Dueña"));
        Assert.True(shift1.IsSuccess);
        Assert.Equal("#CJ0001", shift1.Value.FolioDisplay);
        Assert.Equal(500m, shift1.Value.CurrentAvailableCash);

        var secondForSameUser = await openShift.HandleAsync(new OpenCashRegisterRequest(100m, user1.Value, "María Dueña"));
        Assert.True(secondForSameUser.IsFailure);
        Assert.Equal("CashRegister.AlreadyOpen", secondForSameUser.Error.Code);

        // User 2 CAN have an independent concurrent open shift
        var shiftUser2 = await openShift.HandleAsync(new OpenCashRegisterRequest(200m, user2.Value, "Luis Cajero"));
        Assert.True(shiftUser2.IsSuccess);
        Assert.Equal(2, (await getCuts.GetOpenAsync()).Count);

        // 2. Complete Sale #1 on User 1: total $200 ($150 cash collected after $50 change + $50 card)
        var sale1 = await completeSale.HandleAsync(new CompleteSaleRequest(
            Items: [new CompleteSaleItemRequest(productId, 8m)],
            CashAmount: 200m, // receives $200 bill, $50 card -> change $50 -> net cash $150, card $50
            CardAmount: 50m,
            TransferAmount: 0m,
            UserId: user1.Value,
            UserNameSnapshot: "María Dueña"));
        Assert.True(sale1.IsSuccess);
        Assert.Equal(50m, sale1.Value.ChangeAmount);

        var activeAfterSale = await getActive.HandleAsync(user1.Value);
        Assert.NotNull(activeAfterSale);
        Assert.Equal(650m, activeAfterSale.CurrentAvailableCash); // 500 + (200 - 50)
        Assert.Equal(50m, activeAfterSale.ExpectedCard);

        // 3. Withdraw for $900 purchase fails because available cash is $650
        var unpaidBefore = await getUnpaidPurchases.HandleAsync();
        Assert.Contains(unpaidBefore, p => p.Id == purchaseId && p.Total == 900m);

        var insufficientWithdraw = await withdraw.HandleAsync(new WithdrawCashRequest(
            ShiftId: shift1.Value.ShiftId,
            Reason: CashWithdrawalReason.PurchasePayment,
            Amount: 900m,
            Concept: "Pago de compra",
            PurchaseId: purchaseId,
            UserId: user1.Value,
            UserNameSnapshot: "María Dueña"));
        Assert.True(insufficientWithdraw.IsFailure);
        Assert.Equal("CashRegister.InsufficientCash", insufficientWithdraw.Error.Code);

        // 4. Deposit $1,000 cash -> available becomes $1,650, then pay Purchase #C00001 ($900)
        var depositRes = await deposit.HandleAsync(new DepositCashRequest(
            ShiftId: shift1.Value.ShiftId,
            Amount: 1000m,
            Concept: "Fondo extra de caja",
            Notes: "Para pago a Sabritas",
            UserId: user1.Value,
            UserNameSnapshot: "María Dueña"));
        Assert.True(depositRes.IsSuccess);

        var payPurchaseRes = await withdraw.HandleAsync(new WithdrawCashRequest(
            ShiftId: shift1.Value.ShiftId,
            Reason: CashWithdrawalReason.PurchasePayment,
            Amount: 1m, // Repository MUST enforce exact purchase total $900
            Concept: "Ignorado",
            Notes: "Pagado en efectivo",
            PurchaseId: purchaseId,
            UserId: user1.Value,
            UserNameSnapshot: "María Dueña"));
        Assert.True(payPurchaseRes.IsSuccess);
        Assert.Equal(900m, payPurchaseRes.Value.Amount);

        // Purchase disappears from unpaid list AND double-withdraw is blocked
        Assert.DoesNotContain(await getUnpaidPurchases.HandleAsync(), p => p.Id == purchaseId);
        var dupPurchasePay = await withdraw.HandleAsync(new WithdrawCashRequest(
            ShiftId: shift1.Value.ShiftId,
            Reason: CashWithdrawalReason.PurchasePayment,
            Amount: 900m,
            Concept: "Dup",
            PurchaseId: purchaseId,
            UserId: user1.Value,
            UserNameSnapshot: "María Dueña"));
        Assert.True(dupPurchasePay.IsFailure);
        Assert.Equal("CashRegister.PurchaseAlreadyPaid", dupPurchasePay.Error.Code);

        // Purchase withdrawal MUST NOT create an Expense!
        var expensesAfterPurchasePay = await getExpenses.HandleAsync(new ExpensesFilter());
        Assert.Empty(expensesAfterPurchasePay.Rows);

        // 5. Operating Expense withdrawal ($250 Servicios -> creates Expense in Gastos, locks delete & amount change)
        var categories = await getExpenseCategories.HandleAsync();
        var servicesCat = categories.First(c => c.Name == "Servicios");

        var expWithdraw = await withdraw.HandleAsync(new WithdrawCashRequest(
            ShiftId: shift1.Value.ShiftId,
            Reason: CashWithdrawalReason.OperatingExpense,
            Amount: 250m,
            Concept: "Recibo de luz",
            Notes: "CFE",
            ExpenseCategoryId: servicesCat.Id,
            UserId: user1.Value,
            UserNameSnapshot: "María Dueña"));
        Assert.True(expWithdraw.IsSuccess);
        Assert.NotNull(expWithdraw.Value.ExpenseId);

        var expensesAfterOp = await getExpenses.HandleAsync(new ExpensesFilter());
        var createdExpense = Assert.Single(expensesAfterOp.Rows);
        Assert.Equal("Recibo de luz", createdExpense.Concept);
        Assert.Equal(250m, createdExpense.Amount);
        Assert.True(createdExpense.IsFromCashRegister);
        Assert.Equal("#CJ0001", createdExpense.CashRegisterFolioSnapshot);

        // Monthly profit includes ONLY the $250 operating expense (never the $900 purchase withdrawal!)
        var profit = await getMonthlyProfit.HandleAsync();
        Assert.Equal(250m, profit.Summary.ExpensesTotal);

        // Delete and amount edit on cash-originated expense are blocked; metadata edit succeeds
        var blockedDelete = await deleteExpense.HandleAsync(createdExpense.Id);
        Assert.True(blockedDelete.IsFailure);
        Assert.Equal("Expense.CashRegisterDeleteBlocked", blockedDelete.Error.Code);

        var blockedAmountEdit = await saveExpense.HandleAsync(new SaveExpenseRequest(
            Id: createdExpense.Id,
            Concept: createdExpense.Concept,
            CategoryId: createdExpense.CategoryId,
            Amount: 300m,
            ExpenseDate: createdExpense.ExpenseDate,
            Notes: createdExpense.Notes));
        Assert.True(blockedAmountEdit.IsFailure);
        Assert.Equal("Expense.CashRegisterAmountLocked", blockedAmountEdit.Error.Code);

        var allowedMetaEdit = await saveExpense.HandleAsync(new SaveExpenseRequest(
            Id: createdExpense.Id,
            Concept: "Recibo CFE Bimestre",
            CategoryId: createdExpense.CategoryId,
            Amount: 250m,
            ExpenseDate: createdExpense.ExpenseDate,
            Notes: "Editado"));
        Assert.True(allowedMetaEdit.IsSuccess);

        // 6. General withdrawal ($100) -> does NOT create an Expense
        var genWithdraw = await withdraw.HandleAsync(new WithdrawCashRequest(
            ShiftId: shift1.Value.ShiftId,
            Reason: CashWithdrawalReason.GeneralWithdrawal,
            Amount: 100m,
            Concept: "Retiro parcial dueño",
            UserId: user1.Value,
            UserNameSnapshot: "María Dueña"));
        Assert.True(genWithdraw.IsSuccess);
        Assert.Single((await getExpenses.HandleAsync(new ExpensesFilter())).Rows);

        // Expected cash for User 1 now: 500 + 1000 + 150 - (900 + 250 + 100) = $400.00; Card: $50.00
        var beforeClose = await getActive.HandleAsync(user1.Value);
        Assert.NotNull(beforeClose);
        Assert.Equal(400m, beforeClose.CurrentAvailableCash);
        Assert.Equal(50m, beforeClose.ExpectedCard);

        // 7. Close Shift #CJ0001 with $395 counted cash (-$5 diff) and $50 card ($0 diff)
        var closedCut1 = await closeCut.HandleAsync(new CloseCashRegisterRequest(
            ShiftId: shift1.Value.ShiftId,
            CountedCash: 395m,
            CountedCard: 50m,
            CountedTransfer: 0m,
            ClosingNotes: "Faltó $5"));
        Assert.True(closedCut1.IsSuccess);
        Assert.Equal(CashRegisterShiftStatus.Closed, closedCut1.Value.Status);
        Assert.Equal(400m, closedCut1.Value.ExpectedTotal.Cash);
        Assert.Equal(-5m, closedCut1.Value.DifferenceTotal!.Cash);
        Assert.Single(closedCut1.Value.DepositsList);
        Assert.Equal(3, closedCut1.Value.WithdrawalsList.Count);
        var closedSettledSale = Assert.Single(closedCut1.Value.SettledSalesList);
        Assert.Equal(sale1.Value.SaleId, closedSettledSale.Id);
        Assert.Equal(200m, closedSettledSale.SettledAmount);
        Assert.Equal(0m, closedSettledSale.RefundedAmount);
        Assert.Equal(Domain.Sales.SaleStatus.Completed, closedSettledSale.Status);

        // Closed shift appears in Closed page
        var closedPage = await getCuts.GetClosedPageAsync(new PageRequest(1, 25));
        Assert.Single(closedPage.Items);

        // 8. User 1 opens Shift #CJ0003 ($300) and cancels Sale #1 (from ALREADY CLOSED Shift #CJ0001!)
        var shift3 = await openShift.HandleAsync(new OpenCashRegisterRequest(300m, user1.Value, "María Dueña"));
        Assert.True(shift3.IsSuccess);

        var cancelRes = await cancelSale.CancelTicketAsync(sale1.Value.SaleId, user1.Value, "María Dueña");
        Assert.True(cancelRes.IsSuccess);

        // Closed Shift #CJ0001 MUST remain completely immutable!
        var closedCut1After = await getDetail.HandleAsync(shift1.Value.ShiftId);
        Assert.NotNull(closedCut1After);
        Assert.Equal(400m, closedCut1After.ExpectedTotal.Cash);
        Assert.Empty(closedCut1After.RefundsList);
        var settledAfterCancel = Assert.Single(closedCut1After.SettledSalesList);
        Assert.Equal(Domain.Sales.SaleStatus.Cancelled, settledAfterCancel.Status);
        Assert.Equal(200m, settledAfterCancel.SettledAmount);
        Assert.Equal(200m, settledAfterCancel.RefundedAmount);

        // Current open Shift #CJ0003 records Sale #1 refund ($150 cash + $50 card)
        var openCut3Detail = await getDetail.HandleAsync(shift3.Value.ShiftId);
        Assert.NotNull(openCut3Detail);
        Assert.Equal(150m, openCut3Detail.RefundsAndCancellations.Cash);
        Assert.Equal(50m, openCut3Detail.RefundsAndCancellations.Card);
        Assert.Equal(150m, openCut3Detail.ExpectedTotal.Cash); // 300 opening - 150 cash refund
        Assert.Equal(-50m, openCut3Detail.ExpectedTotal.Card); // 0 card sales - 50 card refund
        Assert.Equal(2, openCut3Detail.RefundsList.Count);
    }
}
