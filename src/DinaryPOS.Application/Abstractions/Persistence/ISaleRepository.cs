using DinaryPOS.Application.Features.Reports.GetSalesReport;
using DinaryPOS.Application.Features.Sales.GetPosCatalog;
using DinaryPOS.Domain.Inventory;
using DinaryPOS.Domain.Sales;

namespace DinaryPOS.Application.Abstractions.Persistence;

public interface ISaleRepository
{
    Task<PosCatalogDto> GetPosCatalogAsync(
        string? searchText = null,
        Guid? salesGroupId = null,
        CancellationToken cancellationToken = default);

    Task<PosProductDto?> FindActiveProductByBarcodeAsync(
        string barcode,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<Guid, Product>> GetProductsForSaleAsync(
        IReadOnlyCollection<Guid> productIds,
        CancellationToken cancellationToken = default);

    Task<long> GetNextFolioAsync(CancellationToken cancellationToken = default);

    Task SaveSaleAndDeductStockAsync(
        Sale sale,
        IReadOnlyDictionary<Guid, decimal> stockDeductions,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<SaleReportRowDto>> GetSalesReportAsync(
        SalesReportFilter filter,
        CancellationToken cancellationToken = default);

    Task<SaleDetailDto?> GetSaleDetailAsync(
        Guid saleId,
        CancellationToken cancellationToken = default);
}
