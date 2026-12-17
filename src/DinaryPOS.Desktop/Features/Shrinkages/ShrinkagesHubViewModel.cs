using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Desktop.Common;

namespace DinaryPOS.Desktop.Features.Shrinkages;

public sealed partial class ShrinkagesHubViewModel : PageViewModelBase
{
    private readonly ShrinkageDraftsViewModel _draftsViewModel;
    private readonly ShrinkageCreateViewModel _createViewModel;
    private readonly CompletedShrinkagesViewModel _completedViewModel;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDraftsTab))]
    [NotifyPropertyChangedFor(nameof(IsCompletedTab))]
    [NotifyPropertyChangedFor(nameof(ActiveContentViewModel))]
    private string _activeTab = "drafts";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowTabStrip))]
    [NotifyPropertyChangedFor(nameof(ActiveContentViewModel))]
    private bool _isCreatingShrinkage;

    public ShrinkagesHubViewModel(
        ShrinkageDraftsViewModel draftsViewModel,
        ShrinkageCreateViewModel createViewModel,
        CompletedShrinkagesViewModel completedViewModel)
    {
        _draftsViewModel = draftsViewModel;
        _createViewModel = createViewModel;
        _completedViewModel = completedViewModel;

        _draftsViewModel.NewShrinkageRequested += (_, _) => _ = OpenNewShrinkageAsync();
        _draftsViewModel.EditDraftRequested += (_, shrinkageId) => _ = OpenEditDraftAsync(shrinkageId);
        _draftsViewModel.DraftCompleted += (_, _) => OpenCompletedAfterSave();
        _createViewModel.BackRequested += (_, _) => ReturnToDrafts();
        _createViewModel.ShrinkageSavedAsDraft += (_, _) => ReturnToDrafts();
        _createViewModel.ShrinkageCompleted += (_, _) => OpenCompletedAfterSave();
    }

    public override string ModuleKey => "shrinkages";

    public override string Title => "Mermas";

    public override string Subtitle => string.Empty;

    public override string IconData => AppIcons.Shrinkage;

    public override string StatusLabel => "Activo";

    public bool ShowTabStrip => !IsCreatingShrinkage;

    public bool IsDraftsTab => !IsCreatingShrinkage && ActiveTab == "drafts";

    public bool IsCompletedTab => !IsCreatingShrinkage && ActiveTab == "completed";

    public bool HasPendingAutoSaveDraft => IsCreatingShrinkage && _createViewModel.CanAutoSaveDraft;

    public Task AutoSavePendingDraftAsync()
        => IsCreatingShrinkage ? _createViewModel.AutoSaveDraftSilentlyAsync() : Task.CompletedTask;

    public PageViewModelBase ActiveContentViewModel => IsCreatingShrinkage
        ? _createViewModel
        : ActiveTab switch
        {
            "completed" => _completedViewModel,
            _ => _draftsViewModel,
        };

    public override void OnNavigatedTo()
    {
        if (IsCreatingShrinkage)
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
        if (!IsCreatingShrinkage && ActiveTab == tab)
        {
            return;
        }

        IsCreatingShrinkage = false;
        ActiveTab = tab;
        ActiveContentViewModel.OnNavigatedTo();
    }

    private Task OpenNewShrinkageAsync()
    {
        IsCreatingShrinkage = true;
        return _createViewModel.LoadNewAsync();
    }

    private Task OpenEditDraftAsync(Guid shrinkageId)
    {
        IsCreatingShrinkage = true;
        return _createViewModel.LoadDraftAsync(shrinkageId);
    }

    private void ReturnToDrafts()
    {
        IsCreatingShrinkage = false;
        ActiveTab = "drafts";
        _draftsViewModel.OnNavigatedTo();
    }

    private void OpenCompletedAfterSave()
    {
        IsCreatingShrinkage = false;
        ActiveTab = "completed";
        _completedViewModel.OnNavigatedTo();
    }
}
