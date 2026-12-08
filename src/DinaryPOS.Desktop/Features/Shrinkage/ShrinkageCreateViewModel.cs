using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Features.Inventory.GetProducts;
using DinaryPOS.Application.Features.Shrinkage.GetShrinkages;
using DinaryPOS.Application.Features.Shrinkage.SaveShrinkage;
using DinaryPOS.Application.Features.Suppliers.GetSuppliers;
using DinaryPOS.Desktop.Common;
using DinaryPOS.Desktop.Services;

namespace DinaryPOS.Desktop.Features.Shrinkage;

public sealed record ShrinkageSupplierFilterOption(Guid? Id, string Name)
{
    public override string ToString() => Name;
}

public sealed partial class ShrinkageProductRowViewModel : ObservableObject
{
    private readonly Action _onChanged;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsQuantityModified))]
    [NotifyPropertyChangedFor(nameof(IsCaptured))]
    private string _quantityText = "0";

    private ShrinkageProductRowViewModel(
        Guid productId,
        string name,
        string? rawBarcode,
        string unitSymbol,
        decimal currentStock,
        Guid? supplierId,
        string? supplierName,
        decimal unitCost,
        bool isDeletedProduct,
        string quantityText,
        Action onChanged)
    {
        ProductId = productId;
        Name = name;
        RawBarcode = rawBarcode;
        UnitSymbol = unitSymbol;
        CurrentStock = currentStock;
        SupplierId = supplierId;
        SupplierName = supplierName;
        UnitCost = unitCost;
        IsDeletedProduct = isDeletedProduct;
        _quantityText = quantityText;
        _onChanged = onChanged;
    }

    public Guid ProductId { get; }

    public string Name { get; private set; }

    public string? RawBarcode { get; private set; }

    public string BarcodeDisplay => string.IsNullOrWhiteSpace(RawBarcode) ? "—" : RawBarcode;

    public string UnitSymbol { get; private set; }

    public decimal CurrentStock { get; private set; }

    public Guid? SupplierId { get; private set; }

    public string? SupplierName { get; private set; }

    public string SupplierDisplay => string.IsNullOrWhiteSpace(SupplierName) ? "Sin proveedor" : SupplierName;

    public decimal UnitCost { get; private set; }

    public bool IsDeletedProduct { get; private set; }

    public string StockDisplay => $"{CurrentStock.ToString("0.####", CultureInfo.InvariantCulture)} {UnitSymbol}";

    public decimal ParsedQuantityOrZero => TryParseQuantity(QuantityText, out var q) && q > 0m ? q : 0m;

    public bool IsQuantityModified => ParsedQuantityOrZero > 0m;

    public bool IsCaptured => ParsedQuantityOrZero > 0m;

    public decimal EstimatedCostLoss => Math.Round(ParsedQuantityOrZero * UnitCost, 2, MidpointRounding.AwayFromZero);

    public static ShrinkageProductRowViewModel FromCatalogProduct(
        ProductListItemDto product,
        ShrinkageDetailItemDto? existingDraftItem,
        Action onChanged)
    {
        var qtyText = existingDraftItem is not null
            ? existingDraftItem.Quantity.ToString("0.####", CultureInfo.InvariantCulture)
            : "0";

        return new ShrinkageProductRowViewModel(
            productId: product.Id,
            name: product.Name,
            rawBarcode: product.Barcode,
            unitSymbol: product.UnitSymbol,
            currentStock: product.CurrentStock,
            supplierId: product.SupplierId,
            supplierName: product.SupplierName,
            unitCost: product.PurchasePrice ?? 0m,
            isDeletedProduct: false,
            quantityText: qtyText,
            onChanged: onChanged);
    }

    public static ShrinkageProductRowViewModel FromDeletedDraftItem(
        ShrinkageDetailItemDto item,
        Action onChanged)
        => new(
            productId: item.ProductId,
            name: item.ProductName,
            rawBarcode: item.BarcodeSnapshot,
            unitSymbol: item.UnitSymbol,
            currentStock: 0m,
            supplierId: null,
            supplierName: item.SupplierNameSnapshot,
            unitCost: item.UnitCostSnapshot,
            isDeletedProduct: true,
            quantityText: item.Quantity.ToString("0.####", CultureInfo.InvariantCulture),
            onChanged: onChanged);

    public void RefreshFromCatalog(ProductListItemDto product)
    {
        Name = product.Name;
        RawBarcode = product.Barcode;
        UnitSymbol = product.UnitSymbol;
        CurrentStock = product.CurrentStock;
        SupplierId = product.SupplierId;
        SupplierName = product.SupplierName;
        UnitCost = product.PurchasePrice ?? 0m;
        IsDeletedProduct = false;

        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(RawBarcode));
        OnPropertyChanged(nameof(BarcodeDisplay));
        OnPropertyChanged(nameof(UnitSymbol));
        OnPropertyChanged(nameof(StockDisplay));
        OnPropertyChanged(nameof(SupplierDisplay));
        OnPropertyChanged(nameof(IsDeletedProduct));
        OnPropertyChanged(nameof(EstimatedCostLoss));
    }

    public void MarkDeletedFromCatalog()
    {
        if (IsDeletedProduct)
        {
            return;
        }

        IsDeletedProduct = true;
        OnPropertyChanged(nameof(IsDeletedProduct));
    }

    public void IncrementQuantityByOne()
    {
        var next = ParsedQuantityOrZero + 1m;
        QuantityText = next.ToString("0.####", CultureInfo.InvariantCulture);
    }

    public bool TryBuildSaveRequest(out SaveShrinkageItemRequest? request, out string? error)
    {
        request = null;
        error = null;

        var raw = QuantityText?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(raw))
        {
            return false;
        }

        if (!TryParseQuantity(raw, out var qty) || qty < 0m)
        {
            error = $"Cantidad inválida de merma para \"{Name}\".";
            return false;
        }

        if (qty == 0m)
        {
            return false;
        }

        request = new SaveShrinkageItemRequest(ProductId, qty);
        return true;
    }

    partial void OnQuantityTextChanged(string value)
    {
        OnPropertyChanged(nameof(ParsedQuantityOrZero));
        OnPropertyChanged(nameof(EstimatedCostLoss));
        _onChanged();
    }

    private static bool TryParseQuantity(string? text, out decimal result)
    {
        var clean = text?.Trim() ?? string.Empty;
        return decimal.TryParse(clean, NumberStyles.Number, CultureInfo.InvariantCulture, out result) ||
               decimal.TryParse(clean, NumberStyles.Number, CultureInfo.CurrentCulture, out result);
    }
}

