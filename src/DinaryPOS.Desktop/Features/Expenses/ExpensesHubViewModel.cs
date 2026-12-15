using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Desktop.Common;

namespace DinaryPOS.Desktop.Features.Expenses;

public sealed partial class ExpensesHubViewModel : PageViewModelBase
{
    private readonly ExpenseHistoryViewModel _historyViewModel;
    private readonly ExpenseCategoriesViewModel _categoriesViewModel;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsHistoryTab))]
    [NotifyPropertyChangedFor(nameof(IsCategoriesTab))]
    [NotifyPropertyChangedFor(nameof(ActiveTabViewModel))]
    private string _activeTab = "history";

    public ExpensesHubViewModel(
        ExpenseHistoryViewModel historyViewModel,
        ExpenseCategoriesViewModel categoriesViewModel)
    {
        _historyViewModel = historyViewModel;
        _categoriesViewModel = categoriesViewModel;
    }

    public override string ModuleKey => "expenses";

    public override string Title => "Gastos";

    public override string Subtitle => string.Empty;

    public override string IconData => AppIcons.Expenses;

    public override string StatusLabel => "Activo";

    public bool IsHistoryTab => ActiveTab == "history";

    public bool IsCategoriesTab => ActiveTab == "categories";

    public PageViewModelBase ActiveTabViewModel => ActiveTab switch
    {
        "categories" => _categoriesViewModel,
        _ => _historyViewModel,
    };

    public override void OnNavigatedTo() => ActiveTabViewModel.OnNavigatedTo();

    [RelayCommand]
    private void SelectTab(string tab)
    {
        if (ActiveTab == tab)
        {
            return;
        }

        ActiveTab = tab;
        ActiveTabViewModel.OnNavigatedTo();
    }
}
