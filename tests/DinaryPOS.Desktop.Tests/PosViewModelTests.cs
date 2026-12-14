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

    [Fact]
    public async Task SearchModeToggle_ShouldResetOnNavigationAndHandleScannedBarcodes()
    {
        var (vm, _, _, _, toast) = CreatePosHarness();

        Assert.True(vm.IsManualSearchMode);
        Assert.False(vm.IsBarcodeScannerMode);

        vm.SearchText = "Coca";
        vm.ToggleSearchModeCommand.Execute(null);
        Assert.True(vm.IsBarcodeScannerMode);
        Assert.False(vm.IsManualSearchMode);
        Assert.Equal(string.Empty, vm.SearchText);
        Assert.False(vm.IsSearchDropdownOpen);

        // Valid scanned barcode adds product directly
        await vm.SubmitScannedBarcodeAsync("75010001");
        var line = Assert.Single(vm.ActiveTicket!.Lines);
        Assert.Equal("Coca 600ml", line.Name);
        Assert.Equal(1m, line.Quantity);

        // Unknown scanned barcode shows inline non-blocking notice without toast or modal
        await vm.SubmitScannedBarcodeAsync("99999999");
        Assert.True(vm.HasSearchNotFoundNotice);
        Assert.Contains("99999999", vm.SearchNotFoundMessage);
        Assert.False(toast.IsError);

        // Navigating back to POS always restores manual Lupa mode and clears notice
        vm.OnNavigatedTo();
        Assert.True(vm.IsManualSearchMode);
        Assert.False(vm.IsBarcodeScannerMode);
        Assert.False(vm.HasSearchNotFoundNotice);
    }

    [Fact]
    public async Task SearchNotFound_ManualAndScannerModes_ShouldShowInlineNoticeClearSearchAndDismissOnNextAction()
    {
        var (vm, _, _, _, _) = CreatePosHarness();

        // Manual Lupa mode: typing unmatched query opens empty-state dropdown
        vm.SearchText = "75099999";
        await Task.Delay(260);
        Assert.True(vm.IsSearchDropdownOpen);
        Assert.True(vm.IsSearchEmptyResult);
        Assert.Contains("75099999", vm.SearchEmptyResultMessage);

        // Pressing Enter with no results clears search box and shows inline notice
        await vm.SubmitSearchCommand.ExecuteAsync(null);
        Assert.Equal(string.Empty, vm.SearchText);
        Assert.False(vm.IsSearchDropdownOpen);
        Assert.True(vm.HasSearchNotFoundNotice);
        Assert.Contains("75099999", vm.SearchNotFoundMessage);

        // Escape clears the inline notice; next valid scan also clears any notice
        Assert.True(vm.CloseActiveOverlayIfAny());
        Assert.False(vm.HasSearchNotFoundNotice);

        await vm.SubmitScannedBarcodeAsync("88888888");
        Assert.True(vm.HasSearchNotFoundNotice);
        await vm.SubmitScannedBarcodeAsync("75010001");
        Assert.False(vm.HasSearchNotFoundNotice);
        Assert.Single(vm.ActiveTicket!.Lines);
    }

    [Fact]
    public async Task SearchDropdownNavigation_ShouldDefaultToFirstItemMoveWithArrowsHoverAndSubmitHighlighted()
    {
        var (vm, _, saleRepo, _, _) = CreatePosHarness();
        var extraGroupId = saleRepo.Groups[0].Id;

        var water = new PosProductDto(
            Id: Guid.CreateVersion7(),
            Name: "Agua Natural 1L",
            Barcode: "75010003",
            UnitSymbol: "pz",
            CurrentStock: 15m,
            SalePrice: 12m,
            WholesaleMinQuantity: null,
            WholesalePrice: null,
            TaxRate: null,
            ImagePath: null,
            ImageAbsolutePath: null);
        var juice = new PosProductDto(
            Id: Guid.CreateVersion7(),
            Name: "Jugo Naranja 500ml",
            Barcode: "75010004",
            UnitSymbol: "pz",
            CurrentStock: 12m,
            SalePrice: 18m,
            WholesaleMinQuantity: null,
            WholesalePrice: null,
            TaxRate: null,
            ImagePath: null,
            ImageAbsolutePath: null);
        saleRepo.Catalog.Add((water, new HashSet<Guid> { extraGroupId }));
        saleRepo.Catalog.Add((juice, new HashSet<Guid> { extraGroupId }));

        // Search matches multiple products (7501000...)
        vm.SearchText = "7501000";
        await Task.Delay(260);

        Assert.True(vm.IsSearchDropdownOpen);
        Assert.Equal(4, vm.SearchResults.Count);
        Assert.Equal(0, vm.HighlightedSearchIndex);
        Assert.True(vm.SearchResults[0].IsHighlighted);

        // Move down to index 1, clamp at bottom, move up
        vm.MoveSearchSelectionDownCommand.Execute(null);
        Assert.Equal(1, vm.HighlightedSearchIndex);
        Assert.False(vm.SearchResults[0].IsHighlighted);
        Assert.True(vm.SearchResults[1].IsHighlighted);

        vm.MoveSearchSelectionUpCommand.Execute(null);
        Assert.Equal(0, vm.HighlightedSearchIndex);
        vm.MoveSearchSelectionUpCommand.Execute(null);
        Assert.Equal(0, vm.HighlightedSearchIndex);

        // Hover synchronizes highlighted index and Enter adds that exact item
        var hoveredItem = vm.SearchResults[2];
        vm.HighlightSearchResult(hoveredItem);
        Assert.Equal(2, vm.HighlightedSearchIndex);
        Assert.True(hoveredItem.IsHighlighted);

        await vm.SubmitSearchCommand.ExecuteAsync(null);
        Assert.False(vm.IsSearchDropdownOpen);
        var added = Assert.Single(vm.ActiveTicket!.Lines);
        Assert.Equal(hoveredItem.Product.Id, added.ProductId);
    }

    [Fact]
    public async Task PlusMinusCommands_ShouldAdjustOnlyActiveTicketLastAddedLine()
    {
        var (vm, _, _, _, _) = CreatePosHarness();

        await vm.SubmitScannedBarcodeAsync("75010001");
        var ticket1 = vm.ActiveTicket!;
        Assert.Equal(1m, ticket1.Lines[0].Quantity);

        vm.IncrementLastAddedLineCommand.Execute(null);
        Assert.Equal(2m, ticket1.Lines[0].Quantity);

        vm.NewTicketCommand.Execute(null);
        var ticket2 = vm.ActiveTicket!;
        Assert.False(vm.CanAdjustLastAddedLine);
        vm.IncrementLastAddedLineCommand.Execute(null);
        Assert.Equal(2m, ticket1.Lines[0].Quantity);
        Assert.Empty(ticket2.Lines);

        await vm.SubmitScannedBarcodeAsync("75010001");
        vm.DecrementLastAddedLineCommand.Execute(null);
        Assert.Empty(ticket2.Lines);
        Assert.Equal(2m, ticket1.Lines[0].Quantity);
    }

    [Fact]
    public async Task OnNavigatedTo_FirstLoad_ShouldLoadDefaultGroupInSingleCallWithoutUnfilteredFetch()
    {
        var (vm, _, saleRepo, _, _) = CreatePosHarness();
        var secondGroupId = Guid.CreateVersion7();
        saleRepo.Groups.Add(new SalesGroupLookupDto(secondGroupId, "Bebidas", "#0EA5E9", false));

        var secondGroupProduct = new PosProductDto(
            Id: Guid.CreateVersion7(),
            Name: "Jugo Verde 500ml",
            Barcode: "75010099",
            UnitSymbol: "pz",
            CurrentStock: 10m,
            SalePrice: 25m,
            WholesaleMinQuantity: null,
            WholesalePrice: null,
            TaxRate: null,
            ImagePath: null,
            ImageAbsolutePath: null);
        saleRepo.Catalog.Add((secondGroupProduct, new HashSet<Guid> { secondGroupId }));

        await vm.LoadGroupCatalogAsyncForTest();

        var call = Assert.Single(saleRepo.CatalogCalls);
        Assert.Null(call.SearchText);
        Assert.Null(call.SalesGroupId);
        Assert.True(call.DefaultToFirstGroup);

        Assert.Equal(2, vm.GroupProducts.Count);
        Assert.DoesNotContain(vm.GroupProducts, p => p.Product.Id == secondGroupProduct.Id);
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
