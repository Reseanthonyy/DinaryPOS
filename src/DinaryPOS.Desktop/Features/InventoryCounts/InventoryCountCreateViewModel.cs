using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Features.Inventory.GetProducts;
using DinaryPOS.Application.Features.InventoryCounts.GetInventoryCounts;
using DinaryPOS.Application.Features.InventoryCounts.SaveInventoryCount;
using DinaryPOS.Application.Features.Suppliers.GetSuppliers;
using DinaryPOS.Desktop.Common;
using DinaryPOS.Desktop.Controls;
using DinaryPOS.Desktop.Services;

namespace DinaryPOS.Desktop.Features.InventoryCounts;

public sealed record InventoryCountSupplierFilterOption(
    Guid? SupplierId,
    bool WithoutSupplierOnly,
    string Name)
{
    public override string ToString() => Name;
}

public sealed partial class InventoryCountCreateViewModel : PageViewModelBase
{
    private static readonly InventoryCountSupplierFilterOption AllSuppliersOption =
        new(null, WithoutSupplierOnly: false, "Todos los proveedores");

    private static readonly InventoryCountSupplierFilterOption WithoutSupplierOption =
        new(null, WithoutSupplierOnly: true, "Sin proveedor");

    private readonly GetProductsHandler _getProducts;
    private readonly GetSuppliersHandler _getSuppliers;
    private readonly GetInventoryCountsHandler _getInventoryCounts;
    private readonly SaveInventoryCountHandler _saveInventoryCount;
    private readonly IToastService _toast;

