using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Abstractions.Printing;
using DinaryPOS.Application.Abstractions.Storage;
using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Application.Features.CashRegister.CloseCashRegister;
using DinaryPOS.Application.Features.CashRegister.DepositCash;
using DinaryPOS.Application.Features.CashRegister.GetActiveCashRegister;
using DinaryPOS.Application.Features.CashRegister.GetCashRegisterCutDetail;
using DinaryPOS.Application.Features.CashRegister.GetUnpaidPurchasesForCash;
using DinaryPOS.Application.Features.CashRegister.OpenCashRegister;
using DinaryPOS.Application.Features.CashRegister.WithdrawCash;
using DinaryPOS.Application.Features.Expenses.GetExpenseCategories;
using DinaryPOS.Application.Features.Inventory.GetInventoryLookups;
using DinaryPOS.Application.Features.Quotations;
using DinaryPOS.Application.Features.Quotations.DeleteQuotation;
using DinaryPOS.Application.Features.Quotations.GetQuotationDetail;
using DinaryPOS.Application.Features.Quotations.GetQuotationForPos;
using DinaryPOS.Application.Features.Quotations.GetQuotations;
using DinaryPOS.Application.Features.Quotations.SaveQuotation;
using DinaryPOS.Application.Features.Sales.CompleteSale;
using DinaryPOS.Application.Features.Sales.GetPosCatalog;
using DinaryPOS.Application.Features.Sales.PosCustomers;
using DinaryPOS.Desktop.Features.CashRegister;
using DinaryPOS.Desktop.Features.Pos;
using DinaryPOS.Desktop.Features.Printing;
using DinaryPOS.Desktop.Features.Quotations;
using DinaryPOS.Desktop.Services;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Quotations;
using Xunit;

namespace DinaryPOS.Desktop.Tests;

public sealed class QuotationsViewModelTests
{
    private sealed class FakeQuotationRepository : IQuotationRepository
    {
        private long _nextFolio = 1;
        public List<QuotationDetailDto> Items { get; } = [];
        public Func<Guid, QuotationForPosDto?>? ForPosProvider { get; set; }

        public Task<Result<SavedQuotationDto>> SaveQuotationAsync(
            SaveQuotationCommand command,
            DateTimeOffset utcNow,
            CancellationToken cancellationToken = default)
        {
            var isUpdate = command.QuotationId.HasValue;
            if (isUpdate)
            {
                var idx = Items.FindIndex(q => q.Id == command.QuotationId!.Value);
                if (idx < 0)
                {
                    return Task.FromResult(Result.Failure<SavedQuotationDto>(DomainError.NotFound("Q.NotFound", "No existe.")));
                }

                var existing = Items[idx];
                var updated = existing with
                {
                    UpdatedAtUtc = utcNow,
                    Notes = command.Notes,
                    CustomerId = command.CustomerId,
                    Items = command.Items.Select(i => new QuotationDetailItemDto(
                        Guid.CreateVersion7(), i.ProductId, "Prod", null, "pz", i.Quantity,
                        i.CustomUnitPrice ?? 20m, i.CustomUnitPrice, false, i.DiscountPercent, 0m, null,
                        (i.CustomUnitPrice ?? 20m) * i.Quantity, 0m, (i.CustomUnitPrice ?? 20m) * i.Quantity)).ToList(),
                };
                updated = updated with { Total = updated.Items.Sum(x => x.LineTotal), Subtotal = updated.Items.Sum(x => x.LineTotal) };
                Items[idx] = updated;
                return Task.FromResult(Result.Success(new SavedQuotationDto(updated.Id, updated.Folio, updated.FolioDisplay, updated.Total, updated.Items.Count, true)));
            }

            var folio = _nextFolio++;
            var id = Guid.CreateVersion7();
            var lines = command.Items.Select(i => new QuotationDetailItemDto(
                Guid.CreateVersion7(), i.ProductId, "Prod", null, "pz", i.Quantity,
                i.CustomUnitPrice ?? 20m, i.CustomUnitPrice, false, i.DiscountPercent, 0m, null,
                (i.CustomUnitPrice ?? 20m) * i.Quantity, 0m, (i.CustomUnitPrice ?? 20m) * i.Quantity)).ToList();
            var total = lines.Sum(x => x.LineTotal);
            var dto = new QuotationDetailDto(
                id, folio, $"#COT{folio:D4}", QuotationStatus.Pending, utcNow, utcNow, null,
                command.CustomerId, command.CustomerId.HasValue ? "Cliente Demo" : null,
                command.UserNameSnapshot, command.Notes, total, 0m, 0m, total, null, null, lines);
            Items.Add(dto);
            return Task.FromResult(Result.Success(new SavedQuotationDto(id, folio, dto.FolioDisplay, total, lines.Count, false)));
        }

