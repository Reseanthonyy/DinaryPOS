using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Features.Inventory.GetProducts;
using DinaryPOS.Application.Features.Purchases.GetPurchases;
using DinaryPOS.Application.Features.Purchases.SavePurchase;
using DinaryPOS.Application.Features.Suppliers.GetSuppliers;
using DinaryPOS.Desktop.Common;
using DinaryPOS.Desktop.Services;
using DinaryPOS.Domain.Purchases;

namespace DinaryPOS.Desktop.Features.Purchases;

public sealed record PurchaseSupplierOption(Guid? Id, string Name)
{
    public override string ToString() => Name;
}

public sealed partial class PurchaseCreateViewModel : PageViewModelBase
{
    private readonly GetProductsHandler _getProducts;
    private readonly GetSuppliersHandler _getSuppliers;
    private readonly GetPurchasesHandler _getPurchases;
    private readonly SavePurchaseHandler _savePurchase;
    private readonly IToastService _toast;

    private List<PurchaseProductRowViewModel> _allRows = [];
    private int _loadVersion;
    private bool _suppressDirtyTracking;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HeaderTitle))]
    private Guid? _editingPurchaseId;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HeaderTitle))]
    private string? _editingFolioDisplay;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanFilterBySupplier))]
    [NotifyPropertyChangedFor(nameof(SupplierFilterChipText))]
    private PurchaseSupplierOption? _selectedSupplier;

    [ObservableProperty]
    private bool _filterBySelectedSupplier;

    [ObservableProperty]
    private bool _showOnlyCaptured;

    [ObservableProperty]
    private string _notes = string.Empty;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private bool _averagePurchasePrice = true;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSave))]
    [NotifyPropertyChangedFor(nameof(CanAutoSaveDraft))]
    private bool _isSaving;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanAutoSaveDraft))]
    private bool _hasUnsavedChanges;

    [ObservableProperty]
    private bool _isUnsavedBackConfirmOpen;

    [ObservableProperty]
    private bool _isCompleteWarningOpen;

    [ObservableProperty]
    private string _completeWarningMessage = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanAutoSaveDraft))]
    private int _capturedItemsCount;

    [ObservableProperty]
    private string _summaryText = "0 productos capturados";

    [ObservableProperty]
    private string _totalText = "$0.00";

    // Row helper popover/modal (+8% / +16% / +% and Bonus pieces)
    [ObservableProperty]
    private bool _isRowHelperOpen;

    [ObservableProperty]
    private PurchaseProductRowViewModel? _helperRow;

    [ObservableProperty]
    private string _helperProductName = string.Empty;

    [ObservableProperty]
    private string _helperCostText = "0.00";

    [ObservableProperty]
    private string _helperCustomPercentText = string.Empty;

    [ObservableProperty]
    private string _helperBonusQuantityText = "0";

    [ObservableProperty]
    private bool _helperProrateBonus = true;

    [ObservableProperty]
    private string _helperPreviewText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasHelperError))]
    private string? _helperError;

    public PurchaseCreateViewModel(
        GetProductsHandler getProducts,
        GetSuppliersHandler getSuppliers,
        GetPurchasesHandler getPurchases,
        SavePurchaseHandler savePurchase,
        IToastService toast)
    {
        _getProducts = getProducts;
        _getSuppliers = getSuppliers;
        _getPurchases = getPurchases;
        _savePurchase = savePurchase;
        _toast = toast;
    }

    public override string ModuleKey => "purchases-create";

    public override string Title => "Nueva compra";

    public override string Subtitle => "Captura cantidades, precios y bonificaciones para tu compra.";

    public override string IconData => AppIcons.Purchases;

    public override string StatusLabel => "Activo";

    public string HeaderTitle => EditingPurchaseId.HasValue && !string.IsNullOrWhiteSpace(EditingFolioDisplay)
        ? $"Editar borrador {EditingFolioDisplay}"
        : "Nueva compra";

    public ObservableCollection<PurchaseSupplierOption> SupplierOptions { get; } = [];

    public ObservableCollection<PurchaseProductRowViewModel> VisibleRows { get; } = [];

    public bool CanFilterBySupplier => SelectedSupplier?.Id.HasValue == true;

    public bool HasVisibleRows => VisibleRows.Count > 0;

    public bool IsEmpty => !IsLoading && VisibleRows.Count == 0;

    public bool CanSave => !IsSaving;

    public bool CanAutoSaveDraft => HasUnsavedChanges && CapturedItemsCount > 0 && !IsSaving;

    public bool HasHelperError => !string.IsNullOrWhiteSpace(HelperError);

    public string SupplierFilterChipText => SelectedSupplier?.Id.HasValue == true
        ? $"Solo de {SelectedSupplier.Name}"
        : "Solo de este proveedor";

    public string OnlyCapturedChipText => $"Solo capturados ({CapturedItemsCount})";

    public event EventHandler? BackRequested;

    public event EventHandler<SavedPurchaseDto>? PurchaseSavedAsDraft;

    public event EventHandler<SavedPurchaseDto>? PurchaseCompleted;

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    partial void OnFilterBySelectedSupplierChanged(bool value) => ApplyFilter();

    partial void OnShowOnlyCapturedChanged(bool value) => ApplyFilter();

    partial void OnIsLoadingChanged(bool value) => OnPropertyChanged(nameof(IsEmpty));

    partial void OnSelectedSupplierChanged(PurchaseSupplierOption? value)
    {
        if (value?.Id is null && FilterBySelectedSupplier)
        {
            FilterBySelectedSupplier = false;
        }
        else if (FilterBySelectedSupplier)
        {
            ApplyFilter();
        }

        MarkDirty();
    }

    partial void OnNotesChanged(string value) => MarkDirty();

    partial void OnAveragePurchasePriceChanged(bool value) => MarkDirty();

    partial void OnHelperCostTextChanged(string value) => RefreshHelperPreview();

    partial void OnHelperBonusQuantityTextChanged(string value) => RefreshHelperPreview();

    partial void OnHelperProrateBonusChanged(bool value) => RefreshHelperPreview();

    public Task LoadNewAsync() => LoadFormAsync(null);

    public Task LoadDraftAsync(Guid purchaseId) => LoadFormAsync(purchaseId);

    public override void OnNavigatedTo()
    {
        if (_allRows.Count == 0 && !IsLoading)
        {
            _ = LoadNewAsync();
        }
    }

    private async Task LoadFormAsync(Guid? draftPurchaseId)
    {
        var version = ++_loadVersion;
        IsLoading = true;
        CloseRowHelper();
        IsUnsavedBackConfirmOpen = false;
        IsCompleteWarningOpen = false;

        try
        {
            var productsTask = _getProducts.HandleAsync(new ProductFilter(Status: ProductStatusFilter.ActiveOnly));
            var suppliersTask = _getSuppliers.HandleAsync(new SupplierFilter());
            var draftTask = draftPurchaseId.HasValue
                ? _getPurchases.GetDetailAsync(draftPurchaseId.Value)
                : Task.FromResult<PurchaseDetailDto?>(null);

            await Task.WhenAll(productsTask, suppliersTask, draftTask);

            if (version != _loadVersion)
            {
                return;
            }

            var products = await productsTask;
            var suppliers = await suppliersTask;
            var draft = await draftTask;

            if (draftPurchaseId.HasValue && draft is null)
            {
                _toast.ShowError("No se encontró el borrador seleccionado.");
                BackRequested?.Invoke(this, EventArgs.Empty);
                return;
            }

            _suppressDirtyTracking = true;
            try
            {
                SupplierOptions.Clear();
                var noneOption = new PurchaseSupplierOption(null, "Sin proveedor");
                SupplierOptions.Add(noneOption);
                foreach (var supplier in suppliers)
                {
                    SupplierOptions.Add(new PurchaseSupplierOption(supplier.Id, supplier.Name));
                }

                EditingPurchaseId = draft?.Id;
                EditingFolioDisplay = draft?.FolioDisplay;
                Notes = draft?.Notes ?? string.Empty;
                AveragePurchasePrice = draft?.AveragePurchasePrice ?? true;
                FilterBySelectedSupplier = false;
                ShowOnlyCaptured = draft is not null;
                SearchText = string.Empty;

                SelectedSupplier = draft?.SupplierId is Guid sid
                    ? SupplierOptions.FirstOrDefault(s => s.Id == sid) ?? noneOption
                    : noneOption;

                var draftItemsByProduct = draft?.Items.ToDictionary(i => i.ProductId) ?? [];

                _allRows = new List<PurchaseProductRowViewModel>(products.Count);
                foreach (var product in products)
                {
                    draftItemsByProduct.TryGetValue(product.Id, out var existingItem);
                    _allRows.Add(PurchaseProductRowViewModel.FromCatalogProduct(
                        product,
                        existingItem,
                        onChanged: OnRowEdited,
                        onOpenHelper: OpenRowHelper));
                }

                // Include soft-deleted products that still exist in a saved draft so the user can see and remove them
                if (draft is not null)
                {
                    foreach (var item in draft.Items)
                    {
                        if (_allRows.All(r => r.ProductId != item.ProductId))
                        {
                            _allRows.Add(PurchaseProductRowViewModel.FromDeletedDraftItem(
                                item,
                                onChanged: OnRowEdited,
                                onOpenHelper: OpenRowHelper));
                        }
                    }
                }

                ApplyFilter();
                UpdateSummary();
                HasUnsavedChanges = false;
            }
            finally
            {
                _suppressDirtyTracking = false;
            }
        }
        finally
        {
            if (version == _loadVersion)
            {
                IsLoading = false;
            }
        }
    }

    /// <summary>
    /// Refreshes live stock, new products, deleted products, and suppliers when returning
    /// from POS or Catalog without wiping out captured quantities or edited prices.
    /// </summary>
    public async Task RefreshCatalogPreservingEditsAsync()
    {
        if (IsLoading || IsSaving)
        {
            return;
        }

        var version = ++_loadVersion;
        var productsTask = _getProducts.HandleAsync(new ProductFilter(Status: ProductStatusFilter.ActiveOnly));
        var suppliersTask = _getSuppliers.HandleAsync(new SupplierFilter());
        await Task.WhenAll(productsTask, suppliersTask);

        if (version != _loadVersion)
        {
            return;
        }

        var products = await productsTask;
        var suppliers = await suppliersTask;

        _suppressDirtyTracking = true;
        try
        {
            var selectedSupplierId = SelectedSupplier?.Id;
            SupplierOptions.Clear();
            var noneOption = new PurchaseSupplierOption(null, "Sin proveedor");
            SupplierOptions.Add(noneOption);
            foreach (var supplier in suppliers)
            {
                SupplierOptions.Add(new PurchaseSupplierOption(supplier.Id, supplier.Name));
            }

            SelectedSupplier = selectedSupplierId is Guid sid
                ? SupplierOptions.FirstOrDefault(s => s.Id == sid) ?? noneOption
                : noneOption;

            var activeById = products.ToDictionary(p => p.Id);
            var existingById = _allRows.ToDictionary(r => r.ProductId);

            foreach (var product in products)
            {
                if (existingById.TryGetValue(product.Id, out var row))
                {
                    row.RefreshFromCatalog(product);
                }
                else
                {
                    _allRows.Add(PurchaseProductRowViewModel.FromCatalogProduct(
                        product,
                        existingDraftItem: null,
                        onChanged: OnRowEdited,
                        onOpenHelper: OpenRowHelper));
                }
            }

            for (var i = _allRows.Count - 1; i >= 0; i--)
            {
                var row = _allRows[i];
                if (activeById.ContainsKey(row.ProductId))
                {
                    continue;
                }

                if (row.IsCaptured)
                {
                    row.MarkDeletedFromCatalog();
                }
                else
                {
                    _allRows.RemoveAt(i);
                }
            }

            ApplyFilter();
            UpdateSummary();
        }
        finally
        {
            _suppressDirtyTracking = false;
        }
    }

    public async Task AutoSaveDraftSilentlyAsync()
    {
        if (!CanAutoSaveDraft)
        {
            return;
        }

        var itemsToSave = new List<SavePurchaseItemRequest>();
        foreach (var row in _allRows)
        {
            if (row.TryBuildSaveRequest(out var itemRequest, out _) && itemRequest is not null)
            {
                itemsToSave.Add(itemRequest);
            }
        }

        if (itemsToSave.Count == 0)
        {
            return;
        }

        IsSaving = true;
        try
        {
            var result = await _savePurchase.HandleAsync(new SavePurchaseRequest(
                PurchaseId: EditingPurchaseId,
                SupplierId: SelectedSupplier?.Id,
                Notes: Notes,
                AveragePurchasePrice: AveragePurchasePrice,
                CompleteNow: false,
                Items: itemsToSave));

            if (result.IsSuccess)
            {
                EditingPurchaseId = result.Value.PurchaseId;
                EditingFolioDisplay = result.Value.FolioDisplay;
                HasUnsavedChanges = false;
            }
        }
        finally
        {
            IsSaving = false;
        }
    }

    public bool TryProcessBarcodeScan()
    {
        var code = SearchText.Trim();
        if (string.IsNullOrEmpty(code))
        {
            return false;
        }

        var match = _allRows.FirstOrDefault(r =>
            !r.IsDeletedProduct &&
            !string.IsNullOrWhiteSpace(r.RawBarcode) &&
            string.Equals(r.RawBarcode, code, StringComparison.OrdinalIgnoreCase));

        if (match is null)
        {
            return false;
        }

        match.IncrementQuantityByOne();
        SearchText = string.Empty;
        _toast.ShowSuccess($"+1 a {match.Name} (compra: {match.ParsedQuantityOrZero.ToString("0.####", CultureInfo.InvariantCulture)} {match.UnitSymbol})");
        return true;
    }

    [RelayCommand]
    private void GoBack()
    {
        if (HasUnsavedChanges && CapturedItemsCount > 0)
        {
            IsUnsavedBackConfirmOpen = true;
            return;
        }

        HasUnsavedChanges = false;
        BackRequested?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void CancelLeave() => IsUnsavedBackConfirmOpen = false;

    [RelayCommand]
    private void DiscardAndLeave()
    {
        IsUnsavedBackConfirmOpen = false;
        HasUnsavedChanges = false;
        BackRequested?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private Task SaveDraftAndLeaveAsync()
    {
        IsUnsavedBackConfirmOpen = false;
        return SaveAsync(completeNow: false);
    }

    [RelayCommand]
    private void ToggleFilterBySupplier()
    {
        if (CanFilterBySupplier)
        {
            FilterBySelectedSupplier = !FilterBySelectedSupplier;
        }
    }

    [RelayCommand]
    private void ToggleOnlyCaptured() => ShowOnlyCaptured = !ShowOnlyCaptured;

    [RelayCommand]
    private void OpenRowHelper(PurchaseProductRowViewModel? row)
    {
        if (row is null)
        {
            return;
        }

        HelperRow = row;
        HelperProductName = row.Name;
        HelperCostText = row.UnitCostText;
        HelperCustomPercentText = string.Empty;
        HelperBonusQuantityText = row.BonusQuantity > 0m
            ? row.BonusQuantity.ToString("0.####", CultureInfo.InvariantCulture)
            : "0";
        HelperProrateBonus = row.ProrateBonusIntoCost;
        HelperError = null;
        IsRowHelperOpen = true;
        RefreshHelperPreview();
    }

    [RelayCommand]
    private void ApplyQuickTax(string percentText)
    {
        HelperError = null;
        if (!TryParseNonNegativeDecimal(HelperCostText, out var currentCost))
        {
            HelperError = "Ingresa un precio de compra válido antes de aplicar porcentaje.";
            return;
        }

        if (!TryParseNonNegativeDecimal(percentText, out var pct))
        {
            return;
        }

        var updated = PurchasePricingCalculator.ApplyTaxPercentage(currentCost, pct);
        HelperCostText = updated.ToString("0.00", CultureInfo.InvariantCulture);
    }

    [RelayCommand]
    private void ApplyCustomTax()
    {
        HelperError = null;
        if (!TryParseNonNegativeDecimal(HelperCustomPercentText, out var pct))
        {
            HelperError = "Ingresa un porcentaje válido mayor o igual a cero.";
            return;
        }

        if (!TryParseNonNegativeDecimal(HelperCostText, out var currentCost))
        {
            HelperError = "Ingresa un precio de compra válido antes de aplicar porcentaje.";
            return;
        }

        var updated = PurchasePricingCalculator.ApplyTaxPercentage(currentCost, pct);
        HelperCostText = updated.ToString("0.00", CultureInfo.InvariantCulture);
        HelperCustomPercentText = string.Empty;
    }

    [RelayCommand]
    private void ConfirmRowHelper()
    {
        if (HelperRow is null)
        {
            return;
        }

        HelperError = null;
        if (!TryParseNonNegativeDecimal(HelperCostText, out var unitCost))
        {
            HelperError = "Ingresa un precio de compra válido (0 o mayor).";
            return;
        }

        if (!TryParseNonNegativeDecimal(HelperBonusQuantityText, out var bonusQty))
        {
            HelperError = "Ingresa una cantidad de regalo válida (0 o mayor).";
            return;
        }

        HelperRow.ApplyHelperValues(unitCost, bonusQty, HelperProrateBonus);
        CloseRowHelper();
    }

    [RelayCommand]
    private void CloseRowHelper()
    {
        IsRowHelperOpen = false;
        HelperRow = null;
        HelperError = null;
    }

    [RelayCommand]
    private Task SaveDraftAsync() => SaveAsync(completeNow: false);

    [RelayCommand]
    private Task SaveAndAddStockAsync()
    {
        if (IsSaving)
        {
            return Task.CompletedTask;
        }

        if (!TryCollectValidatedItems(out var itemsToSave))
        {
            return Task.CompletedTask;
        }

        var warnings = BuildPriceWarnings(itemsToSave);
        if (warnings.Count > 0)
        {
            CompleteWarningMessage = string.Join(Environment.NewLine, warnings) +
                $"{Environment.NewLine}{Environment.NewLine}¿Deseas ingresar el stock y guardar la compra de todos modos?";
            IsCompleteWarningOpen = true;
            return Task.CompletedTask;
        }

        return SaveAsync(completeNow: true);
    }

    [RelayCommand]
    private void CancelCompleteWarning() => IsCompleteWarningOpen = false;

    [RelayCommand]
    private Task ConfirmCompleteDespiteWarningAsync()
    {
        IsCompleteWarningOpen = false;
        return SaveAsync(completeNow: true);
    }

    private bool TryCollectValidatedItems(out List<SavePurchaseItemRequest> itemsToSave)
    {
        itemsToSave = [];
        foreach (var row in _allRows)
        {
            if (!row.TryBuildSaveRequest(out var itemRequest, out var errorMessage))
            {
                _toast.ShowError($"{row.Name}: {errorMessage}");
                return false;
            }

            if (itemRequest is not null)
            {
                itemsToSave.Add(itemRequest);
            }
        }

        if (itemsToSave.Count == 0)
        {
            _toast.ShowError("Captura al menos un producto con cantidad o regalo mayor a cero.");
            return false;
        }

        return true;
    }

    private List<string> BuildPriceWarnings(IReadOnlyList<SavePurchaseItemRequest> items)
    {
        var namesById = _allRows.ToDictionary(r => r.ProductId, r => r.Name);
        var alerts = new List<string>();

        foreach (var item in items)
        {
            if (item.Quantity <= 0m)
            {
                continue;
            }

            var name = namesById.GetValueOrDefault(item.ProductId, "Producto");
            if (item.UnitCost == 0m)
            {
                alerts.Add($"• {name}: Precio de compra en $0.00");
            }
            else if (item.UnitCost > item.SalePrice)
            {
                alerts.Add($"• {name}: Precio de compra (${item.UnitCost.ToString("N2", CultureInfo.InvariantCulture)}) mayor al precio de venta (${item.SalePrice.ToString("N2", CultureInfo.InvariantCulture)})");
            }
        }

        const int maxLines = 6;
        if (alerts.Count <= maxLines)
        {
            return alerts;
        }

        var extra = alerts.Count - maxLines;
        var trimmed = alerts.Take(maxLines).ToList();
        trimmed.Add($"• … y {extra} {(extra == 1 ? "producto más" : "productos más")}");
        return trimmed;
    }

    private async Task SaveAsync(bool completeNow)
    {
        if (IsSaving)
        {
            return;
        }

        if (!TryCollectValidatedItems(out var itemsToSave))
        {
            return;
        }

        IsSaving = true;
        try
        {
            var result = await _savePurchase.HandleAsync(new SavePurchaseRequest(
                PurchaseId: EditingPurchaseId,
                SupplierId: SelectedSupplier?.Id,
                Notes: Notes,
                AveragePurchasePrice: AveragePurchasePrice,
                CompleteNow: completeNow,
                Items: itemsToSave));

            if (result.IsFailure)
            {
                _toast.ShowError(result.Error.Message);
                return;
            }

            HasUnsavedChanges = false;
            if (completeNow)
            {
                _toast.ShowSuccess($"Compra {result.Value.FolioDisplay} concluida. Se actualizó el inventario.");
                PurchaseCompleted?.Invoke(this, result.Value);
            }
            else
            {
                _toast.ShowSuccess($"Compra guardada en borrador ({result.Value.FolioDisplay}).");
                PurchaseSavedAsDraft?.Invoke(this, result.Value);
            }
        }
        finally
        {
            IsSaving = false;
        }
    }

    private void OnRowEdited()
    {
        UpdateSummary();
        MarkDirty();
    }

    private void MarkDirty()
    {
        if (!_suppressDirtyTracking)
        {
            HasUnsavedChanges = true;
        }
    }

    private void ApplyFilter()
    {
        var term = SearchText.Trim();
        var supplierFilterId = FilterBySelectedSupplier ? SelectedSupplier?.Id : null;

        IEnumerable<PurchaseProductRowViewModel> query = _allRows;

        if (ShowOnlyCaptured)
        {
            query = query.Where(r => r.IsCaptured);
        }

        if (supplierFilterId.HasValue)
        {
            query = query.Where(r => r.SupplierId == supplierFilterId.Value);
        }

        if (!string.IsNullOrEmpty(term))
        {
            query = query.Where(r =>
                ContainsIgnoreCase(r.Name, term) ||
                ContainsIgnoreCase(r.BarcodeDisplay, term) ||
                ContainsIgnoreCase(r.CategoryName, term) ||
                ContainsIgnoreCase(r.SupplierName, term));
        }

        VisibleRows.Clear();
        foreach (var row in query)
        {
            VisibleRows.Add(row);
        }

        OnPropertyChanged(nameof(HasVisibleRows));
        OnPropertyChanged(nameof(IsEmpty));
    }

    private void UpdateSummary()
    {
        var capturedCount = 0;
        decimal totalUnits = 0m;
        decimal grandTotal = 0m;

        foreach (var row in _allRows)
        {
            if (!row.IsCaptured)
            {
                continue;
            }

            capturedCount++;
            totalUnits += row.TotalReceivedQuantity;
            grandTotal += row.Subtotal;
        }

        CapturedItemsCount = capturedCount;
        TotalText = $"${PurchasePricingCalculator.RoundCurrency(grandTotal).ToString("N2", CultureInfo.InvariantCulture)}";
        SummaryText = capturedCount == 0
            ? "0 productos capturados"
            : $"{capturedCount} {(capturedCount == 1 ? "producto" : "productos")} · {totalUnits.ToString("0.####", CultureInfo.InvariantCulture)} u. a ingresar";
        OnPropertyChanged(nameof(OnlyCapturedChipText));
    }

    private void RefreshHelperPreview()
    {
        if (HelperRow is null)
        {
            HelperPreviewText = string.Empty;
            return;
        }

        var qty = HelperRow.ParsedQuantityOrZero;
        var validCost = TryParseNonNegativeDecimal(HelperCostText, out var cost);
        var validBonus = TryParseNonNegativeDecimal(HelperBonusQuantityText, out var bonus);

        if (!validCost || !validBonus)
        {
            HelperPreviewText = "Captura números válidos para ver la vista previa.";
            return;
        }

        var amounts = PurchasePricingCalculator.CalculateLine(qty, bonus, cost, HelperProrateBonus, 0m);
        HelperPreviewText = $"Entran {amounts.TotalReceivedQuantity.ToString("0.####", CultureInfo.InvariantCulture)} {HelperRow.UnitSymbol} al stock · Costo efectivo: ${amounts.EffectiveUnitCost.ToString("N2", CultureInfo.InvariantCulture)} · Subtotal: ${amounts.Subtotal.ToString("N2", CultureInfo.InvariantCulture)}";
    }

    private static bool TryParseNonNegativeDecimal(string? raw, out decimal value)
    {
        var text = (raw ?? string.Empty).Trim().Replace(',', '.');
        if (string.IsNullOrEmpty(text))
        {
            value = 0m;
            return true;
        }

        if (decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out value) && value >= 0m)
        {
            return true;
        }

        value = 0m;
        return false;
    }

    private static bool ContainsIgnoreCase(string? source, string term)
        => !string.IsNullOrWhiteSpace(source) &&
           source.Contains(term, StringComparison.CurrentCultureIgnoreCase);
}

public sealed partial class PurchaseProductRowViewModel : ObservableObject
{
    private readonly Action _onChanged;
    private readonly Action<PurchaseProductRowViewModel> _onOpenHelper;
    private decimal _catalogPurchasePrice;
    private decimal _catalogSalePrice;

    [ObservableProperty]
    private string _name = string.Empty;

    [ObservableProperty]
    private string _barcodeDisplay = "—";

    [ObservableProperty]
    private string _unitSymbol = "pz";

    [ObservableProperty]
    private string _stockDisplay = "0 pz";

    [ObservableProperty]
    private string _minStockDisplay = "—";

    [ObservableProperty]
    private bool _isDeletedProduct;

    [ObservableProperty]
    private string _quantityText = string.Empty;

    [ObservableProperty]
    private string _unitCostText = "0.00";

    [ObservableProperty]
    private string _salePriceText = "0.00";

    [ObservableProperty]
    private decimal _bonusQuantity;

    [ObservableProperty]
    private bool _prorateBonusIntoCost = true;

    private PurchaseProductRowViewModel(
        Guid productId,
        string name,
        string? barcode,
        string unitSymbol,
        decimal currentStock,
        decimal? minStock,
        Guid? supplierId,
        string? categoryName,
        string? supplierName,
        bool isDeletedProduct,
        decimal initialQuantity,
        decimal initialBonus,
        bool initialProrate,
        decimal initialUnitCost,
        decimal initialSalePrice,
        decimal catalogPurchasePrice,
        decimal catalogSalePrice,
        Action onChanged,
        Action<PurchaseProductRowViewModel> onOpenHelper)
    {
        ProductId = productId;
        _name = name;
        RawBarcode = string.IsNullOrWhiteSpace(barcode) ? null : barcode.Trim();
        _barcodeDisplay = RawBarcode ?? "—";
        _unitSymbol = unitSymbol;
        _stockDisplay = $"{currentStock.ToString("0.####", CultureInfo.InvariantCulture)} {unitSymbol}";
        _minStockDisplay = minStock.HasValue
            ? $"{minStock.Value.ToString("0.####", CultureInfo.InvariantCulture)} {unitSymbol}"
            : "—";
        SupplierId = supplierId;
        CategoryName = categoryName;
        SupplierName = supplierName;
        _isDeletedProduct = isDeletedProduct;
        _catalogPurchasePrice = PurchasePricingCalculator.RoundCurrency(catalogPurchasePrice);
        _catalogSalePrice = PurchasePricingCalculator.RoundCurrency(catalogSalePrice);
        _onChanged = onChanged;
        _onOpenHelper = onOpenHelper;

        _quantityText = initialQuantity > 0m
            ? initialQuantity.ToString("0.####", CultureInfo.InvariantCulture)
            : string.Empty;
        _unitCostText = initialUnitCost.ToString("0.00", CultureInfo.InvariantCulture);
        _salePriceText = initialSalePrice.ToString("0.00", CultureInfo.InvariantCulture);
        _bonusQuantity = initialBonus;
        _prorateBonusIntoCost = initialProrate;

        OpenHelperCommand = new RelayCommand(() => _onOpenHelper(this));
    }

    public static PurchaseProductRowViewModel FromCatalogProduct(
        ProductListItemDto product,
        PurchaseDetailItemDto? existingDraftItem,
        Action onChanged,
        Action<PurchaseProductRowViewModel> onOpenHelper)
        => new(
            productId: product.Id,
            name: product.Name,
            barcode: product.Barcode,
            unitSymbol: product.UnitSymbol,
            currentStock: product.CurrentStock,
            minStock: product.MinStock,
            supplierId: product.SupplierId,
            categoryName: product.CategoryName,
            supplierName: product.SupplierName,
            isDeletedProduct: false,
            initialQuantity: existingDraftItem?.Quantity ?? 0m,
            initialBonus: existingDraftItem?.BonusQuantity ?? 0m,
            initialProrate: existingDraftItem?.ProrateBonusIntoCost ?? true,
            initialUnitCost: existingDraftItem?.UnitCost ?? product.PurchasePrice ?? 0m,
            initialSalePrice: existingDraftItem?.SalePrice ?? product.SalePrice,
            catalogPurchasePrice: product.PurchasePrice ?? 0m,
            catalogSalePrice: product.SalePrice,
            onChanged: onChanged,
            onOpenHelper: onOpenHelper);

    public static PurchaseProductRowViewModel FromDeletedDraftItem(
        PurchaseDetailItemDto draftItem,
        Action onChanged,
        Action<PurchaseProductRowViewModel> onOpenHelper)
        => new(
            productId: draftItem.ProductId,
            name: draftItem.ProductName,
            barcode: draftItem.BarcodeSnapshot,
            unitSymbol: draftItem.UnitSymbol,
            currentStock: 0m,
            minStock: null,
            supplierId: null,
            categoryName: null,
            supplierName: null,
            isDeletedProduct: true,
            initialQuantity: draftItem.Quantity,
            initialBonus: draftItem.BonusQuantity,
            initialProrate: draftItem.ProrateBonusIntoCost,
            initialUnitCost: draftItem.UnitCost,
            initialSalePrice: draftItem.SalePrice,
            catalogPurchasePrice: draftItem.UnitCost,
            catalogSalePrice: draftItem.SalePrice,
            onChanged: onChanged,
            onOpenHelper: onOpenHelper);

    public Guid ProductId { get; }

    public string? RawBarcode { get; private set; }

    public Guid? SupplierId { get; private set; }

    public string? CategoryName { get; private set; }

    public string? SupplierName { get; private set; }

    public IRelayCommand OpenHelperCommand { get; }

    public decimal ParsedQuantityOrZero => TryParseNonNegative(QuantityText, out var qty) ? qty : 0m;

    public decimal ParsedUnitCostOrZero => TryParseNonNegative(UnitCostText, out var cost) ? cost : 0m;

    public decimal ParsedSalePriceOrZero => TryParseNonNegative(SalePriceText, out var sale) ? sale : 0m;

    public bool IsQuantityModified => ParsedQuantityOrZero > 0m;

    public bool IsUnitCostModified => PurchasePricingCalculator.RoundCurrency(ParsedUnitCostOrZero) != _catalogPurchasePrice;

    public bool IsSalePriceModified => PurchasePricingCalculator.RoundCurrency(ParsedSalePriceOrZero) != _catalogSalePrice;

    public bool IsCaptured => ParsedQuantityOrZero > 0m || BonusQuantity > 0m;

    public bool HasBonus => BonusQuantity > 0m;

    public string BonusBadgeText => $"+{BonusQuantity.ToString("0.####", CultureInfo.InvariantCulture)} reg.";

    public decimal TotalReceivedQuantity => PurchasePricingCalculator.RoundQuantity(ParsedQuantityOrZero + BonusQuantity);

    public decimal Subtotal => PurchasePricingCalculator.CalculateLine(
        ParsedQuantityOrZero,
        BonusQuantity,
        ParsedUnitCostOrZero,
        ProrateBonusIntoCost,
        ParsedSalePriceOrZero).Subtotal;

    public string SubtotalText => $"${Subtotal.ToString("N2", CultureInfo.InvariantCulture)}";

    partial void OnQuantityTextChanged(string value) => NotifyLineChanged();

    partial void OnUnitCostTextChanged(string value) => NotifyLineChanged();

    partial void OnSalePriceTextChanged(string value) => NotifyLineChanged();

    partial void OnBonusQuantityChanged(decimal value) => NotifyLineChanged();

    partial void OnProrateBonusIntoCostChanged(bool value) => NotifyLineChanged();

    public void ApplyHelperValues(decimal unitCost, decimal bonusQuantity, bool prorateBonusIntoCost)
    {
        UnitCostText = PurchasePricingCalculator.RoundCurrency(unitCost).ToString("0.00", CultureInfo.InvariantCulture);
        BonusQuantity = PurchasePricingCalculator.RoundQuantity(bonusQuantity);
        ProrateBonusIntoCost = prorateBonusIntoCost;
    }

    public void IncrementQuantityByOne()
    {
        var next = PurchasePricingCalculator.RoundQuantity(ParsedQuantityOrZero + 1m);
        QuantityText = next.ToString("0.####", CultureInfo.InvariantCulture);
    }

    public void RefreshFromCatalog(ProductListItemDto product)
    {
        var wasCostModified = IsUnitCostModified;
        var wasSaleModified = IsSalePriceModified;

        Name = product.Name;
        RawBarcode = string.IsNullOrWhiteSpace(product.Barcode) ? null : product.Barcode.Trim();
        BarcodeDisplay = RawBarcode ?? "—";
        UnitSymbol = product.UnitSymbol;
        StockDisplay = $"{product.CurrentStock.ToString("0.####", CultureInfo.InvariantCulture)} {product.UnitSymbol}";
        MinStockDisplay = product.MinStock.HasValue
            ? $"{product.MinStock.Value.ToString("0.####", CultureInfo.InvariantCulture)} {product.UnitSymbol}"
            : "—";
        SupplierId = product.SupplierId;
        CategoryName = product.CategoryName;
        SupplierName = product.SupplierName;
        IsDeletedProduct = false;

        _catalogPurchasePrice = PurchasePricingCalculator.RoundCurrency(product.PurchasePrice ?? 0m);
        _catalogSalePrice = PurchasePricingCalculator.RoundCurrency(product.SalePrice);

        if (!wasCostModified)
        {
            UnitCostText = _catalogPurchasePrice.ToString("0.00", CultureInfo.InvariantCulture);
        }
        else
        {
            OnPropertyChanged(nameof(IsUnitCostModified));
        }

        if (!wasSaleModified)
        {
            SalePriceText = _catalogSalePrice.ToString("0.00", CultureInfo.InvariantCulture);
        }
        else
        {
            OnPropertyChanged(nameof(IsSalePriceModified));
        }
    }

    public void MarkDeletedFromCatalog() => IsDeletedProduct = true;

    public bool TryBuildSaveRequest(out SavePurchaseItemRequest? request, out string? errorMessage)
    {
        request = null;
        errorMessage = null;

        if (!TryParseNonNegative(QuantityText, out var qty))
        {
            errorMessage = "la cantidad comprada debe ser un número mayor o igual a cero.";
            return false;
        }

        if (qty <= 0m && BonusQuantity <= 0m)
        {
            return true;
        }

        if (!TryParseNonNegative(UnitCostText, out var unitCost))
        {
            errorMessage = "el precio de compra debe ser un número mayor o igual a cero.";
            return false;
        }

        if (!TryParseNonNegative(SalePriceText, out var salePrice))
        {
            errorMessage = "el precio de venta debe ser un número mayor o igual a cero.";
            return false;
        }

        request = new SavePurchaseItemRequest(
            ProductId: ProductId,
            Quantity: qty,
            BonusQuantity: BonusQuantity,
            ProrateBonusIntoCost: ProrateBonusIntoCost,
            UnitCost: unitCost,
            SalePrice: salePrice);
        return true;
    }

    private void NotifyLineChanged()
    {
        OnPropertyChanged(nameof(IsQuantityModified));
        OnPropertyChanged(nameof(IsUnitCostModified));
        OnPropertyChanged(nameof(IsSalePriceModified));
        OnPropertyChanged(nameof(IsCaptured));
        OnPropertyChanged(nameof(HasBonus));
        OnPropertyChanged(nameof(BonusBadgeText));
        OnPropertyChanged(nameof(TotalReceivedQuantity));
        OnPropertyChanged(nameof(Subtotal));
        OnPropertyChanged(nameof(SubtotalText));
        _onChanged();
    }

    private static bool TryParseNonNegative(string? raw, out decimal value)
    {
        var text = (raw ?? string.Empty).Trim().Replace(',', '.');
        if (string.IsNullOrEmpty(text))
        {
            value = 0m;
            return true;
        }

        if (decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out value) && value >= 0m)
        {
            return true;
        }

        value = 0m;
        return false;
    }
}
