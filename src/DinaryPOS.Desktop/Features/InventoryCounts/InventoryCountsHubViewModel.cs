using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Desktop.Common;

namespace DinaryPOS.Desktop.Features.InventoryCounts;

public sealed partial class InventoryCountsHubViewModel : PageViewModelBase
{
    private readonly InventoryCountDraftsViewModel _draftsViewModel;
    private readonly InventoryCountCreateViewModel _createViewModel;
    private readonly CompletedInventoryCountsViewModel _completedViewModel;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDraftsTab))]
    [NotifyPropertyChangedFor(nameof(IsCompletedTab))]
    [NotifyPropertyChangedFor(nameof(ActiveContentViewModel))]
    private string _activeTab = "drafts";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowTabStrip))]
    [NotifyPropertyChangedFor(nameof(ActiveContentViewModel))]
    private bool _isCreatingCount;

    public InventoryCountsHubViewModel(
        InventoryCountDraftsViewModel draftsViewModel,
        InventoryCountCreateViewModel createViewModel,
        CompletedInventoryCountsViewModel completedViewModel)
    {
        _draftsViewModel = draftsViewModel;
        _createViewModel = createViewModel;
        _completedViewModel = completedViewModel;

        _draftsViewModel.NewCountRequested += (_, _) => _ = OpenNewCountAsync();
        _draftsViewModel.EditDraftRequested += (_, countId) => _ = OpenEditDraftAsync(countId);
        _draftsViewModel.DraftCompleted += (_, _) => OpenCompletedAfterSave();
        _createViewModel.BackRequested += (_, _) => ReturnToDrafts();
        _createViewModel.CountSavedAsDraft += (_, _) => ReturnToDrafts();
        _createViewModel.CountCompleted += (_, _) => OpenCompletedAfterSave();
    }

    public override string ModuleKey => "inventory-counts";

    public override string Title => "Inventariar";

    public override string Subtitle => "Conteo físico en borrador e historial de inventarios concluidos.";

    public override string IconData => AppIcons.InventoryCount;

    public override string StatusLabel => "Activo";

    public bool ShowTabStrip => !IsCreatingCount;

    public bool IsDraftsTab => !IsCreatingCount && ActiveTab == "drafts";

    public bool IsCompletedTab => !IsCreatingCount && ActiveTab == "completed";

    public bool HasPendingAutoSaveDraft => IsCreatingCount && _createViewModel.CanAutoSaveDraft;

    public Task AutoSavePendingDraftAsync()
        => IsCreatingCount ? _createViewModel.AutoSaveDraftSilentlyAsync() : Task.CompletedTask;

    public PageViewModelBase ActiveContentViewModel => IsCreatingCount
        ? _createViewModel
        : ActiveTab switch
        {
            "completed" => _completedViewModel,
            _ => _draftsViewModel,
        };

    public override void OnNavigatedTo()
    {
        if (IsCreatingCount)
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
        if (!IsCreatingCount && ActiveTab == tab)
        {
            return;
        }

        IsCreatingCount = false;
        ActiveTab = tab;
        ActiveContentViewModel.OnNavigatedTo();
    }

    private Task OpenNewCountAsync()
    {
        IsCreatingCount = true;
        return _createViewModel.LoadNewAsync();
    }

    private Task OpenEditDraftAsync(Guid inventoryCountId)
    {
        IsCreatingCount = true;
        return _createViewModel.LoadDraftAsync(inventoryCountId);
    }

    private void ReturnToDrafts()
    {
        IsCreatingCount = false;
        ActiveTab = "drafts";
        _draftsViewModel.OnNavigatedTo();
    }

    private void OpenCompletedAfterSave()
    {
        IsCreatingCount = false;
        ActiveTab = "completed";
        _completedViewModel.OnNavigatedTo();
    }
}
