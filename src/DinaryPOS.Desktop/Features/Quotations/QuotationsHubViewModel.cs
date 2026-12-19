using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Desktop.Common;
using DinaryPOS.Desktop.Features.Pos;
using DinaryPOS.Desktop.Navigation;

namespace DinaryPOS.Desktop.Features.Quotations;

public sealed partial class QuotationsHubViewModel : PageViewModelBase
{
    private readonly PendingQuotationsViewModel _pendingViewModel;
    private readonly CompletedQuotationsViewModel _completedViewModel;
    private readonly PosViewModel _posViewModel;
    private readonly INavigationService _navigationService;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPendingTab))]
    [NotifyPropertyChangedFor(nameof(IsCompletedTab))]
    [NotifyPropertyChangedFor(nameof(ActiveContentViewModel))]
    private string _activeTab = "pending";

    public QuotationsHubViewModel(
        PendingQuotationsViewModel pendingViewModel,
        CompletedQuotationsViewModel completedViewModel,
        PosViewModel posViewModel,
        INavigationService navigationService)
    {
        _pendingViewModel = pendingViewModel;
        _completedViewModel = completedViewModel;
        _posViewModel = posViewModel;
        _navigationService = navigationService;

        _pendingViewModel.EditRequested += (_, quotationId) => _ = OpenInPosAsync(quotationId, openPaymentImmediately: false);
        _pendingViewModel.ChargeRequested += (_, quotationId) => _ = OpenInPosAsync(quotationId, openPaymentImmediately: true);
    }

    public override string ModuleKey => "quotations";

    public override string Title => "Cotizaciones";

    public override string Subtitle => string.Empty;

    public override string IconData => AppIcons.Quotation;

    public override string StatusLabel => "Activo";

    public bool IsPendingTab => ActiveTab == "pending";

    public bool IsCompletedTab => ActiveTab == "completed";

    public PageViewModelBase ActiveContentViewModel => ActiveTab switch
    {
        "completed" => _completedViewModel,
        _ => _pendingViewModel,
    };

    public override void OnNavigatedTo()
        => ActiveContentViewModel.OnNavigatedTo();

    [RelayCommand]
    private void SelectTab(string tab)
    {
        if (ActiveTab == tab)
        {
            return;
        }

        ActiveTab = tab;
        ActiveContentViewModel.OnNavigatedTo();
    }

    private async Task OpenInPosAsync(Guid quotationId, bool openPaymentImmediately)
    {
        var loaded = await _posViewModel.LoadQuotationAsync(quotationId, openPaymentImmediately);
        if (loaded)
        {
            _navigationService.NavigateTo<PosViewModel>();
        }
    }
}