        public Task<PagedResult<QuotationListItemDto>> GetQuotationsPageAsync(
            QuotationStatus status,
            PageRequest pageRequest,
            string? searchText = null,
            DateTimeOffset? fromUtc = null,
            DateTimeOffset? toUtc = null,
            CancellationToken cancellationToken = default)
        {
            var filtered = Items
                .Where(q => q.Status == status)
                .Select(q => new QuotationListItemDto(
                    q.Id, q.Folio, q.FolioDisplay, q.Status, q.CreatedAtUtc, q.UpdatedAtUtc, q.CompletedAtUtc,
                    q.CustomerName, q.UserName, q.Items.Count, q.Total, q.ConvertedSaleId, q.ConvertedSaleFolio))
                .ToList();
            return Task.FromResult(new PagedResult<QuotationListItemDto>(filtered, filtered.Count, 1, pageRequest.PageSize));
        }

        public Task<QuotationDetailDto?> GetQuotationDetailAsync(Guid quotationId, CancellationToken cancellationToken = default)
            => Task.FromResult(Items.FirstOrDefault(q => q.Id == quotationId));

        public Task<QuotationForPosDto?> GetQuotationForPosAsync(Guid quotationId, CancellationToken cancellationToken = default)
            => Task.FromResult(ForPosProvider?.Invoke(quotationId));

        public Task<Result> DeletePendingQuotationAsync(Guid quotationId, CancellationToken cancellationToken = default)
        {
            Items.RemoveAll(q => q.Id == quotationId && q.Status == QuotationStatus.Pending);
            return Task.FromResult(Result.Success());
        }
    }

    private sealed class CapturingPrintWorkflow : ITicketPrintWorkflowService
    {
        public TicketPreviewViewModel PreviewModal => throw new NotSupportedException();

        public List<Guid> PrintedQuotations { get; } = [];

