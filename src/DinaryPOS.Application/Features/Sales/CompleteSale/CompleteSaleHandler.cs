using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Sales;

namespace DinaryPOS.Application.Features.Sales.CompleteSale;

public sealed record CompleteSaleItemRequest(
    Guid ProductId,
    decimal Quantity);

public sealed record CompleteSaleRequest(
    IReadOnlyList<CompleteSaleItemRequest> Items,
    decimal CashAmount,
    decimal CardAmount,
    decimal TransferAmount);

public sealed record CompletedSaleDto(
    Guid SaleId,
    long Folio,
    string FolioDisplay,
    decimal Total,
    decimal ChangeAmount,
    PaymentMethod PaymentMethod);

public sealed class CompleteSaleHandler
{
    private readonly ISaleRepository _repository;
    private readonly TimeProvider _timeProvider;

    public CompleteSaleHandler(
        ISaleRepository repository,
        TimeProvider timeProvider)
    {
        _repository = repository;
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

        // Consolidate duplicate product lines if any
        var consolidated = request.Items
            .GroupBy(i => i.ProductId)
            .Select(g => (ProductId: g.Key, Quantity: g.Sum(x => x.Quantity)))
            .ToList();

        var productIds = consolidated.Select(c => c.ProductId).ToList();
        var productsById = await _repository.GetProductsForSaleAsync(productIds, cancellationToken);

        var drafts = new List<SaleItemDraft>(consolidated.Count);
        var deductions = new Dictionary<Guid, decimal>(consolidated.Count);

        foreach (var (productId, quantity) in consolidated)
        {
            if (!productsById.TryGetValue(productId, out var product))
            {
                return Result.Failure<CompletedSaleDto>(
                    DomainError.NotFound(
                        "Sale.ProductNotFound",
                        "Uno de los productos del ticket ya no existe en el catálogo."));
            }

            var effectivePrice = product.GetEffectiveUnitPrice(quantity);
            var appliedWholesale = product.HasWholesale && quantity >= product.WholesaleMinQuantity!.Value;

            drafts.Add(new SaleItemDraft(
                ProductId: product.Id,
                ProductName: product.Name,
                BarcodeSnapshot: product.Barcode,
                UnitSymbol: product.UnitOfMeasure?.Symbol ?? "pz",
                Quantity: quantity,
                UnitPrice: effectivePrice,
                PurchasePriceSnapshot: product.PurchasePrice,
                AppliedWholesale: appliedWholesale,
                TaxRate: product.TaxRate));

            deductions[product.Id] = quantity;
        }

        var now = _timeProvider.GetUtcNow();
        var nextFolio = await _repository.GetNextFolioAsync(cancellationToken);

        var saleResult = Sale.Create(
            folio: nextFolio,
            soldAtUtc: now,
            itemDrafts: drafts,
            cashAmount: request.CashAmount,
            cardAmount: request.CardAmount,
            transferAmount: request.TransferAmount);

        if (saleResult.IsFailure)
        {
            return Result.Failure<CompletedSaleDto>(saleResult.Error);
        }

        var sale = saleResult.Value;
        await _repository.SaveSaleAndDeductStockAsync(sale, deductions, now, cancellationToken);

        return Result.Success(new CompletedSaleDto(
            SaleId: sale.Id,
            Folio: sale.Folio,
            FolioDisplay: sale.FolioDisplay,
            Total: sale.Total,
            ChangeAmount: sale.ChangeAmount,
            PaymentMethod: sale.PaymentMethod));
    }
}
