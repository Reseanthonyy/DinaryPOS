using DinaryPOS.Application.Features.Inventory.GetInventoryLookups;
using DinaryPOS.Application.Features.Sales.CompleteSale;
using DinaryPOS.Application.Features.Sales.GetPosCatalog;
using DinaryPOS.Application.Features.Sales.PosCustomers;
using DinaryPOS.Desktop.Features.Pos;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Sales;
using Xunit;

namespace DinaryPOS.Desktop.Tests;

public sealed class PosViewModelTests
{
    private static (
        PosViewModel ViewModel,
        PosSessionState Session,
        FakeSaleRepository SaleRepo,
        FakeCustomerRepository CustomerRepo,
        FakeToastService Toast) CreatePosHarness()
    {
        var saleRepo = new FakeSaleRepository();
        var customerRepo = new FakeCustomerRepository();
        var imageStorage = new FakeProductImageStorage();
        var toast = new FakeToastService();
        var session = new PosSessionState();

        var groupId = Guid.CreateVersion7();
        saleRepo.Groups.Add(new SalesGroupLookupDto(groupId, "Favoritos", "#F59E0B", true));

        var coca = new PosProductDto(
            Id: Guid.CreateVersion7(),
            Name: "Coca 600ml",
            Barcode: "75010001",
            UnitSymbol: "pz",
            CurrentStock: 20m,
            SalePrice: 20m,
            WholesaleMinQuantity: null,
            WholesalePrice: null,
            TaxRate: null,
            ImagePath: null,
            ImageAbsolutePath: null);

        var egg = new PosProductDto(
            Id: Guid.CreateVersion7(),
            Name: "Huevo",
            Barcode: "75010002",
            UnitSymbol: "kg",
            CurrentStock: 10m,
            SalePrice: 48m,
            WholesaleMinQuantity: null,
            WholesalePrice: null,
            TaxRate: null,
            ImagePath: null,
            ImageAbsolutePath: null);

        saleRepo.Catalog.Add((coca, new HashSet<Guid> { groupId }));
        saleRepo.Catalog.Add((egg, new HashSet<Guid> { groupId }));

        var getCatalog = new GetPosCatalogHandler(saleRepo, imageStorage);
        var completeSale = new CompleteSaleHandler(saleRepo, TimeProvider.System);
        var customersHandler = new PosCustomersHandler(customerRepo, TimeProvider.System);

        var vm = new PosViewModel(session, getCatalog, completeSale, customersHandler, toast);
        return (vm, session, saleRepo, customerRepo, toast);
    }

    [Fact]
    public async Task MultiTicketFlow_ScanAndPaySecondTicket_ShouldPreserveFirstTicketAndShowToast()
    {
        var (vm, session, saleRepo, _, toast) = CreatePosHarness();
        await vm.LoadGroupCatalogAsyncForTest();

        // Customer 1 puts Coca on Ticket 1 via barcode Enter
        vm.SearchText = "75010001";
        await vm.SubmitSearchCommand.ExecuteAsync(null);
        Assert.Single(vm.Tickets);
        var ticket1 = vm.ActiveTicket!;
        Assert.Single(ticket1.Lines);
        Assert.Equal(string.Empty, vm.SearchText);

        // Customer 1 pauses; cashier opens Ticket 2, scans Coca twice, and runs QuickPay
        vm.NewTicketCommand.Execute(null);
        Assert.Equal(2, session.Tickets.Count);
        var ticket2 = vm.ActiveTicket!;
        Assert.NotSame(ticket1, ticket2);

        vm.SearchText = "75010001";
        await vm.SubmitSearchCommand.ExecuteAsync(null);
        vm.SearchText = "75010001";
        await vm.SubmitSearchCommand.ExecuteAsync(null);
        Assert.Equal(40m, ticket2.Total);

        await vm.QuickPayCommand.ExecuteAsync(null);

        // Ticket 2 closes after checkout, Ticket 1 stays intact, toast notifies #000001
        var onlyRemaining = Assert.Single(session.Tickets);
        Assert.Same(ticket1, onlyRemaining);
        Assert.Same(ticket1, vm.ActiveTicket);
        Assert.Single(ticket1.Lines);
        Assert.True(saleRepo.CompletedRequests[0].IsQuickPayExact);
        Assert.Contains("#000001", toast.Message);
        Assert.False(toast.IsError);
    }