        public Task PrintOrPreviewSaleAsync(Guid saleId, bool isReprint = false, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task PrintOrPreviewSaleAsync(DinaryPOS.Application.Features.Reports.GetSaleDetail.SaleDetailDto detail, bool isReprint = false, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task PrintOrPreviewQuotationAsync(Guid quotationId, CancellationToken cancellationToken = default)
        {
            PrintedQuotations.Add(quotationId);
            return Task.CompletedTask;
        }
        public Task PrintOrPreviewQuotationAsync(QuotationDetailDto detail, CancellationToken cancellationToken = default)
        {
            PrintedQuotations.Add(detail.Id);
            return Task.CompletedTask;
        }
        public Task PrintOrPreviewCashCutAsync(DinaryPOS.Application.Features.CashRegister.CashRegisterCutDetailDto cutDetail, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task PrintOrPreviewCashMovementAsync(DinaryPOS.Application.Features.CashRegister.CashRegisterMovementDto movement, string shiftFolioDisplay, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task PrintOrPreviewTestAsync(PrintingPreferences? overridePreferences = null, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    [Fact]
    public async Task PosViewModel_SaveQuotationWithoutOpenShift_ClearsCartAndPrintsWhenToggleEnabled()
    {
        var saleRepo = new FakeSaleRepository();
        var cashRepo = new FakeCashRegisterRepository(); // NO open shift!
        var quotationRepo = new FakeQuotationRepository();
        var printWorkflow = new CapturingPrintWorkflow();
        var toast = new FakeToastService();

        var groupId = Guid.CreateVersion7();
        saleRepo.Groups.Add(new SalesGroupLookupDto(groupId, "Favoritos", "#F59E0B", true));
        var product = new PosProductDto(Guid.CreateVersion7(), "Huevo", "75010002", "kg", 10m, 48m, null, null, null, null, null);
        saleRepo.Catalog.Add((product, new HashSet<Guid> { groupId }));

        var vm = new PosViewModel(
            new PosSessionState(),
            new GetPosCatalogHandler(saleRepo, new FakeProductImageStorage()),
            new CompleteSaleHandler(saleRepo, TimeProvider.System),
            new PosCustomersHandler(new FakeCustomerRepository(), TimeProvider.System),
            new GetActiveCashRegisterHandler(cashRepo),
            new OpenCashRegisterHandler(cashRepo, TimeProvider.System),
            new DepositCashHandler(cashRepo, TimeProvider.System),
            new WithdrawCashHandler(cashRepo, TimeProvider.System),
            new CloseCashRegisterHandler(cashRepo, TimeProvider.System),
            new GetCashRegisterCutDetailHandler(cashRepo),
            new GetUnpaidPurchasesForCashHandler(cashRepo),
            new GetExpenseCategoriesHandler(new FakeCashExpenseCategoryRepository()),
            toast,
            ticketPrintWorkflow: printWorkflow,
            saveQuotation: new SaveQuotationHandler(quotationRepo),
            getQuotationForPos: new GetQuotationForPosHandler(quotationRepo));

        await vm.LoadGroupCatalogAsyncForTest();
        vm.ActiveTicket!.AddOrIncrement(product, 1m);

        vm.PrintTicketOnSale = true;
        vm.OpenQuotationModalCommand.Execute(null);
        Assert.True(vm.IsQuotationModalOpen);
        vm.QuotationNotesInput = "Pasa mañana";

        await vm.ConfirmSaveQuotationCommand.ExecuteAsync(null);

        Assert.False(vm.IsQuotationModalOpen);
        Assert.True(vm.ActiveTicket.IsEmpty);
        var saved = Assert.Single(quotationRepo.Items);
        Assert.Equal("#COT0001", saved.FolioDisplay);
        Assert.Equal("Pasa mañana", saved.Notes);
        Assert.Single(printWorkflow.PrintedQuotations, saved.Id);
    }

    [Fact]
    public async Task PosViewModel_LoadQuotationAsync_UpdatesCatalogPricesPreservesManualAndAvoidsDuplicateTab()
    {
        var saleRepo = new FakeSaleRepository();
        var cashRepo = new FakeCashRegisterRepository();
        var quotationRepo = new FakeQuotationRepository();
        var toast = new FakeToastService();

        var egg = new PosProductDto(Guid.CreateVersion7(), "Huevo", "75010002", "kg", 10m, 55m, null, null, null, null, null);
        var tortillas = new PosProductDto(Guid.CreateVersion7(), "Tortillas", "75010003", "kg", 10m, 26m, null, null, null, null, null);
        var quotationId = Guid.CreateVersion7();

        quotationRepo.ForPosProvider = id => id == quotationId
            ? new QuotationForPosDto(
                id,
                3,
                "#COT0003",
                SavedTotal: 68m, // old price was egg 48 + tortillas custom 20 = 68
                Customer: null,
                Notes: "Nota editada",
                ActiveLines:
                [
                    new QuotationForPosLineDto(egg, 1m, CustomUnitPrice: null, DiscountPercent: null),
                    new QuotationForPosLineDto(tortillas, 1m, CustomUnitPrice: 20m, DiscountPercent: null),
                ],
                InactiveProductNames: ["Pan borrado"])
            : null;

        var vm = new PosViewModel(
            new PosSessionState(),
            new GetPosCatalogHandler(saleRepo, new FakeProductImageStorage()),
            new CompleteSaleHandler(saleRepo, TimeProvider.System),
            new PosCustomersHandler(new FakeCustomerRepository(), TimeProvider.System),
            new GetActiveCashRegisterHandler(cashRepo),
            new OpenCashRegisterHandler(cashRepo, TimeProvider.System),
            new DepositCashHandler(cashRepo, TimeProvider.System),
            new WithdrawCashHandler(cashRepo, TimeProvider.System),
            new CloseCashRegisterHandler(cashRepo, TimeProvider.System),
            new GetCashRegisterCutDetailHandler(cashRepo),
            new GetUnpaidPurchasesForCashHandler(cashRepo),
            new GetExpenseCategoriesHandler(new FakeCashExpenseCategoryRepository()),
            toast,
            saveQuotation: new SaveQuotationHandler(quotationRepo),
            getQuotationForPos: new GetQuotationForPosHandler(quotationRepo));

        var loaded = await vm.LoadQuotationAsync(quotationId, openPaymentImmediately: false);
        Assert.True(loaded);
        Assert.True(vm.ActiveTicket!.IsEditingQuotation);
        Assert.Equal("Cot. #COT0003", vm.ActiveTicket.Title);
        Assert.Equal("Guardar cotización", vm.ActiveTicket.SaveQuotationButtonText);
        // Live egg price (55) + manual tortillas (20) = 75
        Assert.Equal(75m, vm.ActiveTicket.Total);
        Assert.Contains("Pan borrado", toast.Message, StringComparison.Ordinal);

        // Reloading same quotation focuses existing tab instead of duplicating
        var countBefore = vm.Tickets.Count;
        await vm.LoadQuotationAsync(quotationId, openPaymentImmediately: false);
        Assert.Equal(countBefore, vm.Tickets.Count);
    }

    [Fact]
    public async Task PendingQuotationsViewModel_ListsDeletesAndRaisesEditAndChargeEvents()
    {
        var quotationRepo = new FakeQuotationRepository();
        var saveHandler = new SaveQuotationHandler(quotationRepo);
        var saved = await saveHandler.HandleAsync(new SaveQuotationRequest(
            Items: [new SaveQuotationItemRequest(Guid.CreateVersion7(), 2m)]));

        var vm = new PendingQuotationsViewModel(
            new GetQuotationsHandler(quotationRepo),
            new GetQuotationDetailHandler(quotationRepo),
            new DeleteQuotationHandler(quotationRepo),
            new FakeToastService());

        Guid? editedId = null;
        Guid? chargedId = null;
        vm.EditRequested += (_, id) => editedId = id;
        vm.ChargeRequested += (_, id) => chargedId = id;

        await vm.LoadAsync();
        var row = Assert.Single(vm.Rows);

        await row.EditCommand.ExecuteAsync(null);
        await row.ChargeCommand.ExecuteAsync(null);
        Assert.Equal(saved.Value.Id, editedId);
        Assert.Equal(saved.Value.Id, chargedId);

        row.RequestDeleteCommand.Execute(null);
        Assert.True(vm.IsDeleteConfirmOpen);
        await vm.ConfirmDeleteCommand.ExecuteAsync(null);
        Assert.Empty(vm.Rows);
    }
}
