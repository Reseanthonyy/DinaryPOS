using System.Globalization;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Features.Inventory.GetProducts;
using DinaryPOS.Desktop.Common;

namespace DinaryPOS.Desktop.Features.Inventory;

public sealed partial class ProductRowViewModel
{
    private readonly Action<ProductRowViewModel> _onEdit;
    private readonly Action<ProductRowViewModel> _onAdjustStock;
    private readonly Action<ProductRowViewModel> _onDelete;

    public ProductRowViewModel(
        ProductListItemDto dto,
        Action<ProductRowViewModel> onEdit,
        Action<ProductRowViewModel> onAdjustStock,
        Action<ProductRowViewModel> onDelete)
    {
        Dto = dto;
        _onEdit = onEdit;
        _onAdjustStock = onAdjustStock;
        _onDelete = onDelete;
    }

    public static string StockAdjustIconData => AppIcons.StockAdjust;

    public static string EditIconData => AppIcons.Edit;

    public static string DeleteIconData => AppIcons.Delete;

    public ProductListItemDto Dto { get; }

    public Guid Id => Dto.Id;

    public string Name => Dto.Name;

    public string Initial => string.IsNullOrWhiteSpace(Dto.Name)
        ? "?"
        : Dto.Name.Trim()[0].ToString().ToUpperInvariant();

    public string? ImageAbsolutePath => Dto.ImageAbsolutePath;

    public bool HasImage => !string.IsNullOrWhiteSpace(Dto.ImageAbsolutePath);

    public bool ShowFallbackInitial => !HasImage;

    public string BarcodeDisplay => string.IsNullOrWhiteSpace(Dto.Barcode)
        ? "—"
        : Dto.Barcode;

    public string ReferenceDisplay => string.IsNullOrWhiteSpace(Dto.LocationReference)
        ? "—"
        : Dto.LocationReference;

    public string? CategoryName => Dto.CategoryName;

    public bool HasCategory => !string.IsNullOrWhiteSpace(Dto.CategoryName);

    public string SupplierDisplay => string.IsNullOrWhiteSpace(Dto.SupplierName)
        ? "—"
        : Dto.SupplierName;

    public string PurchasePriceText => Dto.PurchasePrice.HasValue
        ? $"${Dto.PurchasePrice.Value.ToString("N2", CultureInfo.InvariantCulture)}"
        : "—";

    public string SalePriceText => $"${Dto.SalePrice.ToString("N2", CultureInfo.InvariantCulture)}";

    public string? TaxBadgeText => Dto.TaxRate is > 0m
        ? $"+{FormatNumber(Dto.TaxRate.Value)}% IVA (${Dto.SalePriceWithTax.ToString("N2", CultureInfo.InvariantCulture)})"
        : null;

    public bool HasTax => !string.IsNullOrWhiteSpace(TaxBadgeText);

    public string? WholesaleBadgeText => Dto.WholesaleMinQuantity.HasValue && Dto.WholesalePrice.HasValue
        ? $"May. {FormatNumber(Dto.WholesaleMinQuantity.Value)}+ → ${Dto.WholesalePrice.Value.ToString("N2", CultureInfo.InvariantCulture)}"
        : null;

    public bool HasWholesale => !string.IsNullOrWhiteSpace(WholesaleBadgeText);

    public string MinStockDisplay => Dto.MinStock.HasValue
        ? $"{FormatNumber(Dto.MinStock.Value)} {Dto.UnitSymbol}"
        : "—";

    public string StockText => $"{FormatNumber(Dto.CurrentStock)} {Dto.UnitSymbol}";

    public bool IsNegativeStock => Dto.CurrentStock < 0m;

    public bool IsLowStock => Dto.IsLowStock && !IsNegativeStock;

    public bool IsHealthyStock => !IsNegativeStock && !IsLowStock;

    public IReadOnlyList<string> SalesGroupNames => Dto.SalesGroupNames;

    public bool HasSalesGroups => Dto.SalesGroupNames.Count > 0;

    [RelayCommand]
    private void Edit() => _onEdit(this);

    [RelayCommand]
    private void AdjustStock() => _onAdjustStock(this);

    [RelayCommand]
    private void Delete() => _onDelete(this);

    private static string FormatNumber(decimal value)
        => value.ToString("0.####", CultureInfo.InvariantCulture);
}
