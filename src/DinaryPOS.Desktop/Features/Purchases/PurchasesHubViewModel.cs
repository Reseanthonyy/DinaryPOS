using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Desktop.Common;

namespace DinaryPOS.Desktop.Features.Purchases;

public sealed partial class PurchasesHubViewModel : PageViewModelBase
{
    private readonly PurchaseDraftsViewModel _draftsViewModel;
    private readonly PurchaseCreateViewModel _createViewModel;
    private readonly CompletedPurchasesViewModel _completedViewModel;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDraftsTab))]
    [NotifyPropertyChangedFor(nameof(IsCompletedTab))]
    [NotifyPropertyChangedFor(nameof(ActiveContentViewModel))]
    private string _activeTab = "drafts";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowTabStrip))]
    [NotifyPropertyChangedFor(nameof(ActiveContentViewModel))]
    private bool _isCreatingPurchase;

    public PurchasesHubViewModel(
        PurchaseDraftsViewModel draftsViewModel,
        PurchaseCreateViewModel createViewModel,
        CompletedPurchasesViewModel completedViewModel)
    {
        _draftsViewModel = draftsViewModel;
        _createViewModel = createViewModel;
        _completedViewModel = completedViewModel;

        _draftsViewModel.NewPurchaseRequested += (_, _) => _ = OpenNewPurchaseAsync();
        _draftsViewModel.EditDraftRequested += (_, purchaseId) => _ = OpenEditDraftAsync(purchaseId);
        _createViewModel.BackRequested += (_, _) => ReturnToDrafts();
        _createViewModel.PurchaseSavedAsDraft += (_, _) => ReturnToDrafts();
        _createViewModel.PurchaseCompleted += (_, _) => OpenCompletedAfterSave();
    }

    public override string ModuleKey => "purchases";

    public override string Title => "Compras";

    public override string Subtitle => "Registro de compras en borrador e historial de compras realizadas.";

    public override string IconData => AppIcons.Purchases;

    public override string StatusLabel => "Activo";

    public bool ShowTabStrip => !IsCreatingPurchase;

    public bool IsDraftsTab => !IsCreatingPurchase && ActiveTab == "drafts";

    public bool IsCompletedTab => !IsCreatingPurchase && ActiveTab == "completed";

    public bool HasPendingAutoSaveDraft => IsCreatingPurchase && _createViewModel.CanAutoSaveDraft;

    public Task AutoSavePendingDraftAsync()
        => IsCreatingPurchase ? _createViewModel.AutoSaveDraftSilentlyAsync() : Task.CompletedTask;

    public PageViewModelBase ActiveContentViewModel => IsCreatingPurchase
        ? _createViewModel
        : ActiveTab switch
        {
            "completed" => _completedViewModel,
            _ => _draftsViewModel,
        };

    public override void OnNavigatedTo()
    {
        if (IsCreatingPurchase)
        {
            _ = _createViewModel.RefreshCatalogPreservingEditsAsync();
        }
        else
        {
            ActiveContentViewModel.OnNavigatedTo();
        }
    }

    [RelayCommand]
    private void SelectTab(string tab)
    {
        if (!IsCreatingPurchase && ActiveTab == tab)
        {
            return;
        }

        IsCreatingPurchase = false;
        ActiveTab = tab;
        ActiveContentViewModel.OnNavigatedTo();
    }

    private Task OpenNewPurchaseAsync()
    {
        IsCreatingPurchase = true;
        return _createViewModel.LoadNewAsync();
    }

    private Task OpenEditDraftAsync(Guid purchaseId)
    {
        IsCreatingPurchase = true;
        return _createViewModel.LoadDraftAsync(purchaseId);
    }

    private void ReturnToDrafts()
    {
        IsCreatingPurchase = false;
        ActiveTab = "drafts";
        _draftsViewModel.OnNavigatedTo();
    }

    private void OpenCompletedAfterSave()
    {
        IsCreatingPurchase = false;
        ActiveTab = "completed";
        _completedViewModel.OnNavigatedTo();
    }
}