public sealed partial class ShrinkageCreateViewModel : PageViewModelBase
{
    private static readonly ShrinkageSupplierFilterOption AllSuppliersOption = new(null, "Todos los proveedores");

    private readonly GetProductsHandler _getProducts;
    private readonly GetSuppliersHandler _getSuppliers;
    private readonly GetShrinkagesHandler _getShrinkages;
    private readonly SaveShrinkageHandler _saveShrinkage;
    private readonly IToastService _toast;

    private List<ShrinkageProductRowViewModel> _allRows = [];
    private int _loadVersion;
    private bool _suppressDirtyTracking;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HeaderTitle))]
    private Guid? _editingShrinkageId;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HeaderTitle))]
    private string? _editingFolioDisplay;

    [ObservableProperty]
    private ShrinkageSupplierFilterOption? _selectedSupplierFilter = AllSuppliersOption;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private bool _showOnlyCaptured;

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
    private string _summaryText = "0 productos · 0 uds.";

    [ObservableProperty]
    private string _estimatedCostLossText = "$0.00";

    public ShrinkageCreateViewModel(
        GetProductsHandler getProducts,
        GetSuppliersHandler getSuppliers,
        GetShrinkagesHandler getShrinkages,
        SaveShrinkageHandler saveShrinkage,
        IToastService toast)
    {
        _getProducts = getProducts;
        _getSuppliers = getSuppliers;
        _getShrinkages = getShrinkages;
        _saveShrinkage = saveShrinkage;
        _toast = toast;
    }

    public event EventHandler? BackRequested;

    public event EventHandler? ShrinkageSavedAsDraft;

    public event EventHandler? ShrinkageCompleted;

    public override string ModuleKey => "shrinkage-create";

    public override string Title => HeaderTitle;

    public override string Subtitle => "Captura de merma de productos.";

    public override string IconData => AppIcons.Shrinkage;

    public string HeaderTitle => EditingShrinkageId.HasValue
        ? $"Editar merma {EditingFolioDisplay}"
        : "Nueva merma";

    public ObservableCollection<ShrinkageSupplierFilterOption> SupplierFilterOptions { get; } = [AllSuppliersOption];

    public ObservableCollection<ShrinkageProductRowViewModel> VisibleRows { get; } = [];

    public bool HasVisibleRows => VisibleRows.Count > 0;

    public bool IsEmpty => !IsLoading && VisibleRows.Count == 0;

    public bool CanSave => !IsLoading && !IsSaving;

    public bool CanAutoSaveDraft => HasUnsavedChanges && CapturedItemsCount > 0 && !IsSaving && !IsLoading;

    public string OnlyCapturedChipText => CapturedItemsCount > 0
        ? $"Solo capturados ({CapturedItemsCount})"
        : "Solo capturados";

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    partial void OnSelectedSupplierFilterChanged(ShrinkageSupplierFilterOption? value) => ApplyFilter();

    partial void OnShowOnlyCapturedChanged(bool value)
    {
        ApplyFilter();
        OnPropertyChanged(nameof(OnlyCapturedChipText));
    }

    public Task LoadNewAsync()
        => LoadEditorAsync(shrinkageId: null);

    public Task LoadDraftAsync(Guid shrinkageId)
        => LoadEditorAsync(shrinkageId: shrinkageId);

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
            RefreshSupplierFilterOptions(suppliers);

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
                    _allRows.Add(ShrinkageProductRowViewModel.FromCatalogProduct(
                        product,
                        existingDraftItem: null,
                        onChanged: OnRowEdited));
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

        if (!TryCollectItems(out var itemsToSave, out _))
        {
            return;
        }

        IsSaving = true;
        try
        {
            var result = await _saveShrinkage.HandleAsync(new SaveShrinkageRequest(
                ShrinkageId: EditingShrinkageId,
                CompleteNow: false,
                Items: itemsToSave));

            if (result.IsSuccess)
            {
                EditingShrinkageId = result.Value.ShrinkageId;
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
        if (SelectedSupplierFilter?.Id is Guid filterSupplierId && match.SupplierId != filterSupplierId)
        {
            SelectedSupplierFilter = AllSuppliersOption;
        }

        SearchText = string.Empty;
        _toast.ShowSuccess($"+1 a {match.Name} (merma: {match.ParsedQuantityOrZero.ToString("0.####", CultureInfo.InvariantCulture)} {match.UnitSymbol})");
        return true;
    }

    [RelayCommand]
    private void ToggleOnlyCaptured() => ShowOnlyCaptured = !ShowOnlyCaptured;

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
    private void KeepEditingFromBackConfirm() => IsUnsavedBackConfirmOpen = false;

    [RelayCommand]
    private void DiscardAndGoBack()
    {
        IsUnsavedBackConfirmOpen = false;
        HasUnsavedChanges = false;
        BackRequested?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private async Task SaveDraftAndGoBackAsync()
    {
        IsUnsavedBackConfirmOpen = false;
        await SaveInternalAsync(completeNow: false);
    }

    [RelayCommand]
    private Task SaveDraftAsync() => SaveInternalAsync(completeNow: false);

    [RelayCommand]
    private Task CompleteShrinkageAsync()
    {
        if (IsSaving || IsLoading)
        {
            return Task.CompletedTask;
        }

        if (!TryCollectItems(out _, out var validationError))
        {
            _toast.ShowError(validationError ?? "Captura al menos un producto con cantidad de merma mayor a cero.");
            return Task.CompletedTask;
        }

        var deletedCaptured = _allRows.FirstOrDefault(r => r.IsDeletedProduct && r.IsCaptured);
        if (deletedCaptured is not null)
        {
            _toast.ShowError($"El producto \"{deletedCaptured.Name}\" fue eliminado del catálogo. Pon su merma en 0 antes de concluir.");
            return Task.CompletedTask;
        }

        var warnings = BuildCompletionWarnings();
        if (warnings.Count > 0)
        {
            CompleteWarningMessage = string.Join(Environment.NewLine, warnings);
            IsCompleteWarningOpen = true;
            return Task.CompletedTask;
        }

        return SaveInternalAsync(completeNow: true);
    }

    [RelayCommand]
    private void CancelCompleteWarning() => IsCompleteWarningOpen = false;

    [RelayCommand]
    private async Task ConfirmCompleteWithWarningAsync()
    {
        IsCompleteWarningOpen = false;
        await SaveInternalAsync(completeNow: true);
    }

    private List<string> BuildCompletionWarnings()
    {
        var warnings = new List<string>();
        foreach (var row in _allRows.Where(r => r.IsCaptured))
        {
            if (row.ParsedQuantityOrZero > row.CurrentStock)
            {
                warnings.Add(
                    $"• {row.Name}: merma ({row.ParsedQuantityOrZero.ToString("0.####", CultureInfo.InvariantCulture)} {row.UnitSymbol}) supera existencias ({row.StockDisplay}). El stock quedará en 0.");
            }

            if (row.UnitCost <= 0m)
            {
                warnings.Add($"• {row.Name}: costo de compra registrado en $0.00 (no sumará pérdida en dinero).");
            }
        }

        return warnings;
    }

    private async Task LoadEditorAsync(Guid? shrinkageId)
    {
        var version = ++_loadVersion;
        IsLoading = true;
        _suppressDirtyTracking = true;
        OnPropertyChanged(nameof(IsEmpty));

        try
        {
            EditingShrinkageId = shrinkageId;
            EditingFolioDisplay = null;
            SearchText = string.Empty;
            IsUnsavedBackConfirmOpen = false;
            IsCompleteWarningOpen = false;
            HasUnsavedChanges = false;
            ShowOnlyCaptured = shrinkageId.HasValue;

            var productsTask = _getProducts.HandleAsync(new ProductFilter(Status: ProductStatusFilter.ActiveOnly));
            var suppliersTask = _getSuppliers.HandleAsync(new SupplierFilter());
            Task<ShrinkageDetailDto?>? detailTask = shrinkageId.HasValue
                ? _getShrinkages.GetDetailAsync(shrinkageId.Value)
                : null;

            await Task.WhenAll(productsTask, suppliersTask);
            var detail = detailTask is not null ? await detailTask : null;

            if (version != _loadVersion)
            {
                return;
            }

            if (shrinkageId.HasValue && detail is null)
            {
                _toast.ShowError("No se encontró el borrador de merma seleccionado.");
                BackRequested?.Invoke(this, EventArgs.Empty);
                return;
            }

            if (detail is not null)
            {
                EditingFolioDisplay = detail.FolioDisplay;
            }

            RefreshSupplierFilterOptions(await suppliersTask, resetToAll: true);

            var draftByProduct = detail?.Items.ToDictionary(i => i.ProductId)
                ?? new Dictionary<Guid, ShrinkageDetailItemDto>();

            var products = await productsTask;
            var activeIds = products.Select(p => p.Id).ToHashSet();

            _allRows = [];
            foreach (var product in products)
            {
                draftByProduct.TryGetValue(product.Id, out var existing);
                _allRows.Add(ShrinkageProductRowViewModel.FromCatalogProduct(product, existing, OnRowEdited));
            }

            foreach (var leftover in draftByProduct.Values.Where(i => !activeIds.Contains(i.ProductId)))
            {
                _allRows.Insert(0, ShrinkageProductRowViewModel.FromDeletedDraftItem(leftover, OnRowEdited));
            }

            ApplyFilter();
            UpdateSummary();
        }
        finally
        {
            if (version == _loadVersion)
            {
                _suppressDirtyTracking = false;
                IsLoading = false;
                OnPropertyChanged(nameof(CanSave));
                OnPropertyChanged(nameof(CanAutoSaveDraft));
                OnPropertyChanged(nameof(IsEmpty));
            }
        }
    }

    private async Task SaveInternalAsync(bool completeNow)
    {
        if (IsSaving || IsLoading)
        {
            return;
        }

        if (!TryCollectItems(out var itemsToSave, out var validationError))
        {
            _toast.ShowError(validationError ?? "Captura al menos un producto con cantidad de merma mayor a cero.");
            return;
        }

        if (completeNow)
        {
            var deletedCaptured = _allRows.FirstOrDefault(r => r.IsDeletedProduct && r.IsCaptured);
            if (deletedCaptured is not null)
            {
                _toast.ShowError($"El producto \"{deletedCaptured.Name}\" fue eliminado del catálogo. Pon su merma en 0 antes de concluir.");
                return;
            }
        }

        IsSaving = true;
        try
        {
            var result = await _saveShrinkage.HandleAsync(new SaveShrinkageRequest(
                ShrinkageId: EditingShrinkageId,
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
                _toast.ShowSuccess($"Merma {result.Value.FolioDisplay} concluida. Stock actualizado.");
                ShrinkageCompleted?.Invoke(this, EventArgs.Empty);
            }
            else
            {
                _toast.ShowSuccess($"Borrador {result.Value.FolioDisplay} guardado.");
                ShrinkageSavedAsDraft?.Invoke(this, EventArgs.Empty);
            }
        }
        finally
        {
            IsSaving = false;
        }
    }

    private bool TryCollectItems(out List<SaveShrinkageItemRequest> items, out string? error)
    {
        items = [];
        error = null;

        foreach (var row in _allRows)
        {
            if (row.TryBuildSaveRequest(out var itemReq, out var rowErr))
            {
                if (itemReq is not null)
                {
                    items.Add(itemReq);
                }
            }
            else if (rowErr is not null)
            {
                error = rowErr;
                return false;
            }
        }

        if (items.Count == 0)
        {
            error = "Captura al menos un producto con cantidad de merma mayor a cero.";
            return false;
        }

        return true;
    }

    private void RefreshSupplierFilterOptions(
        IReadOnlyList<SupplierListItemDto> suppliers,
        bool resetToAll = false)
    {
        var previousId = resetToAll ? null : SelectedSupplierFilter?.Id;

        SupplierFilterOptions.Clear();
        SupplierFilterOptions.Add(AllSuppliersOption);
        foreach (var supplier in suppliers)
        {
            SupplierFilterOptions.Add(new ShrinkageSupplierFilterOption(supplier.Id, supplier.Name));
        }

        SelectedSupplierFilter = previousId.HasValue
            ? SupplierFilterOptions.FirstOrDefault(s => s.Id == previousId.Value) ?? AllSuppliersOption
            : AllSuppliersOption;
    }

    private void OnRowEdited()
    {
        if (!_suppressDirtyTracking)
        {
            HasUnsavedChanges = true;
        }

        UpdateSummary();
        if (ShowOnlyCaptured)
        {
            ApplyFilter();
        }
    }

    private void UpdateSummary()
    {
        var captured = _allRows.Where(r => r.IsCaptured).ToList();
        CapturedItemsCount = captured.Count;
        var totalUnits = captured.Sum(r => r.ParsedQuantityOrZero);
        var totalLoss = captured.Sum(r => r.EstimatedCostLoss);

        SummaryText = $"{captured.Count} {(captured.Count == 1 ? "producto" : "productos")} · {totalUnits.ToString("0.####", CultureInfo.InvariantCulture)} uds.";
        EstimatedCostLossText = $"${totalLoss:N2}";
        OnPropertyChanged(nameof(OnlyCapturedChipText));
    }

    private void ApplyFilter()
    {
        var term = SearchText?.Trim() ?? string.Empty;
        var supplierFilterId = SelectedSupplierFilter?.Id;

        IEnumerable<ShrinkageProductRowViewModel> filtered = _allRows;

        if (ShowOnlyCaptured)
        {
            filtered = filtered.Where(r => r.IsCaptured);
        }

        if (supplierFilterId.HasValue)
        {
            filtered = filtered.Where(r => r.SupplierId == supplierFilterId.Value);
        }

        if (!string.IsNullOrEmpty(term))
        {
            filtered = filtered.Where(r =>
                r.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                (!string.IsNullOrWhiteSpace(r.RawBarcode) &&
                 r.RawBarcode.Contains(term, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrWhiteSpace(r.SupplierName) &&
                 r.SupplierName.Contains(term, StringComparison.OrdinalIgnoreCase)));
        }

        VisibleRows.Clear();
        foreach (var row in filtered)
        {
            VisibleRows.Add(row);
        }

        OnPropertyChanged(nameof(HasVisibleRows));
        OnPropertyChanged(nameof(IsEmpty));
    }
}
