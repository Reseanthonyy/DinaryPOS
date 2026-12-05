using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Features.Inventory.GetInventoryLookups;
using DinaryPOS.Application.Features.Inventory.GetProductById;
using DinaryPOS.Application.Features.Inventory.QuickCreateLookup;
using DinaryPOS.Application.Features.Inventory.SaveProduct;
using DinaryPOS.Desktop.Common;
using DinaryPOS.Desktop.Services;

namespace DinaryPOS.Desktop.Features.Inventory;

public sealed partial class ProductEditorViewModel : ViewModelBase
{
    private const int GeneralTabIndex = 0;
    private const int OptionalTabIndex = 1;

    private static readonly LookupItemDto NoneCategory = new(Guid.Empty, "Sin categoría");
    private static readonly LookupItemDto NoneSupplier = new(Guid.Empty, "Sin proveedor");

    private static readonly HashSet<string> OptionalTabErrorCodes = new(StringComparer.Ordinal)
    {
        "Product.InvalidMinStock",
        "Product.InvalidMaxStock",
        "Product.MaxBelowMin",
        "Product.IncompleteWholesale",
        "Product.InvalidWholesaleQuantity",
        "Product.InvalidWholesalePrice",
        "Product.InvalidTaxRate",
    };

    private readonly SaveProductHandler _saveProduct;
    private readonly QuickCreateLookupHandler _quickCreateLookup;
    private readonly IImagePickerService _imagePicker;
    private readonly Func<Task> _onSavedAsync;
    private readonly Action _onClosed;

    private Guid? _editingProductId;
    private string? _pendingSourceImagePath;
    private bool _removeExistingImage;

    [ObservableProperty]
    private int _selectedTabIndex = GeneralTabIndex;

    [ObservableProperty]
    private string _formTitle = "Nuevo producto";

    [ObservableProperty]
    private string _name = string.Empty;

    [ObservableProperty]
    private string _description = string.Empty;

    [ObservableProperty]
    private string _locationReference = string.Empty;

    [ObservableProperty]
    private string _barcode = string.Empty;

    [ObservableProperty]
    private string _currentStockText = "0";

    [ObservableProperty]
    private string _minStockText = string.Empty;

    [ObservableProperty]
    private string _maxStockText = string.Empty;

    [ObservableProperty]
    private UnitLookupDto? _selectedUnit;

    [ObservableProperty]
    private LookupItemDto? _selectedCategory;

