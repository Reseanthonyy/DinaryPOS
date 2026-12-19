using DinaryPOS.Application.Features.Sales.GetPosCatalog;
using DinaryPOS.Application.Features.Sales.PosCustomers;
using DinaryPOS.Domain.Quotations;

namespace DinaryPOS.Application.Features.Quotations;

public sealed record SaveQuotationItemRequest(
    Guid ProductId,
    decimal Quantity,
    decimal? CustomUnitPrice = null,
    decimal? DiscountPercent = null);

public sealed record SaveQuotationRequest(
    IReadOnlyList<SaveQuotationItemRequest> Items,
    Guid? QuotationId = null,
    Guid? CustomerId = null,
    string? Notes = null,
    Guid? UserId = null,
    string? UserNameSnapshot = null);

public sealed record SaveQuotationCommand(
    IReadOnlyList<SaveQuotationItemRequest> Items,
    Guid? QuotationId,
    Guid? CustomerId,
    string? Notes,
    Guid? UserId,
    string? UserNameSnapshot);

public sealed record SavedQuotationDto(
    Guid Id,
    long Folio,
    string FolioDisplay,
    decimal Total,
    int ItemsCount,
    bool IsUpdate);

public sealed record QuotationListItemDto(
    Guid Id,
    long Folio,
    string FolioDisplay,
    QuotationStatus Status,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    DateTimeOffset? CompletedAtUtc,
    string? CustomerName,
    string? UserName,
    int ItemsCount,
    decimal Total,
    Guid? ConvertedSaleId,
    string? ConvertedSaleFolio);

public sealed record QuotationDetailItemDto(
    Guid Id,
    Guid ProductId,
    string ProductName,
    string? BarcodeSnapshot,
    string UnitSymbol,
    decimal Quantity,
    decimal UnitPrice,
    decimal? CustomUnitPrice,
    bool AppliedWholesale,
    decimal? DiscountPercent,
    decimal DiscountAmount,
    decimal? TaxRate,
    decimal Subtotal,
    decimal TaxAmount,
    decimal LineTotal);

public sealed record QuotationDetailDto(
    Guid Id,
    long Folio,
    string FolioDisplay,
    QuotationStatus Status,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    DateTimeOffset? CompletedAtUtc,
    Guid? CustomerId,
    string? CustomerName,
    string? UserName,
    string? Notes,
    decimal Subtotal,
    decimal DiscountTotal,
    decimal TaxTotal,
    decimal Total,
    Guid? ConvertedSaleId,
    string? ConvertedSaleFolio,
    IReadOnlyList<QuotationDetailItemDto> Items);

public sealed record QuotationForPosLineDto(
    PosProductDto Product,
    decimal Quantity,
    decimal? CustomUnitPrice,
    decimal? DiscountPercent);

public sealed record QuotationForPosDto(
    Guid Id,
    long Folio,
    string FolioDisplay,
    decimal SavedTotal,
    CustomerLookupDto? Customer,
    string? Notes,
    IReadOnlyList<QuotationForPosLineDto> ActiveLines,
    IReadOnlyList<string> InactiveProductNames);
