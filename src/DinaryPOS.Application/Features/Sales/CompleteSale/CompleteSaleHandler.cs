using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Sales;

namespace DinaryPOS.Application.Features.Sales.CompleteSale;

public sealed record CompleteSaleItemRequest(
    Guid ProductId,
    decimal Quantity,
    decimal? CustomUnitPrice = null,
    decimal? DiscountPercent = null);

public sealed record CompleteSaleRequest(
    IReadOnlyList<CompleteSaleItemRequest> Items,
    decimal CashAmount,
    decimal CardAmount,
    decimal TransferAmount,
    decimal TicketDiscountAmount = 0m,
    decimal TipAmount = 0m,
    decimal BankCommissionAmount = 0m,
    Guid? CustomerId = null,
    string? Notes = null);

public sealed record CompletedSaleDto(
    Guid SaleId,
    long Folio,
    string FolioDisplay,
    decimal Total,
    decimal ChangeAmount,
    PaymentMethod PaymentMethod);

public sealed class CompleteSaleHandler
{
    private readonly ISaleRepository _saleRepository;
    private readonly ICustomerRepository _customerRepository;
    private readonly TimeProvider _timeProvider;

    public CompleteSaleHandler(
        ISaleRepository saleRepository,
        ICustomerRepository customerRepository,
        TimeProvider timeProvider)
    {
        _saleRepository = saleRepository;
        _customerRepository = customerRepository;
        _timeProvider = timeProvider;
    }

    public async Task<Result<CompletedSaleDto>> HandleAsync(
        CompleteSaleRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.Items is null || request.Items.Count == 0)
        {
            return Result.Failure<CompletedSaleDto>(
                DomainError.Validation("Sale.EmptyItems", "Agrega al menos un producto antes de cobrar."));
        }

        var productIds = request.Items.Select(i => i.ProductId).Distinct().ToList();
        var productsById = await _saleRepository.GetProductsForSaleAsync(productIds, cancellationToken);

        var drafts = new List<SaleItemDraft>(request.Items.Count);
        var deductions = new Dictionary<Guid, decimal>();

        foreach (var item in request.Items)
        {
            if (!productsById.TryGetValue(item.ProductId, out var product))
            {
                return Result.Failure<CompletedSaleDto>(
                    DomainError.NotFound(
                        "Sale.ProductNotFound",
                        "Uno de los productos del ticket ya no existe en el catálogo."));
            }

            decimal effectivePrice;
            bool appliedWholesale;
            if (item.CustomUnitPrice.HasValue)
            {
                effectivePrice = item.CustomUnitPrice.Value;
                appliedWholesale = false;
            }
            else
            {
                effectivePrice = product.GetEffectiveUnitPrice(item.Quantity);
                appliedWholesale = product.HasWholesale && item.Quantity >= product.WholesaleMinQuantity!.Value;
            }

            drafts.Add(new SaleItemDraft(
                ProductId: product.Id,
                ProductName: product.Name,
                BarcodeSnapshot: product.Barcode,
                UnitSymbol: product.UnitOfMeasure?.Symbol ?? "pz",
                Quantity: item.Quantity,
                UnitPrice: effectivePrice,
                PurchasePriceSnapshot: product.PurchasePrice,
                AppliedWholesale: appliedWholesale,
                TaxRate: product.TaxRate,
                DiscountPercent: item.DiscountPercent));

            deductions[product.Id] = deductions.GetValueOrDefault(product.Id) + item.Quantity;
        }

        string? customerNameSnapshot = null;
        if (request.CustomerId.HasValue)
        {
            var customer = await _customerRepository.GetByIdAsync(request.CustomerId.Value, cancellationToken);
            if (customer is not null)
            {
                customerNameSnapshot = customer.Name;
            }
        }

        var now = _timeProvider.GetUtcNow();
        var nextFolio = await _saleRepository.GetNextFolioAsync(cancellationToken);

        var saleResult = Sale.Create(
            folio: nextFolio,
            soldAtUtc: now,
            itemDrafts: drafts,
            cashAmount: request.CashAmount,
            cardAmount: request.CardAmount,
            transferAmount: request.TransferAmount,
            ticketDiscountAmount: request.TicketDiscountAmount,
            tipAmount: request.TipAmount,
            bankCommissionAmount: request.BankCommissionAmount,
            customerId: request.CustomerId,
            customerNameSnapshot: customerNameSnapshot,
            notes: request.Notes);

        if (saleResult.IsFailure)
        {
            return Result.Failure<CompletedSaleDto>(saleResult.Error);
        }

        var sale = saleResult.Value;
        await _saleRepository.SaveSaleAndDeductStockAsync(sale, deductions, now, cancellationToken);

        return Result.Success(new CompletedSaleDto(
            SaleId: sale.Id,
            Folio: sale.Folio,
            FolioDisplay: sale.FolioDisplay,
            Total: sale.Total,
            ChangeAmount: sale.ChangeAmount,
            PaymentMethod: sale.PaymentMethod));
    }
}
