using System.Globalization;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Features.Inventory.GetProducts;
using DinaryPOS.Desktop.Common;

namespace DinaryPOS.Desktop.Features.Inventory;

public sealed partial class ProductRowViewModel
{
    private readonly Action<ProductRowViewModel> _onEdit;
    private readonly Action<ProductRowViewModel> _onAdjustStock;
    private readonly Action<ProductRowViewModel> _onToggleActive;

    public ProductRowViewModel(
        ProductListItemDto dto,
        Action<ProductRowViewModel> onEdit,
        Action<ProductRowViewModel> onAdjustStock,
        Action<ProductRowViewModel> onToggleActive)
    {
        Dto = dto;
        _onEdit = onEdit;
        _onAdjustStock = onAdjustStock;
        _onToggleActive = onToggleActive;
    }

    public static string StockAdjustIconData => AppIcons.StockAdjust;

    public static string EditIconData => AppIcons.Edit;

    public static string DeleteIconData => AppIcons.Delete;

    public static string RestoreIconData => AppIcons.Restore;

    public ProductListItemDto Dto { get; }

    public Guid Id => Dto.Id;

    public string Name => Dto.Name;

    public string Initial => string.IsNullOrWhiteSpace(Dto.Name)
        ? "?"
        : Dto.Name.Trim()[0].ToString().ToUpperInvariant();

    public string? ImageAbsolutePath => Dto.ImageAbsolutePath;

    public bool HasImage => !string.IsNullOrWhiteSpace(Dto.ImageAbsolutePath);

    public bool ShowFallbackInitial => !HasImage;

    public string? Barcode => Dto.Barcode;

    public bool HasBarcode => !string.IsNullOrWhiteSpace(Dto.Barcode);

    public string? LocationReference => Dto.LocationReference;

    public bool HasLocationReference => !string.IsNullOrWhiteSpace(Dto.LocationReference);

    public string CategoryDisplay => string.IsNullOrWhiteSpace(Dto.CategoryName)
        ? "Sin categoría"
        : Dto.CategoryName;

    public string? SupplierName => Dto.SupplierName;

    public bool HasSupplier => !string.IsNullOrWhiteSpace(Dto.SupplierName);

    public string StockText => $"{FormatNumber(Dto.CurrentStock)} {Dto.UnitSymbol}";

    public string? MinMaxStockText
    {
        get
        {
            if (Dto.MinStock.HasValue && Dto.MaxStock.HasValue)
            {
                return $"Mín {FormatNumber(Dto.MinStock.Value)} · Máx {FormatNumber(Dto.MaxStock.Value)}";
            }

            if (Dto.MinStock.HasValue)
            {
                return $"Mín {FormatNumber(Dto.MinStock.Value)}";
            }

            if (Dto.MaxStock.HasValue)
            {
                return $"Máx {FormatNumber(Dto.MaxStock.Value)}";
            }

            return null;
        }
    }

    public bool HasMinMaxStock => !string.IsNullOrWhiteSpace(MinMaxStockText);

    public bool IsNegativeStock => Dto.CurrentStock < 0m;

    public bool IsLowStock => Dto.IsLowStock && !IsNegativeStock;

    public bool IsHealthyStock => !IsNegativeStock && !IsLowStock;

    public string SalePriceText => $"${Dto.SalePrice.ToString("N2", CultureInfo.InvariantCulture)}";

    public string? TaxBadgeText => Dto.TaxRate is > 0m
        ? $"+{FormatNumber(Dto.TaxRate.Value)}% IVA (${Dto.SalePriceWithTax.ToString("N2", CultureInfo.InvariantCulture)})"
        : null;

    public bool HasTax => !string.IsNullOrWhiteSpace(TaxBadgeText);

    public string? WholesaleBadgeText => Dto.WholesaleMinQuantity.HasValue && Dto.WholesalePrice.HasValue
        ? $"Mayoreo {FormatNumber(Dto.WholesaleMinQuantity.Value)}+ → ${Dto.WholesalePrice.Value.ToString("N2", CultureInfo.InvariantCulture)}"
        : null;

    public bool HasWholesale => !string.IsNullOrWhiteSpace(WholesaleBadgeText);

    public bool IsActive => Dto.IsActive;

    public bool IsInactive => !Dto.IsActive;

    public string ToggleActiveLabel => Dto.IsActive ? "Eliminar" : "Restaurar";

    public IReadOnlyList<string> SalesGroupNames => Dto.SalesGroupNames;

    public bool HasSalesGroups => Dto.SalesGroupNames.Count > 0;

    [RelayCommand]
    private void Edit() => _onEdit(this);

    [RelayCommand]
    private void AdjustStock() => _onAdjustStock(this);

    [RelayCommand]
    private void ToggleActive() => _onToggleActive(this);

    private static string FormatNumber(decimal value)
        => value.ToString("0.####", CultureInfo.InvariantCulture);
}
