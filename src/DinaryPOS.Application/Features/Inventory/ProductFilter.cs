namespace DinaryPOS.Application.Features.Inventory;

public enum ProductStatusFilter
{
    ActiveOnly = 0,
    InactiveOnly = 1,
    All = 2,
    LowStockOnly = 3,
}

public sealed record ProductFilter(
    string? SearchText = null,
    ProductStatusFilter Status = ProductStatusFilter.ActiveOnly,
    Guid? CategoryId = null,
    Guid? SalesGroupId = null);
