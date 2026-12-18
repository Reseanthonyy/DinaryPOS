using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Features.BusinessIntelligence.GetDeadStock;
using DinaryPOS.Application.Features.Inventory.GetInventoryLookups;
using DinaryPOS.Desktop.Common;

namespace DinaryPOS.Desktop.Features.BusinessIntelligence;

public sealed record DeadStockItemViewModel(
    Guid ProductId,
    string Name,
    string MetadataText,
    string StockText,
    string PurchasePriceText,
    bool HasCost,
    string SalePriceText,
    string TrappedCapitalText,
    string LastSaleText,
    string LastSaleDetailText);

public sealed partial class DeadStockViewModel : BiTableViewModelBase
{
    private readonly GetDeadStockHandler _handler;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Is30DaysSelected))]
    [NotifyPropertyChangedFor(nameof(Is60DaysSelected))]
    [NotifyPropertyChangedFor(nameof(Is90DaysSelected))]
    [NotifyPropertyChangedFor(nameof(WindowSubtitle))]
    private int _inactivityDays = 60;

    [ObservableProperty]
    private int _totalDeadCount;

    [ObservableProperty]
    private string _totalTrappedCapitalText = "$0.00";

    [ObservableProperty]
    private string _totalUnitsText = "0";

    [ObservableProperty]
    private bool _hasProductsWithoutCost;

    [ObservableProperty]
    private string _missingCostNoteText = string.Empty;

    public DeadStockViewModel(
        GetDeadStockHandler handler,
        GetInventoryLookupsHandler? getLookups = null)
        : base(getLookups)
    {
        _handler = handler;
    }

    public override string ModuleKey => "business-intelligence";
    public override string Title => "Productos hueso";
    public override string Subtitle => string.Empty;
    public override string IconData => AppIcons.Warning;

    public ObservableCollection<DeadStockItemViewModel> Items { get; } = [];

    public bool Is30DaysSelected => InactivityDays == 30;
    public bool Is60DaysSelected => InactivityDays == 60;
    public bool Is90DaysSelected => InactivityDays == 90;

    public string WindowSubtitle => $"Sin ventas en los últimos {InactivityDays} días";

    [RelayCommand]
    private void SetInactivityDays(string daysText)
    {
        if (!int.TryParse(daysText, out var days) || InactivityDays == days)
        {
            return;
        }

        InactivityDays = days;
        TriggerReloadFromFirstPage();
    }

    protected override async Task FetchDataAsync(CancellationToken cancellationToken)
    {
        var pageRequest = Pagination.ToPageRequest();
        var filter = new DeadStockFilter(
            InactivityDays: InactivityDays,
            SupplierId: SelectedSupplierFilter?.Id,
            OnlyWithoutSupplier: SelectedSupplierFilter?.OnlyWithout ?? false,
            CategoryId: SelectedCategoryFilter?.Id,
            OnlyWithoutCategory: SelectedCategoryFilter?.OnlyWithout ?? false,
            SearchText: SearchText);

        var result = await _handler.HandleAsync(filter, pageRequest, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        Items.Clear();
        foreach (var dto in result.Items)
        {
            var metaParts = new List<string>(3);
            if (!string.IsNullOrWhiteSpace(dto.Barcode))
            {
                metaParts.Add(dto.Barcode);
            }
            if (!string.IsNullOrWhiteSpace(dto.CategoryName))
            {
                metaParts.Add(dto.CategoryName);
            }
            metaParts.Add(string.IsNullOrWhiteSpace(dto.SupplierName) ? "Sin proveedor" : dto.SupplierName);

            var hasCost = dto.PurchasePrice is > 0m;
            var lastSaleText = dto.DaysSinceLastSale.HasValue
                ? $"Hace {dto.DaysSinceLastSale.Value:N0} días"
                : "Sin ventas";
            var lastSaleDetail = dto.LastSaleAtUtc.HasValue
                ? dto.LastSaleAtUtc.Value.ToLocalTime().ToString("dd/MM/yyyy", EsMxCulture)
                : $"Alta: {dto.CreatedAtUtc.ToLocalTime().ToString("dd/MM/yyyy", EsMxCulture)}";

            Items.Add(new DeadStockItemViewModel(
                ProductId: dto.ProductId,
                Name: dto.Name,
                MetadataText: string.Join(" · ", metaParts),
                StockText: FormatQuantity(dto.CurrentStock, dto.UnitSymbol),
                PurchasePriceText: hasCost ? FormatCurrency(dto.PurchasePrice!.Value) : "Sin costo",
                HasCost: hasCost,
                SalePriceText: FormatCurrency(dto.SalePrice),
                TrappedCapitalText: hasCost ? FormatCurrency(dto.TrappedCapital) : "$0.00",
                LastSaleText: lastSaleText,
                LastSaleDetailText: lastSaleDetail));
        }

        TotalDeadCount = result.TotalCount;
        TotalTrappedCapitalText = FormatCurrency(result.TotalTrappedCapital);
        TotalUnitsText = result.TotalUnits.ToString("0.####", EsMxCulture);
        HasProductsWithoutCost = result.ProductsWithoutCostCount > 0;
        MissingCostNoteText = result.ProductsWithoutCostCount == 1
            ? "1 producto sin costo registrado no suma capital atrapado."
            : $"{result.ProductsWithoutCostCount:N0} productos sin costo registrado no suman capital atrapado.";

        Pagination.UpdateTotals(result.TotalCount, pageRequest.NormalizedPageNumber);
        IsEmpty = result.TotalCount == 0;
        HasItems = result.TotalCount > 0;
    }
}
