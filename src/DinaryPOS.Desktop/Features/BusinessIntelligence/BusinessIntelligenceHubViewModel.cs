using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Desktop.Common;

namespace DinaryPOS.Desktop.Features.BusinessIntelligence;

public sealed partial class BusinessIntelligenceHubViewModel : PageViewModelBase
{
    private readonly SmartRestockViewModel _smartRestockViewModel;
    private readonly AbcAnalysisViewModel _abcAnalysisViewModel;
    private readonly DeadStockViewModel _deadStockViewModel;
    private readonly SalesPatternsViewModel _salesPatternsViewModel;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRestockTab))]
    [NotifyPropertyChangedFor(nameof(IsAbcTab))]
    [NotifyPropertyChangedFor(nameof(IsDeadStockTab))]
    [NotifyPropertyChangedFor(nameof(IsPatternsTab))]
    [NotifyPropertyChangedFor(nameof(ActiveContentViewModel))]
    private string _activeTab = "restock";

    public BusinessIntelligenceHubViewModel(
        SmartRestockViewModel smartRestockViewModel,
        AbcAnalysisViewModel abcAnalysisViewModel,
        DeadStockViewModel deadStockViewModel,
        SalesPatternsViewModel salesPatternsViewModel)
    {
        _smartRestockViewModel = smartRestockViewModel;
        _abcAnalysisViewModel = abcAnalysisViewModel;
        _deadStockViewModel = deadStockViewModel;
        _salesPatternsViewModel = salesPatternsViewModel;
    }

    public override string ModuleKey => "business-intelligence";
    public override string Title => "Inteligencia";
    public override string Subtitle => string.Empty;
    public override string IconData => AppIcons.Intelligence;
    public override string StatusLabel => "Activo";

    public bool IsRestockTab => ActiveTab == "restock";
    public bool IsAbcTab => ActiveTab == "abc";
    public bool IsDeadStockTab => ActiveTab == "deadstock";
    public bool IsPatternsTab => ActiveTab == "patterns";

    public PageViewModelBase ActiveContentViewModel => ActiveTab switch
    {
        "abc" => _abcAnalysisViewModel,
        "deadstock" => _deadStockViewModel,
        "patterns" => _salesPatternsViewModel,
        _ => _smartRestockViewModel,
    };

    public override void OnNavigatedTo()
    {
        ActiveContentViewModel.OnNavigatedTo();
    }

    [RelayCommand]
    private void SelectTab(string tabKey)
    {
        var normalized = tabKey is "abc" or "deadstock" or "patterns" ? tabKey : "restock";
        if (ActiveTab == normalized)
        {
            return;
        }

        ActiveTab = normalized;
        ActiveContentViewModel.OnNavigatedTo();
    }
}
