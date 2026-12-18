using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using DinaryPOS.Application.Features.Inventory.GetInventoryLookups;
using DinaryPOS.Desktop.Common;
using DinaryPOS.Desktop.Controls;

namespace DinaryPOS.Desktop.Features.BusinessIntelligence;

public sealed record BiLookupOption(Guid? Id, bool OnlyWithout, string Label)
{
    public override string ToString() => Label;
}

public abstract partial class BiTableViewModelBase : PageViewModelBase
{
    protected static readonly CultureInfo EsMxCulture = CultureInfo.GetCultureInfo("es-MX");

    private static readonly BiLookupOption AllSuppliersOption = new(null, false, "Todos los proveedores");
    private static readonly BiLookupOption WithoutSupplierOption = new(null, true, "Sin proveedor");
    private static readonly BiLookupOption AllCategoriesOption = new(null, false, "Todas las categorías");
    private static readonly BiLookupOption WithoutCategoryOption = new(null, true, "Sin categoría");

    private readonly GetInventoryLookupsHandler? _getLookups;
    private int _loadVersion;
    private bool _suppressReload;
    private CancellationTokenSource? _searchDebounceCts;
    private CancellationTokenSource? _loadCts;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private BiLookupOption? _selectedSupplierFilter = AllSuppliersOption;

    [ObservableProperty]
    private BiLookupOption? _selectedCategoryFilter = AllCategoriesOption;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private bool _isEmpty;

    [ObservableProperty]
    private bool _hasError;

    [ObservableProperty]
    private string _errorMessage = string.Empty;

    [ObservableProperty]
    private bool _hasItems;

    protected BiTableViewModelBase(GetInventoryLookupsHandler? getLookups = null, int defaultPageSize = 25)
    {
        _getLookups = getLookups;
        Pagination = new PaginationStateViewModel(() => _ = LoadAsync(), defaultPageSize);
        SupplierFilterOptions = [AllSuppliersOption, WithoutSupplierOption];
        CategoryFilterOptions = [AllCategoriesOption, WithoutCategoryOption];
    }

    public PaginationStateViewModel Pagination { get; }

    public ObservableCollection<BiLookupOption> SupplierFilterOptions { get; }

    public ObservableCollection<BiLookupOption> CategoryFilterOptions { get; }

    public override void OnNavigatedTo()
    {
        _ = LoadLookupsAndDataAsync();
    }

    public Task RefreshAsync() => LoadAsync();

    protected void RunWithoutReload(Action action)
    {
        _suppressReload = true;
        try
        {
            action();
        }
        finally
        {
            _suppressReload = false;
        }
    }

    protected void TriggerReloadFromFirstPage()
    {
        if (_suppressReload)
        {
            return;
        }

        Pagination.ResetToFirstPage();
        _ = LoadAsync();
    }

    protected abstract Task FetchDataAsync(CancellationToken cancellationToken);

    private async Task LoadLookupsAndDataAsync()
    {
        if (_getLookups is not null)
        {
            try
            {
                var lookups = await _getLookups.HandleAsync();
                RunWithoutReload(() =>
                {
                    var currentSupId = SelectedSupplierFilter?.Id;
                    var currentSupWithout = SelectedSupplierFilter?.OnlyWithout ?? false;

                    SupplierFilterOptions.Clear();
                    SupplierFilterOptions.Add(AllSuppliersOption);
                    SupplierFilterOptions.Add(WithoutSupplierOption);
                    foreach (var s in lookups.Suppliers)
                    {
                        SupplierFilterOptions.Add(new BiLookupOption(s.Id, false, s.Name));
                    }

                    SelectedSupplierFilter = currentSupWithout
                        ? WithoutSupplierOption
                        : currentSupId.HasValue
                            ? SupplierFilterOptions.FirstOrDefault(o => o.Id == currentSupId) ?? AllSuppliersOption
                            : AllSuppliersOption;

                    var currentCatId = SelectedCategoryFilter?.Id;
                    var currentCatWithout = SelectedCategoryFilter?.OnlyWithout ?? false;

                    CategoryFilterOptions.Clear();
                    CategoryFilterOptions.Add(AllCategoriesOption);
                    CategoryFilterOptions.Add(WithoutCategoryOption);
                    foreach (var c in lookups.Categories)
                    {
                        CategoryFilterOptions.Add(new BiLookupOption(c.Id, false, c.Name));
                    }

                    SelectedCategoryFilter = currentCatWithout
                        ? WithoutCategoryOption
                        : currentCatId.HasValue
                            ? CategoryFilterOptions.FirstOrDefault(o => o.Id == currentCatId) ?? AllCategoriesOption
                            : AllCategoriesOption;
                });
            }
            catch
            {
                // Keep default "Todos" options if lookups fail transiently.
            }
        }

        await LoadAsync();
    }

    protected async Task LoadAsync()
    {
        _loadCts?.Cancel();
        _loadCts?.Dispose();
        var cts = new CancellationTokenSource();
        _loadCts = cts;
        var version = Interlocked.Increment(ref _loadVersion);

        IsLoading = true;
        HasError = false;
        ErrorMessage = string.Empty;

        try
        {
            await FetchDataAsync(cts.Token);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            if (version == _loadVersion)
            {
                HasError = true;
                ErrorMessage = $"No se pudo cargar la información: {ex.Message}";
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

    partial void OnSearchTextChanged(string value)
    {
        if (_suppressReload)
        {
            return;
        }

        _searchDebounceCts?.Cancel();
        _searchDebounceCts?.Dispose();
        var cts = new CancellationTokenSource();
        _searchDebounceCts = cts;

        _ = DebounceSearchAsync(cts.Token);
    }

    private async Task DebounceSearchAsync(CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(250, cancellationToken);
            Pagination.ResetToFirstPage();
            await LoadAsync();
        }
        catch (OperationCanceledException)
        {
        }
    }

    partial void OnSelectedSupplierFilterChanged(BiLookupOption? value) => TriggerReloadFromFirstPage();

    partial void OnSelectedCategoryFilterChanged(BiLookupOption? value) => TriggerReloadFromFirstPage();

    protected static string FormatCurrency(decimal amount) => amount.ToString("C2", EsMxCulture);

    protected static string FormatQuantity(decimal qty, string unitSymbol)
        => $"{qty.ToString("0.####", EsMxCulture)} {unitSymbol}";
}