    [Fact]
    public async Task BulkItemFlow_ScanKgProduct_ShouldCalculateQuantityFromAmountAndRejectInvalidInput()
    {
        var (vm, _, _, _, _) = CreatePosHarness();

        // Scan bulk product "Huevo" ($48/kg) -> opens bulk modal in amount mode
        vm.SearchText = "75010002";
        await vm.SubmitSearchCommand.ExecuteAsync(null);

        Assert.True(vm.IsBulkModalOpen);
        Assert.True(vm.IsBulkByAmountMode);

        // Zero or negative amount must fail validation without closing modal
        vm.BulkInputText = "0";
        vm.ConfirmBulkModalCommand.Execute(null);
        Assert.True(vm.IsBulkModalOpen);
        Assert.True(vm.HasBulkError);

        // Enter $40 -> 40 / 48 = 0.8333 kg
        vm.BulkInputText = "40";
        vm.ConfirmBulkModalCommand.Execute(null);

        Assert.False(vm.IsBulkModalOpen);
        var line = Assert.Single(vm.ActiveTicket!.Lines);
        Assert.Equal(0.8333m, line.Quantity);
        Assert.Equal(40.00m, line.LineTotal);
    }

    [Fact]
    public async Task LinePriceModalAndPaymentModal_ShouldValidateAndKeepTicketIntactOnBackendFailure()
    {
        var (vm, _, saleRepo, _, _) = CreatePosHarness();
        vm.SearchText = "75010001";
        await vm.SubmitSearchCommand.ExecuteAsync(null);

        var line = Assert.Single(vm.ActiveTicket!.Lines);
        line.EditPriceCommand.Execute(null);
        Assert.True(vm.IsLinePriceModalOpen);

        // Discount > 100% must fail validation
        vm.LineNewUnitPriceText = "25";
        vm.LineDiscountPercentText = "120";
        vm.ConfirmLinePriceModalCommand.Execute(null);
        Assert.True(vm.IsLinePriceModalOpen);
        Assert.True(vm.HasLinePriceError);

        // Valid custom price $25 with 20% discount -> $20 line total
        vm.LineDiscountPercentText = "20";
        vm.ConfirmLinePriceModalCommand.Execute(null);
        Assert.False(vm.IsLinePriceModalOpen);
        Assert.Equal(20.00m, line.LineTotal);

        // Open Payment modal, click $500 quick bill -> change $480
        vm.OpenPaymentModalCommand.Execute(null);
        Assert.True(vm.IsPaymentModalOpen);
        vm.SetQuickCashCommand.Execute("500");
        Assert.Equal("500", vm.CashInputText);
        Assert.Equal("$480.00", vm.PaymentChangeText);

        // If backend rejects sale, modal MUST stay open with error and ticket MUST NOT be cleared
        saleRepo.ForcedCompleteSaleFailure = Result.Failure<CompletedSaleDto>(
            DomainError.Conflict("Sale.InactiveProduct", "Producto eliminado"));
        await vm.ConfirmPaymentCommand.ExecuteAsync(null);

        Assert.True(vm.IsPaymentModalOpen);
        Assert.True(vm.HasPaymentError);
        Assert.Single(vm.ActiveTicket.Lines);

        // Clear failure -> confirm succeeds and clears single remaining ticket without removing tab #1
        saleRepo.ForcedCompleteSaleFailure = null;
        await vm.ConfirmPaymentCommand.ExecuteAsync(null);
        Assert.False(vm.IsPaymentModalOpen);
        Assert.Empty(vm.ActiveTicket.Lines);
        Assert.Single(vm.Tickets);
    }

    [Fact]
    public async Task ActionsModalsAndEscape_ShouldAssignCustomerApplyAdjustmentsAndCloseOverlays()
    {
        var (vm, _, _, customerRepo, _) = CreatePosHarness();
        vm.SearchText = "75010001";
        await vm.SubmitSearchCommand.ExecuteAsync(null);

        // Quick-create customer from Actions modal
        vm.OpenAssignModalCommand.Execute(null);
        Assert.True(vm.IsAssignModalOpen);

        vm.NewCustomerName = "Tienda La Palma";
        vm.NewCustomerPhone = "55-0000-1111";
        await vm.QuickCreateCustomerCommand.ExecuteAsync(null);

        Assert.False(vm.IsAssignModalOpen);
        Assert.Equal("Tienda La Palma", vm.ActiveTicket!.CustomerDisplay);
        Assert.Single(customerRepo.Customers);

        // Notes modal + Escape closes active overlay
        vm.OpenNotesModalCommand.Execute(null);
        Assert.True(vm.IsNotesModalOpen);
        Assert.True(vm.HasOpenModal);
        Assert.True(vm.CloseActiveOverlayIfAny());
        Assert.False(vm.IsNotesModalOpen);
        Assert.False(vm.HasOpenModal);
    }
}

internal static class PosViewModelTestExtensions
{
    public static Task LoadGroupCatalogAsyncForTest(this PosViewModel vm)
    {
        vm.OnNavigatedTo();
        return Task.Delay(50);
    }
}