    private List<InventoryCountProductRowViewModel> _allRows = [];
    private List<InventoryCountProductRowViewModel> _filteredRows = [];
    private int _loadVersion;
    private bool _suppressDirtyTracking;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HeaderTitle))]
    private Guid? _editingInventoryCountId;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HeaderTitle))]
    private string? _editingFolioDisplay;

    [ObservableProperty]
    private InventoryCountSupplierFilterOption? _selectedSupplierFilter = AllSuppliersOption;

    [ObservableProperty]
    private bool _showOnlyCounted;

    [ObservableProperty]
    private string _notes = string.Empty;

    [ObservableProperty]
    private string _searchText = string.Empty;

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
    private bool _isCompleteConfirmOpen;

    [ObservableProperty]
    private string _completeConfirmSummary = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanAutoSaveDraft))]
    [NotifyPropertyChangedFor(nameof(OnlyCountedChipText))]
    private int _countedItemsCount;

    [ObservableProperty]
    private string _summaryText = "0 productos contados";

    [ObservableProperty]
    private string _costDifferenceSummaryText = "Impacto costo: $0.00";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFilteredRows))]
    [NotifyPropertyChangedFor(nameof(HasVisibleRows))]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    private IReadOnlyList<InventoryCountProductRowViewModel> _visibleRows = [];

    public InventoryCountCreateViewModel(
        GetProductsHandler getProducts,
        GetSuppliersHandler getSuppliers,
        GetInventoryCountsHandler getInventoryCounts,
        SaveInventoryCountHandler saveInventoryCount,
        IToastService toast)
    {
        _getProducts = getProducts;
        _getSuppliers = getSuppliers;
        _getInventoryCounts = getInventoryCounts;
        _saveInventoryCount = saveInventoryCount;
        _toast = toast;
        Pagination = new PaginationStateViewModel(UpdatePagedRows, defaultPageSize: 25);
    }

    public PaginationStateViewModel Pagination { get; }

    public override string ModuleKey => "inventory-counts-create";

    public override string Title => "Nuevo inventario";

    public override string Subtitle => "Captura el conteo físico por proveedor o producto antes de concluir.";

    public override string IconData => AppIcons.InventoryCount;

    public override string StatusLabel => "Activo";

    public string HeaderTitle => EditingInventoryCountId.HasValue && !string.IsNullOrWhiteSpace(EditingFolioDisplay)
        ? $"Editar borrador {EditingFolioDisplay}"
        : "Nuevo inventario";

    public ObservableCollection<InventoryCountSupplierFilterOption> SupplierFilterOptions { get; } =
    [
        AllSuppliersOption,
        WithoutSupplierOption,
    ];

    public bool HasFilteredRows => _filteredRows.Count > 0;

    public bool HasVisibleRows => VisibleRows.Count > 0;

    public bool IsEmpty => !IsLoading && VisibleRows.Count == 0;

    public bool CanSave => !IsSaving;

    public bool CanAutoSaveDraft => HasUnsavedChanges && CountedItemsCount > 0 && !IsSaving;

    public string OnlyCountedChipText => $"Solo contados ({CountedItemsCount})";

    public event EventHandler? BackRequested;

    public event EventHandler<SavedInventoryCountDto>? CountSavedAsDraft;

    public event EventHandler<SavedInventoryCountDto>? CountCompleted;

    partial void OnSearchTextChanged(string value)
    {
        if (!_suppressDirtyTracking)
        {
            ApplyFilter(resetPage: true);
        }
    }

    partial void OnSelectedSupplierFilterChanged(InventoryCountSupplierFilterOption? value)
    {
        if (!_suppressDirtyTracking)
        {
            ApplyFilter(resetPage: true);
        }
    }

    partial void OnShowOnlyCountedChanged(bool value)
    {
        if (!_suppressDirtyTracking)
        {
            ApplyFilter(resetPage: true);
        }
    }

    partial void OnIsLoadingChanged(bool value) => OnPropertyChanged(nameof(IsEmpty));

    partial void OnNotesChanged(string value) => MarkDirty();

    public Task LoadNewAsync() => LoadFormAsync(null);

    public Task LoadDraftAsync(Guid inventoryCountId) => LoadFormAsync(inventoryCountId);

    public override void OnNavigatedTo()
    {
        if (_allRows.Count == 0 && !IsLoading)
        {
            _ = LoadNewAsync();
        }
    }

    private async Task LoadFormAsync(Guid? draftInventoryCountId)
    {
        var version = ++_loadVersion;
        IsLoading = true;
        IsUnsavedBackConfirmOpen = false;
        IsCompleteConfirmOpen = false;

        try
        {
            var productsTask = _getProducts.HandleAsync(new ProductFilter(Status: ProductStatusFilter.ActiveOnly));
            var suppliersTask = _getSuppliers.HandleAsync(new SupplierFilter());
            var draftTask = draftInventoryCountId.HasValue
                ? _getInventoryCounts.GetDetailAsync(draftInventoryCountId.Value)
                : Task.FromResult<InventoryCountDetailDto?>(null);

            await Task.WhenAll(productsTask, suppliersTask, draftTask);

            if (version != _loadVersion)
            {
                return;
            }

            var products = await productsTask;
            var suppliers = await suppliersTask;
            var draft = await draftTask;

            if (draftInventoryCountId.HasValue && draft is null)
            {
                _toast.ShowError("No se encontró el borrador seleccionado.");
                BackRequested?.Invoke(this, EventArgs.Empty);
                return;
            }

            _suppressDirtyTracking = true;
            try
            {
                RebuildSupplierOptions(suppliers, preserveSelection: false);

                EditingInventoryCountId = draft?.Id;
                EditingFolioDisplay = draft?.FolioDisplay;
                Notes = draft?.Notes ?? string.Empty;
                ShowOnlyCounted = draft is not null;
                SearchText = string.Empty;

                var draftItemsByProduct = draft?.Items.ToDictionary(i => i.ProductId) ?? [];

                _allRows = new List<InventoryCountProductRowViewModel>(products.Count);
                foreach (var product in products)
                {
                    draftItemsByProduct.TryGetValue(product.Id, out var existingItem);
                    _allRows.Add(InventoryCountProductRowViewModel.FromCatalogProduct(
                        product,
                        existingItem,
                        onChanged: OnRowEdited));
                }

                // Include soft-deleted products that still exist in a saved draft so the user can see and clear them
                if (draft is not null)
                {
                    foreach (var item in draft.Items)
                    {
                        if (_allRows.All(r => r.ProductId != item.ProductId))
                        {
                            _allRows.Add(InventoryCountProductRowViewModel.FromDeletedDraftItem(
                                item,
                                onChanged: OnRowEdited));
                        }
                    }
                }

                ApplyFilter(resetPage: true);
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
    /// from POS or Catalog without wiping out captured physical counts.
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
            RebuildSupplierOptions(suppliers, preserveSelection: true);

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
                    _allRows.Add(InventoryCountProductRowViewModel.FromCatalogProduct(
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

                if (row.IsCountedOrDraftText)
                {
                    row.MarkDeletedFromCatalog();
                }
                else
                {
                    _allRows.RemoveAt(i);
                }
            }

            ApplyFilter(resetPage: false);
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

        var itemsToSave = new List<SaveInventoryCountItemRequest>();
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
            var result = await _saveInventoryCount.HandleAsync(new SaveInventoryCountRequest(
                InventoryCountId: EditingInventoryCountId,
                Notes: Notes,
                CompleteNow: false,
                Items: itemsToSave));

            if (result.IsSuccess)
            {
                EditingInventoryCountId = result.Value.InventoryCountId;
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
            if (!HasVisibleRows)
            {
                _toast.ShowError($"No se encontró ningún producto con \"{code}\".");
                return true;
            }

            return false;
        }

        match.IncrementCountByOne();
        SearchText = string.Empty;
        _toast.ShowSuccess($"+1 a {match.Name} (conteo: {match.ParsedCountOrZero.ToString("0.####", CultureInfo.InvariantCulture)} {match.UnitSymbol})");
        return true;
    }

    [RelayCommand]
    private void GoBack()
    {
        if (HasUnsavedChanges && CountedItemsCount > 0)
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
    private void ToggleOnlyCounted() => ShowOnlyCounted = !ShowOnlyCounted;

    [RelayCommand]
    private Task SaveDraftAsync() => SaveAsync(completeNow: false);

    [RelayCommand]
    private void RequestComplete()
    {
        if (IsSaving)
        {
            return;
        }

        if (!TryCollectValidatedItems(out var itemsToSave, out var deletedNames))
        {
            return;
        }

        if (deletedNames.Count > 0)
        {
            _toast.ShowError($"Quita el conteo de productos eliminados antes de concluir: {string.Join(", ", deletedNames)}.");
            return;
        }

        var stats = ComputeSummaryStats();
        CompleteConfirmSummary =
            $"Se actualizará la existencia de {itemsToSave.Count} {(itemsToSave.Count == 1 ? "producto contado" : "productos contados")} " +
            $"(con {stats.AdjustedCount} {(stats.AdjustedCount == 1 ? "ajuste" : "ajustes")}).{Environment.NewLine}" +
            $"Sobrante: +{InventoryCountFormatting.FormatQuantity(stats.OverageUnits)} u. · " +
            $"Faltante: -{InventoryCountFormatting.FormatQuantity(stats.ShortageUnits)} u. · " +
            $"Impacto en costo: {InventoryCountFormatting.FormatSignedCurrency(stats.CostDifference)}.{Environment.NewLine}{Environment.NewLine}" +
            "Los productos con Conteo vacío conservarán su stock actual. Esta operación solo actualiza existencias y el valor del inventario; no modifica Reporte de Ventas ni Utilidad mensual.";

        IsCompleteConfirmOpen = true;
    }

    [RelayCommand]
    private void CancelCompleteConfirm() => IsCompleteConfirmOpen = false;

    [RelayCommand]
    private Task ConfirmCompleteAsync()
    {
        IsCompleteConfirmOpen = false;
        return SaveAsync(completeNow: true);
    }

    private bool TryCollectValidatedItems(
        out List<SaveInventoryCountItemRequest> itemsToSave,
        out List<string> deletedNames)
    {
        itemsToSave = [];
        deletedNames = [];

        foreach (var row in _allRows)
        {
            if (!row.TryBuildSaveRequest(out var itemRequest, out var errorMessage))
            {
                _toast.ShowError($"{row.Name}: {errorMessage}");
                return false;
            }

            if (itemRequest is not null)
            {
                if (row.IsDeletedProduct)
                {
                    deletedNames.Add(row.Name);
                }

                itemsToSave.Add(itemRequest);
            }
        }

        if (itemsToSave.Count == 0)
        {
            _toast.ShowError("Captura el conteo físico de al menos un producto (puede ser 0 si no hay existencia).");
            return false;
        }

        return true;
    }

    private async Task SaveAsync(bool completeNow)
    {
        if (IsSaving)
        {
            return;
        }

        if (!TryCollectValidatedItems(out var itemsToSave, out var deletedNames))
        {
            return;
        }

        if (completeNow && deletedNames.Count > 0)
        {
            _toast.ShowError($"Quita el conteo de productos eliminados antes de concluir: {string.Join(", ", deletedNames)}.");
            return;
        }

        IsSaving = true;
        try
        {
            var result = await _saveInventoryCount.HandleAsync(new SaveInventoryCountRequest(
                InventoryCountId: EditingInventoryCountId,
                Notes: Notes,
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
                _toast.ShowSuccess($"Inventario {result.Value.FolioDisplay} concluido. Se actualizaron {result.Value.ItemsCount} producto(s).");
                CountCompleted?.Invoke(this, result.Value);
            }
            else
            {
                _toast.ShowSuccess($"Inventario guardado en borrador ({result.Value.FolioDisplay}).");
                CountSavedAsDraft?.Invoke(this, result.Value);
            }
        }
        finally
        {
            IsSaving = false;
        }
    }

    private void RebuildSupplierOptions(IReadOnlyList<SupplierListItemDto> suppliers, bool preserveSelection)
    {
        var previousSupplierId = preserveSelection ? SelectedSupplierFilter?.SupplierId : null;
        var previousWithoutSupplier = preserveSelection && SelectedSupplierFilter?.WithoutSupplierOnly == true;

        SupplierFilterOptions.Clear();
        SupplierFilterOptions.Add(AllSuppliersOption);
        SupplierFilterOptions.Add(WithoutSupplierOption);

        foreach (var supplier in suppliers)
        {
            SupplierFilterOptions.Add(new InventoryCountSupplierFilterOption(
                SupplierId: supplier.Id,
                WithoutSupplierOnly: false,
                Name: supplier.Name));
        }

        if (previousWithoutSupplier)
        {
            SelectedSupplierFilter = WithoutSupplierOption;
        }
        else if (previousSupplierId.HasValue)
        {
            SelectedSupplierFilter = SupplierFilterOptions.FirstOrDefault(o => o.SupplierId == previousSupplierId.Value)
                ?? AllSuppliersOption;
        }
        else
        {
            SelectedSupplierFilter = AllSuppliersOption;
        }
    }

    private void OnRowEdited()
    {
        UpdateSummary();
        if (ShowOnlyCounted)
        {
            ApplyFilter(resetPage: false);
        }

        MarkDirty();
    }

    private void MarkDirty()
    {
        if (!_suppressDirtyTracking)
        {
            HasUnsavedChanges = true;
        }
    }

    private void ApplyFilter(bool resetPage)
    {
        var term = SearchText.Trim();
        var supplierFilter = SelectedSupplierFilter;

        IEnumerable<InventoryCountProductRowViewModel> query = _allRows;

        if (ShowOnlyCounted)
        {
            query = query.Where(r => r.IsCounted);
        }

        if (supplierFilter is not null)
        {
            if (supplierFilter.WithoutSupplierOnly)
            {
                query = query.Where(r => !r.SupplierId.HasValue);
            }
            else if (supplierFilter.SupplierId.HasValue)
            {
                query = query.Where(r => r.SupplierId == supplierFilter.SupplierId.Value);
            }
        }

        if (!string.IsNullOrEmpty(term))
        {
            query = query.Where(r =>
                ContainsIgnoreCase(r.Name, term) ||
                ContainsIgnoreCase(r.BarcodeDisplay, term) ||
                ContainsIgnoreCase(r.SupplierDisplay, term) ||
                ContainsIgnoreCase(r.CategoryName, term));
        }

        _filteredRows = query.ToList();

        if (resetPage)
        {
            Pagination.ResetToFirstPage();
        }

        UpdatePagedRows();
    }

    private void UpdatePagedRows()
    {
        Pagination.UpdateTotals(_filteredRows.Count, Pagination.CurrentPage);
        var pageSize = Pagination.SelectedPageSizeOption.PageSize;
        if (!pageSize.HasValue || pageSize.Value <= 0)
        {
            VisibleRows = _filteredRows.ToList();
        }
        else
        {
            var skip = (Pagination.CurrentPage - 1) * pageSize.Value;
            VisibleRows = _filteredRows.Skip(skip).Take(pageSize.Value).ToList();
        }

        OnPropertyChanged(nameof(HasFilteredRows));
    }

    private void UpdateSummary()
    {
        var stats = ComputeSummaryStats();
        CountedItemsCount = stats.CountedCount;

        if (stats.CountedCount == 0)
        {
            SummaryText = "0 productos contados";
            CostDifferenceSummaryText = "Impacto costo: $0.00";
            return;
        }

        var prodWord = stats.CountedCount == 1 ? "producto contado" : "productos contados";
        SummaryText = $"{stats.CountedCount} {prodWord} · Sobrante: +{InventoryCountFormatting.FormatQuantity(stats.OverageUnits)} · Faltante: -{InventoryCountFormatting.FormatQuantity(stats.ShortageUnits)}";
        CostDifferenceSummaryText = $"Impacto costo: {InventoryCountFormatting.FormatSignedCurrency(stats.CostDifference)}";
    }

    private (int CountedCount, int AdjustedCount, decimal OverageUnits, decimal ShortageUnits, decimal CostDifference) ComputeSummaryStats()
    {
        var countedCount = 0;
        var adjustedCount = 0;
        var overage = 0m;
        var shortage = 0m;
        var costDiff = 0m;

        foreach (var row in _allRows)
        {
            if (!row.TryGetValidCountedQuantity(out var counted))
            {
                continue;
            }

            countedCount++;
            var diff = counted - row.CurrentStock;
            if (diff != 0m)
            {
                adjustedCount++;
            }

            if (diff > 0m)
            {
                overage += diff;
            }
            else if (diff < 0m)
            {
                shortage += Math.Abs(diff);
            }

            if (row.PurchasePrice.HasValue)
            {
                costDiff += Math.Round(diff * row.PurchasePrice.Value, 2, MidpointRounding.AwayFromZero);
            }
        }

        return (
            countedCount,
            adjustedCount,
            Math.Round(overage, 4, MidpointRounding.AwayFromZero),
            Math.Round(shortage, 4, MidpointRounding.AwayFromZero),
            Math.Round(costDiff, 2, MidpointRounding.AwayFromZero));
    }

    private static bool ContainsIgnoreCase(string? source, string term)
        => !string.IsNullOrWhiteSpace(source) &&
           source.Contains(term, StringComparison.CurrentCultureIgnoreCase);
}

public sealed partial class InventoryCountProductRowViewModel : ObservableObject
{
    private readonly Action _onChanged;

    [ObservableProperty]
    private string _name = string.Empty;

    [ObservableProperty]
    private string _barcodeDisplay = "—";

    [ObservableProperty]
    private string _supplierDisplay = "Sin proveedor";

    [ObservableProperty]
    private string _unitSymbol = "pz";

    [ObservableProperty]
    private decimal _currentStock;

    [ObservableProperty]
    private string _stockDisplay = "0 pz";

    [ObservableProperty]
    private bool _isDeletedProduct;

    [ObservableProperty]
    private string _countText = string.Empty;

    private InventoryCountProductRowViewModel(
        Guid productId,
        string name,
        string? barcode,
        string unitSymbol,
        decimal currentStock,
        Guid? supplierId,
        string? categoryName,
        string? supplierName,
        decimal? purchasePrice,
        bool isDeletedProduct,
        decimal? initialCountedQuantity,
        Action onChanged)
    {
        ProductId = productId;
        _name = name;
        RawBarcode = string.IsNullOrWhiteSpace(barcode) ? null : barcode.Trim();
        _barcodeDisplay = RawBarcode ?? "—";
        _unitSymbol = unitSymbol;
        _currentStock = currentStock;
        _stockDisplay = $"{currentStock.ToString("0.####", CultureInfo.InvariantCulture)} {unitSymbol}";
        SupplierId = supplierId;
        CategoryName = categoryName;
        _supplierDisplay = string.IsNullOrWhiteSpace(supplierName) ? "Sin proveedor" : supplierName.Trim();
        PurchasePrice = purchasePrice;
        _isDeletedProduct = isDeletedProduct;
        _onChanged = onChanged;
        _countText = initialCountedQuantity.HasValue
            ? initialCountedQuantity.Value.ToString("0.####", CultureInfo.InvariantCulture)
            : string.Empty;

        ClearCountCommand = new RelayCommand(() => CountText = string.Empty);
    }

    public static InventoryCountProductRowViewModel FromCatalogProduct(
        ProductListItemDto product,
        InventoryCountDetailItemDto? existingDraftItem,
        Action onChanged)
        => new(
            productId: product.Id,
            name: product.Name,
            barcode: product.Barcode,
            unitSymbol: product.UnitSymbol,
            currentStock: product.CurrentStock,
            supplierId: product.SupplierId,
            categoryName: product.CategoryName,
            supplierName: product.SupplierName,
            purchasePrice: product.PurchasePrice,
            isDeletedProduct: false,
            initialCountedQuantity: existingDraftItem?.CountedQuantity,
            onChanged: onChanged);

    public static InventoryCountProductRowViewModel FromDeletedDraftItem(
        InventoryCountDetailItemDto draftItem,
        Action onChanged)
        => new(
            productId: draftItem.ProductId,
            name: draftItem.ProductName,
            barcode: draftItem.BarcodeSnapshot,
            unitSymbol: draftItem.UnitSymbol,
            currentStock: draftItem.PreviousStockSnapshot,
            supplierId: null,
            categoryName: null,
            supplierName: draftItem.SupplierNameSnapshot,
            purchasePrice: draftItem.UnitCostSnapshot,
            isDeletedProduct: true,
            initialCountedQuantity: draftItem.CountedQuantity,
            onChanged: onChanged);

    public Guid ProductId { get; }

    public string? RawBarcode { get; private set; }

    public Guid? SupplierId { get; private set; }

    public string? CategoryName { get; private set; }

    public decimal? PurchasePrice { get; private set; }

    public IRelayCommand ClearCountCommand { get; }

    public bool HasCountText => !string.IsNullOrWhiteSpace(CountText);

    public bool IsCounted => TryGetValidCountedQuantity(out _);

    public bool IsCountedOrDraftText => !string.IsNullOrWhiteSpace(CountText);

    public decimal ParsedCountOrZero => TryGetValidCountedQuantity(out var value) ? value : 0m;

    public decimal? Difference
    {
        get
        {
            if (!TryGetValidCountedQuantity(out var counted))
            {
                return null;
            }

            return Math.Round(counted - CurrentStock, 4, MidpointRounding.AwayFromZero);
        }
    }

    public bool HasPositiveDifference => Difference is > 0m;

    public bool HasNegativeDifference => Difference is < 0m;

    public bool HasZeroOrEmptyDifference => !HasPositiveDifference && !HasNegativeDifference;

    public string DifferenceText
    {
        get
        {
            if (!TryGetValidCountedQuantity(out _))
            {
                return HasCountText ? "Inválido" : "—";
            }

            return InventoryCountFormatting.FormatSignedUnits(Difference ?? 0m);
        }
    }

    partial void OnCountTextChanged(string value)
    {
        NotifyRowComputedChanged();
        _onChanged();
    }

    public void IncrementCountByOne()
    {
        var current = TryGetValidCountedQuantity(out var value) ? value : 0m;
        var next = Math.Round(current + 1m, 4, MidpointRounding.AwayFromZero);
        CountText = next.ToString("0.####", CultureInfo.InvariantCulture);
    }

    public void RefreshFromCatalog(ProductListItemDto product)
    {
        Name = product.Name;
        RawBarcode = string.IsNullOrWhiteSpace(product.Barcode) ? null : product.Barcode.Trim();
        BarcodeDisplay = RawBarcode ?? "—";
        UnitSymbol = product.UnitSymbol;
        CurrentStock = product.CurrentStock;
        StockDisplay = $"{product.CurrentStock.ToString("0.####", CultureInfo.InvariantCulture)} {product.UnitSymbol}";
        SupplierId = product.SupplierId;
        CategoryName = product.CategoryName;
        SupplierDisplay = string.IsNullOrWhiteSpace(product.SupplierName) ? "Sin proveedor" : product.SupplierName.Trim();
        PurchasePrice = product.PurchasePrice;
        IsDeletedProduct = false;

        NotifyRowComputedChanged();
    }

    public void MarkDeletedFromCatalog() => IsDeletedProduct = true;

    public bool TryGetValidCountedQuantity(out decimal value)
    {
        var text = (CountText ?? string.Empty).Trim().Replace(',', '.');
        if (string.IsNullOrEmpty(text))
        {
            value = 0m;
            return false;
        }

        if (decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out value) && value >= 0m)
        {
            return true;
        }

        value = 0m;
        return false;
    }

    public bool TryBuildSaveRequest(out SaveInventoryCountItemRequest? request, out string? errorMessage)
    {
        request = null;
        errorMessage = null;

        if (!HasCountText)
        {
            // Empty = ignored (preserves existing stock)
            return true;
        }

        if (!TryGetValidCountedQuantity(out var counted))
        {
            errorMessage = "el conteo físico debe ser un número mayor o igual a cero.";
            return false;
        }

        request = new SaveInventoryCountItemRequest(
            ProductId: ProductId,
            CountedQuantity: counted);
        return true;
    }

    private void NotifyRowComputedChanged()
    {
        OnPropertyChanged(nameof(HasCountText));
        OnPropertyChanged(nameof(IsCounted));
        OnPropertyChanged(nameof(Difference));
        OnPropertyChanged(nameof(HasPositiveDifference));
        OnPropertyChanged(nameof(HasNegativeDifference));
        OnPropertyChanged(nameof(HasZeroOrEmptyDifference));
        OnPropertyChanged(nameof(DifferenceText));
    }
}