    [ObservableProperty]
    private LookupItemDto? _selectedSupplier;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PricingSummaryText))]
    private string _purchasePriceText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PricingSummaryText))]
    private string _salePriceText = string.Empty;

    [ObservableProperty]
    private string _wholesaleMinQuantityText = string.Empty;

    [ObservableProperty]
    private string _wholesalePriceText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PricingSummaryText))]
    private bool _isTaxEnabled;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PricingSummaryText))]
    private string _taxRateText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasImagePreview))]
    private string? _imagePreviewPath;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string? _errorMessage;

    [ObservableProperty]
    private bool _isSaving;

    // Inline quick-create inputs
    [ObservableProperty]
    private bool _isAddingCategory;

    [ObservableProperty]
    private string _newCategoryName = string.Empty;

    [ObservableProperty]
    private bool _isAddingSupplier;

    [ObservableProperty]
    private string _newSupplierName = string.Empty;

    [ObservableProperty]
    private string _newSalesGroupName = string.Empty;

    public ProductEditorViewModel(
        SaveProductHandler saveProduct,
        QuickCreateLookupHandler quickCreateLookup,
        IImagePickerService imagePicker,
        Func<Task> onSavedAsync,
        Action onClosed)
    {
        _saveProduct = saveProduct;
        _quickCreateLookup = quickCreateLookup;
        _imagePicker = imagePicker;
        _onSavedAsync = onSavedAsync;
        _onClosed = onClosed;
    }

    public static string CloseIconData => AppIcons.Close;

    public bool IsEditMode => _editingProductId.HasValue;

    public static string ImageIconData => AppIcons.Image;

    public static string PlusIconData => AppIcons.Plus;

    public ObservableCollection<UnitLookupDto> Units { get; } = [];

    public ObservableCollection<LookupItemDto> Categories { get; } = [];

    public ObservableCollection<LookupItemDto> Suppliers { get; } = [];

    public ObservableCollection<SalesGroupSelectionItem> SalesGroups { get; } = [];

    public bool HasImagePreview => !string.IsNullOrWhiteSpace(ImagePreviewPath);

    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);

    public string PricingSummaryText
    {
        get
        {
            if (!TryParseDecimal(SalePriceText, out var salePrice) || salePrice < 0m)
            {
                return "Captura el precio de venta para calcular margen y precio final.";
            }

            var taxRate = IsTaxEnabled && TryParseDecimal(TaxRateText, out var parsedTax) && parsedTax > 0m
                ? parsedTax
                : 0m;

            var finalPrice = Math.Round(salePrice * (1m + (taxRate / 100m)), 2, MidpointRounding.AwayFromZero);
            var taxPart = taxRate > 0m
                ? $"Con IVA (+{taxRate:0.##}%): ${finalPrice.ToString("N2", CultureInfo.InvariantCulture)}"
                : $"Precio final: ${finalPrice.ToString("N2", CultureInfo.InvariantCulture)}";

            if (TryParseDecimal(PurchasePriceText, out var cost) && cost > 0m)
            {
                var profit = salePrice - cost;
                var margin = Math.Round((profit / cost) * 100m, 1, MidpointRounding.AwayFromZero);
                return $"{taxPart}  ·  Ganancia: ${profit.ToString("N2", CultureInfo.InvariantCulture)} ({margin:0.#}%)";
            }

            return taxPart;
        }
    }

    partial void OnIsTaxEnabledChanged(bool value)
    {
        if (value && string.IsNullOrWhiteSpace(TaxRateText))
        {
            TaxRateText = "16";
        }
        else if (!value)
        {
            TaxRateText = string.Empty;
        }
    }

    public void LoadForCreate(InventoryLookupsDto lookups)
    {
        _editingProductId = null;
        _pendingSourceImagePath = null;
        _removeExistingImage = false;

        SelectedTabIndex = GeneralTabIndex;
        FormTitle = "Nuevo producto";
        ErrorMessage = null;
        Name = string.Empty;
        Description = string.Empty;
        LocationReference = string.Empty;
        Barcode = string.Empty;
        CurrentStockText = "0";
        MinStockText = string.Empty;
        MaxStockText = string.Empty;
        PurchasePriceText = string.Empty;
        SalePriceText = string.Empty;
        WholesaleMinQuantityText = string.Empty;
        WholesalePriceText = string.Empty;
        IsTaxEnabled = false;
        TaxRateText = string.Empty;
        ImagePreviewPath = null;
        ResetQuickAddFields();

        PopulateLookups(lookups, selectedGroupIds: []);

        SelectedUnit = Units.FirstOrDefault(u => u.IsDefault) ?? Units.FirstOrDefault();
        SelectedCategory = Categories.FirstOrDefault();
        SelectedSupplier = Suppliers.FirstOrDefault();
    }

    public void LoadForEdit(ProductDetailDto detail, InventoryLookupsDto lookups)
    {
        _editingProductId = detail.Id;
        _pendingSourceImagePath = null;
        _removeExistingImage = false;

        SelectedTabIndex = GeneralTabIndex;
        FormTitle = "Editar producto";
        ErrorMessage = null;
        Name = detail.Name;
        Description = detail.Description ?? string.Empty;
        LocationReference = detail.LocationReference ?? string.Empty;
        Barcode = detail.Barcode ?? string.Empty;
        CurrentStockText = FormatDecimal(detail.CurrentStock);
        MinStockText = detail.MinStock.HasValue ? FormatDecimal(detail.MinStock.Value) : string.Empty;
        MaxStockText = detail.MaxStock.HasValue ? FormatDecimal(detail.MaxStock.Value) : string.Empty;
        PurchasePriceText = detail.PurchasePrice.HasValue ? FormatDecimal(detail.PurchasePrice.Value) : string.Empty;
        SalePriceText = FormatDecimal(detail.SalePrice);
        WholesaleMinQuantityText = detail.WholesaleMinQuantity.HasValue ? FormatDecimal(detail.WholesaleMinQuantity.Value) : string.Empty;
        WholesalePriceText = detail.WholesalePrice.HasValue ? FormatDecimal(detail.WholesalePrice.Value) : string.Empty;

        if (detail.TaxRate is > 0m)
        {
            TaxRateText = FormatDecimal(detail.TaxRate.Value);
            IsTaxEnabled = true;
        }
        else
        {
            IsTaxEnabled = false;
            TaxRateText = string.Empty;
        }

        ImagePreviewPath = detail.ImageAbsolutePath;
        ResetQuickAddFields();

        PopulateLookups(lookups, detail.SalesGroupIds);

        SelectedUnit = Units.FirstOrDefault(u => u.Id == detail.UnitOfMeasureId)
            ?? Units.FirstOrDefault(u => u.IsDefault)
            ?? Units.FirstOrDefault();
        SelectedCategory = Categories.FirstOrDefault(c => c.Id == (detail.CategoryId ?? Guid.Empty))
            ?? Categories.FirstOrDefault();
        SelectedSupplier = Suppliers.FirstOrDefault(s => s.Id == (detail.SupplierId ?? Guid.Empty))
            ?? Suppliers.FirstOrDefault();
    }

    [RelayCommand]
    private async Task PickImageAsync()
    {
        var path = await _imagePicker.PickImageFileAsync();
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        _pendingSourceImagePath = path;
        _removeExistingImage = false;
        ImagePreviewPath = path;
    }

    [RelayCommand]
    private void RemoveImage()
    {
        _pendingSourceImagePath = null;
        _removeExistingImage = true;
        ImagePreviewPath = null;
    }

    [RelayCommand]
    private void ToggleAddCategory()
    {
        IsAddingCategory = !IsAddingCategory;
        NewCategoryName = string.Empty;
    }

    [RelayCommand]
    private async Task ConfirmAddCategoryAsync()
    {
        if (string.IsNullOrWhiteSpace(NewCategoryName))
        {
            return;
        }

        var result = await _quickCreateLookup.CreateCategoryAsync(NewCategoryName);
        if (result.IsFailure)
        {
            ErrorMessage = result.Error.Message;
            return;
        }

        ErrorMessage = null;
        Categories.Add(result.Value);
        SelectedCategory = result.Value;
        NewCategoryName = string.Empty;
        IsAddingCategory = false;
    }

    [RelayCommand]
    private void ToggleAddSupplier()
    {
        IsAddingSupplier = !IsAddingSupplier;
        NewSupplierName = string.Empty;
    }

    [RelayCommand]
    private async Task ConfirmAddSupplierAsync()
    {
        if (string.IsNullOrWhiteSpace(NewSupplierName))
        {
            return;
        }

        var result = await _quickCreateLookup.CreateSupplierAsync(NewSupplierName);
        if (result.IsFailure)
        {
            ErrorMessage = result.Error.Message;
            return;
        }

        ErrorMessage = null;
        Suppliers.Add(result.Value);
        SelectedSupplier = result.Value;
        NewSupplierName = string.Empty;
        IsAddingSupplier = false;
    }

    [RelayCommand]
    private async Task AddSalesGroupAsync()
    {
        if (string.IsNullOrWhiteSpace(NewSalesGroupName))
        {
            return;
        }

        var result = await _quickCreateLookup.CreateSalesGroupAsync(NewSalesGroupName);
        if (result.IsFailure)
        {
            ErrorMessage = result.Error.Message;
            return;
        }

        ErrorMessage = null;
        SalesGroups.Add(new SalesGroupSelectionItem
        {
            Id = result.Value.Id,
            Name = result.Value.Name,
            ColorHex = result.Value.ColorHex,
            IsSystem = result.Value.IsSystem,
            IsSelected = true,
        });
        NewSalesGroupName = string.Empty;
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (IsSaving)
        {
            return;
        }

        ErrorMessage = null;

        if (string.IsNullOrWhiteSpace(Name))
        {
            SelectedTabIndex = GeneralTabIndex;
            ErrorMessage = "El nombre del producto es obligatorio.";
            return;
        }

        if (!TryParseOptionalDecimal(PurchasePriceText, out var purchasePrice))
        {
            SelectedTabIndex = GeneralTabIndex;
            ErrorMessage = "El precio de compra debe ser un número válido.";
            return;
        }

        if (!TryParseDecimal(SalePriceText, out var salePrice))
        {
            SelectedTabIndex = GeneralTabIndex;
            ErrorMessage = "El precio de venta debe ser un número válido.";
            return;
        }

        if (!TryParseDecimal(CurrentStockText, out var currentStock))
        {
            SelectedTabIndex = GeneralTabIndex;
            ErrorMessage = "El stock actual debe ser un número válido (admite decimales y negativos).";
            return;
        }

        if (!TryParseOptionalDecimal(MinStockText, out var minStock))
        {
            SelectedTabIndex = OptionalTabIndex;
            ErrorMessage = "El stock mínimo debe ser un número válido.";
            return;
        }

        if (!TryParseOptionalDecimal(MaxStockText, out var maxStock))
        {
            SelectedTabIndex = OptionalTabIndex;
            ErrorMessage = "El stock máximo debe ser un número válido.";
            return;
        }

        if (!TryParseOptionalDecimal(WholesaleMinQuantityText, out var wholesaleQty))
        {
            SelectedTabIndex = OptionalTabIndex;
            ErrorMessage = "La cantidad de mayoreo debe ser un número válido.";
            return;
        }

        if (!TryParseOptionalDecimal(WholesalePriceText, out var wholesalePrice))
        {
            SelectedTabIndex = OptionalTabIndex;
            ErrorMessage = "El precio de mayoreo debe ser un número válido.";
            return;
        }

        decimal? taxRate = null;
        if (IsTaxEnabled)
        {
            if (!TryParseDecimal(TaxRateText, out var parsedTax) || parsedTax <= 0m || parsedTax > 100m)
            {
                SelectedTabIndex = OptionalTabIndex;
                ErrorMessage = "Si activas el IVA, captura un porcentaje válido mayor a 0 y hasta 100.";
                return;
            }

            taxRate = parsedTax;
        }

        var selectedGroupIds = SalesGroups
            .Where(g => g.IsSelected)
            .Select(g => g.Id)
            .ToList();

        var request = new SaveProductRequest(
            Name: Name,
            Description: Description,
            LocationReference: LocationReference,
            Barcode: Barcode,
            CurrentStock: currentStock,
            MinStock: minStock,
            MaxStock: maxStock,
            UnitOfMeasureId: SelectedUnit?.Id ?? Guid.Empty,
            CategoryId: SelectedCategory is { Id: var cid } && cid != Guid.Empty ? cid : null,
            SupplierId: SelectedSupplier is { Id: var sid } && sid != Guid.Empty ? sid : null,
            PurchasePrice: purchasePrice,
            SalePrice: salePrice,
            WholesaleMinQuantity: wholesaleQty,
            WholesalePrice: wholesalePrice,
            TaxRate: taxRate,
            SourceImageFilePath: _pendingSourceImagePath,
            RemoveExistingImage: _removeExistingImage,
            SalesGroupIds: selectedGroupIds);

        IsSaving = true;
        try
        {
            if (_editingProductId.HasValue)
            {
                var updateResult = await _saveProduct.UpdateAsync(_editingProductId.Value, request);
                if (updateResult.IsFailure)
                {
                    FocusTabForErrorCode(updateResult.Error.Code);
                    ErrorMessage = updateResult.Error.Message;
                    return;
                }
            }
            else
            {
                var createResult = await _saveProduct.CreateAsync(request);
                if (createResult.IsFailure)
                {
                    FocusTabForErrorCode(createResult.Error.Code);
                    ErrorMessage = createResult.Error.Message;
                    return;
                }
            }

            await _onSavedAsync();
            _onClosed();
        }
        finally
        {
            IsSaving = false;
        }
    }

    [RelayCommand]
    private void Cancel() => _onClosed();

    private void FocusTabForErrorCode(string? errorCode)
    {
        SelectedTabIndex = errorCode is not null && OptionalTabErrorCodes.Contains(errorCode)
            ? OptionalTabIndex
            : GeneralTabIndex;
    }

    private void PopulateLookups(InventoryLookupsDto lookups, IReadOnlyList<Guid> selectedGroupIds)
    {
        Units.Clear();
        foreach (var unit in lookups.Units)
        {
            Units.Add(unit);
        }

        Categories.Clear();
        Categories.Add(NoneCategory);
        foreach (var cat in lookups.Categories)
        {
            Categories.Add(cat);
        }

        Suppliers.Clear();
        Suppliers.Add(NoneSupplier);
        foreach (var sup in lookups.Suppliers)
        {
            Suppliers.Add(sup);
        }

        var selectedSet = selectedGroupIds.ToHashSet();
        SalesGroups.Clear();
        foreach (var group in lookups.SalesGroups)
        {
            SalesGroups.Add(new SalesGroupSelectionItem
            {
                Id = group.Id,
                Name = group.Name,
                ColorHex = group.ColorHex,
                IsSystem = group.IsSystem,
                IsSelected = selectedSet.Contains(group.Id),
            });
        }
    }

    private void ResetQuickAddFields()
    {
        IsAddingCategory = false;
        NewCategoryName = string.Empty;
        IsAddingSupplier = false;
        NewSupplierName = string.Empty;
        NewSalesGroupName = string.Empty;
    }

    private static bool TryParseDecimal(string? input, out decimal value)
    {
        value = 0m;
        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        var normalized = input.Trim().Replace(',', '.');
        return decimal.TryParse(normalized, NumberStyles.Number, CultureInfo.InvariantCulture, out value);
    }

    private static bool TryParseOptionalDecimal(string? input, out decimal? value)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            value = null;
            return true;
        }

        if (TryParseDecimal(input, out var parsed))
        {
            value = parsed;
            return true;
        }

        value = null;
        return false;
    }

    private static string FormatDecimal(decimal value)
        => value.ToString("0.####", CultureInfo.InvariantCulture);
}
