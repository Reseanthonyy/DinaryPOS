using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Desktop.Common;

namespace DinaryPOS.Desktop.Features.Expenses;

public sealed partial class ExpensesHubViewModel : PageViewModelBase
{
    private readonly ExpenseHistoryViewModel _historyViewModel;
    private readonly RecurringExpensesViewModel _recurringViewModel;
    private readonly ExpenseCategoriesViewModel _categoriesViewModel;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsHistoryTab))]
    [NotifyPropertyChangedFor(nameof(IsRecurringTab))]
    [NotifyPropertyChangedFor(nameof(IsCategoriesTab))]
    [NotifyPropertyChangedFor(nameof(ActiveTabViewModel))]
    private string _activeTab = "history";

    public ExpensesHubViewModel(
        ExpenseHistoryViewModel historyViewModel,
        RecurringExpensesViewModel recurringViewModel,
        ExpenseCategoriesViewModel categoriesViewModel)
    {
        _historyViewModel = historyViewModel;
        _recurringViewModel = recurringViewModel;
        _categoriesViewModel = categoriesViewModel;
    }

    public override string ModuleKey => "expenses";

    public override string Title => "Gastos";

    public override string Subtitle => "Control de gastos operativos, gastos programados y categorías.";

    public override string IconData => AppIcons.Expenses;

    public override string StatusLabel => "Activo";

    public bool IsHistoryTab => ActiveTab == "history";

    public bool IsRecurringTab => ActiveTab == "recurring";

    public bool IsCategoriesTab => ActiveTab == "categories";

    public PageViewModelBase ActiveTabViewModel => ActiveTab switch
    {
        "recurring" => _recurringViewModel,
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
