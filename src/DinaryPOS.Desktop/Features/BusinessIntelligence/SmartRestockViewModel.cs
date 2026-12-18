using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Features.BusinessIntelligence.GetSmartRestock;
using DinaryPOS.Application.Features.Inventory.GetInventoryLookups;
using DinaryPOS.Desktop.Common;

namespace DinaryPOS.Desktop.Features.BusinessIntelligence;

public sealed record SmartRestockItemViewModel(
    Guid ProductId,
    string Name,
    string? Barcode,
    string UnitSymbol,
    string MetadataText,
    string StockText,
    string Sold30DaysText,
    string DailyDemandText,
    string CoverageText,
    string SuggestedQtyText,
    string EstimatedCostText,
    bool HasEstimatedCost,
    string GrossProfit30DaysText,
    bool HasGrossProfit,
    string StatusLabel,
    bool IsDesynchronized,
    bool IsUrgentOrOut);

public sealed partial class SmartRestockViewModel : BiTableViewModelBase
{
    private readonly GetSmartRestockHandler _handler;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Is7DaysSelected))]
    [NotifyPropertyChangedFor(nameof(Is14DaysSelected))]
    [NotifyPropertyChangedFor(nameof(Is30DaysSelected))]
    [NotifyPropertyChangedFor(nameof(HorizonSubtitle))]
    private int _coverageDays = 7;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAllStatusSelected))]
    [NotifyPropertyChangedFor(nameof(IsRestockStatusSelected))]
    [NotifyPropertyChangedFor(nameof(IsReviewStatusSelected))]
    private SmartRestockStatusFilter _statusFilter = SmartRestockStatusFilter.All;

    [ObservableProperty]
    private string _allStatusChipText = "Todos (0)";

    [ObservableProperty]
    private string _restockStatusChipText = "Por resurtir (0)";

    [ObservableProperty]
    private string _reviewStatusChipText = "Revisar conteo (0)";

    [ObservableProperty]
    private int _totalMatchingCount;

    [ObservableProperty]
    private string _restockSummarySubtext = "0 por resurtir · 0 por revisar";

    [ObservableProperty]
    private string _totalEstimatedCostText = "$0.00";

    public SmartRestockViewModel(
        GetSmartRestockHandler handler,
        GetInventoryLookupsHandler? getLookups = null)
        : base(getLookups)
    {
        _handler = handler;
    }

    public override string ModuleKey => "business-intelligence";
    public override string Title => "Resurtido";
    public override string Subtitle => string.Empty;
    public override string IconData => AppIcons.Inventory;

    public ObservableCollection<SmartRestockItemViewModel> Items { get; } = [];

    public bool Is7DaysSelected => CoverageDays == 7;
    public bool Is14DaysSelected => CoverageDays == 14;
    public bool Is30DaysSelected => CoverageDays == 30;

    public bool IsAllStatusSelected => StatusFilter == SmartRestockStatusFilter.All;
    public bool IsRestockStatusSelected => StatusFilter == SmartRestockStatusFilter.Restock;
    public bool IsReviewStatusSelected => StatusFilter == SmartRestockStatusFilter.ReviewCount;

    public string HorizonSubtitle => $"Para cubrir {CoverageDays} días de venta";

    [RelayCommand]
    private void SetCoverageDays(string daysText)
    {
        if (!int.TryParse(daysText, out var days) || CoverageDays == days)
        {
            return;
        }

        CoverageDays = days;
        TriggerReloadFromFirstPage();
    }

    [RelayCommand]
    private void SetStatusFilter(string statusKey)
    {
        var next = statusKey switch
        {
            "restock" => SmartRestockStatusFilter.Restock,
            "review" => SmartRestockStatusFilter.ReviewCount,
            _ => SmartRestockStatusFilter.All,
        };

        if (StatusFilter == next)
        {
            return;
        }

        StatusFilter = next;
        TriggerReloadFromFirstPage();
    }

    protected override async Task FetchDataAsync(CancellationToken cancellationToken)
    {
        var pageRequest = Pagination.ToPageRequest();
        var filter = new SmartRestockFilter(
            CoverageDays: CoverageDays,
            StatusFilter: StatusFilter,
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

            var coverageText = dto.IsDesynchronized
                ? "Negativo"
                : dto.DaysOfCoverage.HasValue
                    ? $"{dto.DaysOfCoverage.Value.ToString("0.#", EsMxCulture)} días"
                    : "0 días";

            var suggestedText = dto.SuggestedOrderQty > 0m
                ? $"+{FormatQuantity(dto.SuggestedOrderQty, dto.UnitSymbol)}"
                : "0";

            Items.Add(new SmartRestockItemViewModel(
                ProductId: dto.ProductId,
                Name: dto.Name,
                Barcode: dto.Barcode,
                UnitSymbol: dto.UnitSymbol,
                MetadataText: string.Join(" · ", metaParts),
                StockText: FormatQuantity(dto.CurrentStock, dto.UnitSymbol),
                Sold30DaysText: FormatQuantity(dto.SoldLast30Days, dto.UnitSymbol),
                DailyDemandText: $"{dto.DailyDemand.ToString("0.##", EsMxCulture)}/día",
                CoverageText: coverageText,
                SuggestedQtyText: suggestedText,
                EstimatedCostText: dto.EstimatedOrderCost.HasValue ? FormatCurrency(dto.EstimatedOrderCost.Value) : "Sin costo",
                HasEstimatedCost: dto.EstimatedOrderCost.HasValue,
                GrossProfit30DaysText: dto.GrossProfitLast30Days.HasValue ? FormatCurrency(dto.GrossProfitLast30Days.Value) : "Sin costo",
                HasGrossProfit: dto.GrossProfitLast30Days.HasValue,
                StatusLabel: dto.StatusLabel,
                IsDesynchronized: dto.IsDesynchronized,
                IsUrgentOrOut: !dto.IsDesynchronized && (dto.IsOutOfStock || dto.DaysOfCoverage is <= 3m)));
        }

        TotalMatchingCount = result.TotalCount;
        AllStatusChipText = $"Todos ({result.AllCount:N0})";
        RestockStatusChipText = $"Por resurtir ({result.RestockCount:N0})";
        ReviewStatusChipText = $"Revisar conteo ({result.ReviewCount:N0})";
        RestockSummarySubtext = $"{result.RestockCount:N0} por resurtir · {result.ReviewCount:N0} por revisar conteo";
        TotalEstimatedCostText = FormatCurrency(result.TotalEstimatedCost);

        Pagination.UpdateTotals(result.TotalCount, pageRequest.NormalizedPageNumber);
        IsEmpty = result.TotalCount == 0;
        HasItems = result.TotalCount > 0;
    }
}
