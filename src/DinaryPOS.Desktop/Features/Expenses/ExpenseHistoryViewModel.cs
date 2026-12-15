using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Features.Expenses.ConfirmRecurringPayment;
using DinaryPOS.Application.Features.Expenses.DeleteExpense;
using DinaryPOS.Application.Features.Expenses.GetExpenseCategories;
using DinaryPOS.Application.Features.Expenses.GetExpenses;
using DinaryPOS.Application.Features.Expenses.ProcessDueRecurringExpenses;
using DinaryPOS.Application.Features.Expenses.SaveExpense;
using DinaryPOS.Application.Features.Expenses.SkipRecurringPeriod;
using DinaryPOS.Desktop.Common;
using DinaryPOS.Desktop.Controls;
using DinaryPOS.Desktop.Services;
using DinaryPOS.Domain.Expenses;

namespace DinaryPOS.Desktop.Features.Expenses;

public sealed record ExpenseCategoryOption(Guid? Id, string Name)
{
    public override string ToString() => Name;
}

public sealed record ExpenseFrequencyOption(ExpenseFrequency Value, string Label)
{
    public override string ToString() => Label;
}

public sealed partial class DueReminderRowViewModel : ObservableObject
{
    private readonly Func<DueReminderRowViewModel, Task> _onConfirmPayment;
    private readonly Func<DueReminderRowViewModel, Task> _onSkipPeriod;

    public DueReminderRowViewModel(
        DueRecurringExpenseDto dto,
        DateOnly today,
        Func<DueReminderRowViewModel, Task> onConfirmPayment,
        Func<DueReminderRowViewModel, Task> onSkipPeriod)
    {
        Dto = dto;
        _onConfirmPayment = onConfirmPayment;
        _onSkipPeriod = onSkipPeriod;

        var daysDiff = dto.DueDate.DayNumber - today.DayNumber;
        BadgeText = daysDiff switch
        {
            < 0 => "Vencido",
            0 => "Vence hoy",
            1 => "Vence mañana",
            _ => $"En {daysDiff} días",
        };
    }

    public DueRecurringExpenseDto Dto { get; }

    public Guid Id => Dto.Id;

    public string Concept => Dto.Concept;

    public string CategoryName => Dto.CategoryName;

    public bool IsOverdue => Dto.IsOverdue;

    public string BadgeText { get; }

    public string DueDateDisplay => Dto.DueDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    public string PeriodLabel => RecurringExpensesViewModel.FormatPeriod(Dto.Period);

    public string AmountHint => Dto.DefaultAmount.HasValue
        ? $"Base: ${Dto.DefaultAmount.Value:N2}"
        : "Monto variable";

    public string MetaDisplay => $"{CategoryName} · {PeriodLabel} · {DueDateDisplay} · {AmountHint}";

    [RelayCommand]
    private Task ConfirmPaymentAsync() => _onConfirmPayment(this);

    [RelayCommand]
    private Task SkipPeriodAsync() => _onSkipPeriod(this);
}

public sealed partial class ExpenseRowViewModel : ObservableObject
{
    private readonly Action<ExpenseRowViewModel> _onRepeat;
    private readonly Action<ExpenseRowViewModel> _onEdit;
    private readonly Action<ExpenseRowViewModel> _onDelete;

    public ExpenseRowViewModel(
        ExpenseDto dto,
        Action<ExpenseRowViewModel> onRepeat,
        Action<ExpenseRowViewModel> onEdit,
        Action<ExpenseRowViewModel> onDelete)
    {
        Dto = dto;
        _onRepeat = onRepeat;
        _onEdit = onEdit;
        _onDelete = onDelete;
    }

    public ExpenseDto Dto { get; }

    public Guid Id => Dto.Id;

    public string DateDisplay => Dto.ExpenseDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    public string Concept => Dto.Concept;

    public string? Notes => Dto.Notes;

    public bool HasNotes => !string.IsNullOrWhiteSpace(Dto.Notes);

    public string CategoryName => Dto.CategoryName;

    public string UserDisplay => string.IsNullOrWhiteSpace(Dto.UserName)
        ? "—"
        : Dto.UserName;

    public string AmountText => $"${Dto.Amount:N2}";

    public string FrequencyLabel => Dto.Frequency switch
    {
        ExpenseFrequency.FixedMonthly => "Mensual fijo",
        ExpenseFrequency.VariableMonthly => "Mensual variable",
        _ => "Único",
    };

    public bool IsFixed => Dto.Frequency == ExpenseFrequency.FixedMonthly;

    public bool IsVariable => Dto.Frequency == ExpenseFrequency.VariableMonthly;

    public bool IsOneTime => Dto.Frequency == ExpenseFrequency.OneTime;

    public bool IsFromCashRegister => Dto.IsFromCashRegister;

    public bool CanDelete => !Dto.IsFromCashRegister;

    public string OriginBadgeText => string.IsNullOrWhiteSpace(Dto.CashRegisterFolioSnapshot)
        ? "Retiro de caja"
        : $"Retiro de caja {Dto.CashRegisterFolioSnapshot}";

    [RelayCommand]
    private void Repeat() => _onRepeat(this);

    [RelayCommand]
    private void Edit() => _onEdit(this);

    [RelayCommand]
    private void RequestDelete() => _onDelete(this);
}

public sealed partial class ExpenseHistoryViewModel : PageViewModelBase
{
    private static readonly ExpenseCategoryOption AllCategoriesOption = new(null, "Todas las categorías");
    private static readonly ExpenseCategoryOption NoCategoryOption = new(null, "Sin categoría");

    private readonly GetExpensesHandler _getExpenses;
    private readonly GetExpenseCategoriesHandler _getCategories;
    private readonly SaveExpenseHandler _saveExpense;
    private readonly DeleteExpenseHandler _deleteExpense;
    private readonly ProcessDueRecurringExpensesHandler _processRecurring;
    private readonly ConfirmRecurringPaymentHandler _confirmRecurring;
    private readonly SkipRecurringPeriodHandler _skipRecurring;
    private readonly TimeProvider _timeProvider;
    private readonly IToastService _toast;

    private int _loadVersion;
    private CancellationTokenSource? _searchDebounceCts;
    private CancellationTokenSource? _loadCts;
    private bool _suppressFilterReload;
    private Guid? _editingExpenseId;
    private Guid? _confirmingRecurringId;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTodaySelected))]
    [NotifyPropertyChangedFor(nameof(IsWeekSelected))]
    [NotifyPropertyChangedFor(nameof(IsMonthSelected))]
    [NotifyPropertyChangedFor(nameof(IsAllSelected))]
    [NotifyPropertyChangedFor(nameof(IsCustomSelected))]
    private string _datePreset = "month";

    [ObservableProperty]
    private DateTime? _customFromDate = DateTime.Today;

    [ObservableProperty]
    private DateTime? _customToDate = DateTime.Today;

    [ObservableProperty]
    private ExpenseCategoryOption? _selectedFilterCategory = AllCategoriesOption;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private bool _isSaving;

    [ObservableProperty]
    private int _expensesCount;

    [ObservableProperty]
    private string _totalAmountText = "$0.00";

    // Create / Edit / Repeat / Confirm payment modal
    [ObservableProperty]
    private bool _isEditorOpen;

    [ObservableProperty]
    private string _editorTitle = "Nuevo gasto";

    [ObservableProperty]
    private string _editorConcept = string.Empty;

    [ObservableProperty]
    private ExpenseCategoryOption? _selectedEditorCategory = NoCategoryOption;

    [ObservableProperty]
    private string _editorAmountText = string.Empty;

    [ObservableProperty]
    private DateTime? _editorDate = DateTime.Today;

    [ObservableProperty]
    private ExpenseFrequencyOption _selectedEditorFrequency;

    [ObservableProperty]
    private string _editorNotes = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasEditorError))]
    private string? _editorError;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditorAmountEditable))]
    private bool _isEditingCashRegisterExpense;

    [ObservableProperty]
    private string _editorCashRegisterOriginHint = string.Empty;

    public bool IsEditorAmountEditable => !IsEditingCashRegisterExpense;

    // Delete confirmation
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDeleteConfirmOpen))]
    [NotifyPropertyChangedFor(nameof(DeleteConfirmTitle))]
    [NotifyPropertyChangedFor(nameof(DeleteConfirmMessage))]
    private ExpenseRowViewModel? _pendingDelete;

    public ExpenseHistoryViewModel(
        GetExpensesHandler getExpenses,
        GetExpenseCategoriesHandler getCategories,
        SaveExpenseHandler saveExpense,
        DeleteExpenseHandler deleteExpense,
        ProcessDueRecurringExpensesHandler processRecurring,
        ConfirmRecurringPaymentHandler confirmRecurring,
        SkipRecurringPeriodHandler skipRecurring,
        TimeProvider timeProvider,
        IToastService toast)
    {
        _getExpenses = getExpenses;
        _getCategories = getCategories;
        _saveExpense = saveExpense;
        _deleteExpense = deleteExpense;
        _processRecurring = processRecurring;
        _confirmRecurring = confirmRecurring;
        _skipRecurring = skipRecurring;
        _timeProvider = timeProvider;
        _toast = toast;

        FrequencyOptions =
        [
            new(ExpenseFrequency.OneTime, "Único"),
            new(ExpenseFrequency.FixedMonthly, "Mensual fijo"),
            new(ExpenseFrequency.VariableMonthly, "Mensual variable"),
        ];
        _selectedEditorFrequency = FrequencyOptions[0];
        Pagination = new PaginationStateViewModel(() => _ = LoadExpensesAsync(), defaultPageSize: 25);
    }

    public PaginationStateViewModel Pagination { get; }

    public override string ModuleKey => "expenses-history";

    public override string Title => "Historial de gastos";

    public override string Subtitle => string.Empty;

    public override string IconData => AppIcons.Expenses;

    public ObservableCollection<DueReminderRowViewModel> DueReminders { get; } = [];

    public ObservableCollection<ExpenseRowViewModel> Expenses { get; } = [];

    public ObservableCollection<ExpenseCategoryOption> FilterCategoryOptions { get; } = [AllCategoriesOption];

    public ObservableCollection<ExpenseCategoryOption> EditorCategoryOptions { get; } = [NoCategoryOption];

    public IReadOnlyList<ExpenseFrequencyOption> FrequencyOptions { get; }

    public bool HasDueReminders => DueReminders.Count > 0;

    public bool HasExpenses => Expenses.Count > 0;

    public bool IsEmpty => !IsLoading && Expenses.Count == 0;

    public bool HasEditorError => !string.IsNullOrWhiteSpace(EditorError);

    public bool IsDeleteConfirmOpen => PendingDelete is not null;

    public string DeleteConfirmTitle => PendingDelete is null
        ? string.Empty
        : $"¿Eliminar gasto \"{PendingDelete.Concept}\"?";

    public string DeleteConfirmMessage => PendingDelete is null
        ? string.Empty
        : $"Se eliminará definitivamente el gasto de {PendingDelete.AmountText} con fecha {PendingDelete.DateDisplay}.";

    public bool IsTodaySelected => DatePreset == "today";
    public bool IsWeekSelected => DatePreset == "week";
    public bool IsMonthSelected => DatePreset == "month";
    public bool IsAllSelected => DatePreset == "all";
    public bool IsCustomSelected => DatePreset == "custom";

    public override void OnNavigatedTo() => _ = LoadAllAsync();

    partial void OnSearchTextChanged(string value)
    {
        if (!_suppressFilterReload)
        {
            Pagination.ResetToFirstPage();
            _ = DebouncedLoadExpensesAsync();
        }
    }

    partial void OnSelectedFilterCategoryChanged(ExpenseCategoryOption? value)
    {
        if (!_suppressFilterReload)
        {
            Pagination.ResetToFirstPage();
            _ = LoadExpensesAsync();
        }
    }

    partial void OnCustomFromDateChanged(DateTime? value)
    {
        if (!_suppressFilterReload && DatePreset == "custom")
        {
            Pagination.ResetToFirstPage();
            _ = LoadExpensesAsync();
        }
    }

    partial void OnCustomToDateChanged(DateTime? value)
    {
        if (!_suppressFilterReload && DatePreset == "custom")
        {
            Pagination.ResetToFirstPage();
            _ = LoadExpensesAsync();
        }
    }

    [RelayCommand]
    private void SetDatePreset(string preset)
    {
        DatePreset = preset;
        Pagination.ResetToFirstPage();
        _ = LoadExpensesAsync();
    }

    [RelayCommand]
    private void OpenNewExpense()
    {
        _editingExpenseId = null;
        _confirmingRecurringId = null;
        IsEditingCashRegisterExpense = false;
        EditorCashRegisterOriginHint = string.Empty;
        EditorTitle = "Nuevo gasto";
        EditorConcept = string.Empty;
        SelectedEditorCategory = NoCategoryOption;
        EditorAmountText = string.Empty;
        EditorDate = _timeProvider.GetLocalNow().Date;
        SelectedEditorFrequency = FrequencyOptions[0];
        EditorNotes = string.Empty;
        EditorError = null;
        IsEditorOpen = true;
    }

    [RelayCommand]
    private void CancelEditor()
    {
        IsEditorOpen = false;
        EditorError = null;
    }

    [RelayCommand]
    private async Task SaveExpenseAsync()
    {
        if (IsSaving)
        {
            return;
        }

        if (!decimal.TryParse(EditorAmountText?.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var parsedAmount) &&
            !decimal.TryParse(EditorAmountText?.Trim(), NumberStyles.Number, CultureInfo.CurrentCulture, out parsedAmount))
        {
            EditorError = "Ingresa un monto válido mayor a cero.";
            return;
        }

        if (parsedAmount <= 0m)
        {
            EditorError = "El monto del gasto debe ser mayor a cero.";
            return;
        }

        var expenseDate = DateOnly.FromDateTime(EditorDate ?? _timeProvider.GetLocalNow().Date);
        IsSaving = true;
        EditorError = null;

        try
        {
            if (_confirmingRecurringId.HasValue)
            {
                var confirmResult = await _confirmRecurring.HandleAsync(new ConfirmRecurringPaymentRequest(
                    RecurringExpenseId: _confirmingRecurringId.Value,
                    Amount: parsedAmount,
                    ExpenseDate: expenseDate,
                    Notes: EditorNotes));

                if (confirmResult.IsFailure)
                {
                    EditorError = confirmResult.Error.Message;
                    return;
                }

                IsEditorOpen = false;
                _toast.ShowSuccess("Pago programado registrado correctamente.");
                await LoadAllAsync();
                return;
            }

            var saveResult = await _saveExpense.HandleAsync(new SaveExpenseRequest(
                Id: _editingExpenseId,
                Concept: EditorConcept,
                CategoryId: SelectedEditorCategory?.Id,
                Amount: parsedAmount,
                ExpenseDate: expenseDate,
                Frequency: SelectedEditorFrequency.Value,
                Notes: EditorNotes));

            if (saveResult.IsFailure)
            {
                EditorError = saveResult.Error.Message;
                return;
            }

            var wasEdit = _editingExpenseId.HasValue;
            IsEditorOpen = false;
            _toast.ShowSuccess(wasEdit ? "Gasto actualizado." : "Gasto registrado.");
            await LoadExpensesAsync();
        }
        finally
        {
            IsSaving = false;
        }
    }

    [RelayCommand]
    private void CancelDelete() => PendingDelete = null;

    [RelayCommand]
    private async Task ConfirmDeleteAsync()
    {
        var target = PendingDelete;
        if (target is null)
        {
            return;
        }

        var result = await _deleteExpense.HandleAsync(target.Id);
        PendingDelete = null;
        if (result.IsFailure)
        {
            _toast.ShowError(result.Error.Message);
            return;
        }

        _toast.ShowSuccess("Gasto eliminado.");
        await LoadExpensesAsync();
    }

    public async Task LoadAllAsync()
    {
        await RefreshCategoriesAsync();
        await RefreshRecurringAndRemindersAsync();
        await LoadExpensesAsync();
    }

    private async Task RefreshCategoriesAsync()
    {
        var categories = await _getCategories.HandleAsync();
        var previousFilterId = SelectedFilterCategory?.Id;
        var previousEditorId = SelectedEditorCategory?.Id;

        _suppressFilterReload = true;
        try
        {
            FilterCategoryOptions.Clear();
            FilterCategoryOptions.Add(AllCategoriesOption);
            EditorCategoryOptions.Clear();
            EditorCategoryOptions.Add(NoCategoryOption);

            foreach (var cat in categories)
            {
                var opt = new ExpenseCategoryOption(cat.Id, cat.Name);
                FilterCategoryOptions.Add(opt);
                EditorCategoryOptions.Add(opt);
            }

            SelectedFilterCategory = previousFilterId.HasValue
                ? FilterCategoryOptions.FirstOrDefault(o => o.Id == previousFilterId) ?? AllCategoriesOption
                : AllCategoriesOption;

            SelectedEditorCategory = previousEditorId.HasValue
                ? EditorCategoryOptions.FirstOrDefault(o => o.Id == previousEditorId) ?? NoCategoryOption
                : NoCategoryOption;
        }
        finally
        {
            _suppressFilterReload = false;
        }
    }

    private async Task RefreshRecurringAndRemindersAsync()
    {
        var today = DateOnly.FromDateTime(_timeProvider.GetLocalNow().DateTime);
        var summary = await _processRecurring.HandleAsync(today);

        if (summary.AutoRegisteredCount > 0)
        {
            var label = summary.AutoRegisteredCount == 1
                ? "Se registró automáticamente 1 gasto fijo."
                : $"Se registraron automáticamente {summary.AutoRegisteredCount} gastos fijos.";
            _toast.ShowSuccess(label);
        }

        DueReminders.Clear();
        foreach (var reminder in summary.PendingReminders)
        {
            DueReminders.Add(new DueReminderRowViewModel(
                reminder,
                today,
                OpenConfirmReminderModal,
                SkipReminderPeriodAsync));
        }

        OnPropertyChanged(nameof(HasDueReminders));
    }

    private async Task DebouncedLoadExpensesAsync()
    {
        _searchDebounceCts?.Cancel();
        _searchDebounceCts?.Dispose();
        var cts = new CancellationTokenSource();
        _searchDebounceCts = cts;

        try
        {
            await Task.Delay(180, cts.Token);
            if (!cts.IsCancellationRequested)
            {
                await LoadExpensesAsync();
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task LoadExpensesAsync()
    {
        _searchDebounceCts?.Cancel();
        _loadCts?.Cancel();
        _loadCts?.Dispose();
        var cts = new CancellationTokenSource();
        _loadCts = cts;

        var version = ++_loadVersion;
        IsLoading = true;
        OnPropertyChanged(nameof(IsEmpty));

        try
        {
            var (fromDate, toDate) = ResolveDateRange();
            var result = await _getExpenses.HandleAsync(
                new ExpensesFilter(
                    FromDate: fromDate,
                    ToDate: toDate,
                    CategoryId: SelectedFilterCategory?.Id,
                    SearchText: SearchText),
                Pagination.ToPageRequest(),
                cts.Token);

            if (version != _loadVersion || cts.IsCancellationRequested)
            {
                return;
            }

            Expenses.Clear();
            foreach (var dto in result.Rows)
            {
                Expenses.Add(new ExpenseRowViewModel(
                    dto,
                    OpenRepeatModal,
                    OpenEditModal,
                    row => PendingDelete = row));
            }

            ExpensesCount = result.Count;
            TotalAmountText = $"${result.TotalAmount:N2}";
            Pagination.UpdateTotals(result.Count, result.PageNumber);
            OnPropertyChanged(nameof(HasExpenses));
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            if (version == _loadVersion)
            {
                IsLoading = false;
                OnPropertyChanged(nameof(IsEmpty));
            }
        }
    }

    private (DateOnly? FromDate, DateOnly? ToDate) ResolveDateRange()
    {
        var today = DateOnly.FromDateTime(_timeProvider.GetLocalNow().DateTime);
        return DatePreset switch
        {
            "today" => (today, today),
            "week" => (today.AddDays(-6), today),
            "month" => (
                new DateOnly(today.Year, today.Month, 1),
                new DateOnly(today.Year, today.Month, DateTime.DaysInMonth(today.Year, today.Month))),
            "custom" => (
                CustomFromDate.HasValue ? DateOnly.FromDateTime(CustomFromDate.Value) : null,
                CustomToDate.HasValue ? DateOnly.FromDateTime(CustomToDate.Value) : null),
            _ => (null, null),
        };
    }

    private void OpenEditModal(ExpenseRowViewModel row)
    {
        _editingExpenseId = row.Id;
        _confirmingRecurringId = null;
        IsEditingCashRegisterExpense = row.IsFromCashRegister;
        EditorCashRegisterOriginHint = row.IsFromCashRegister
            ? $"Origen: {row.OriginBadgeText}. Puedes editar categoría, concepto o nota; el monto permanece bloqueado para conservar cuadrado el corte."
            : string.Empty;
        EditorTitle = "Editar gasto";
        EditorConcept = row.Concept;
        SelectedEditorCategory = row.Dto.CategoryId.HasValue
            ? EditorCategoryOptions.FirstOrDefault(o => o.Id == row.Dto.CategoryId) ?? NoCategoryOption
            : NoCategoryOption;
        EditorAmountText = row.Dto.Amount.ToString("0.00", CultureInfo.InvariantCulture);
        EditorDate = row.Dto.ExpenseDate.ToDateTime(TimeOnly.MinValue);
        SelectedEditorFrequency = FrequencyOptions.FirstOrDefault(f => f.Value == row.Dto.Frequency) ?? FrequencyOptions[0];
        EditorNotes = row.Notes ?? string.Empty;
        EditorError = null;
        IsEditorOpen = true;
    }

    private void OpenRepeatModal(ExpenseRowViewModel row)
    {
        _editingExpenseId = null;
        _confirmingRecurringId = null;
        IsEditingCashRegisterExpense = false;
        EditorCashRegisterOriginHint = string.Empty;
        EditorTitle = "Repetir gasto";
        EditorConcept = row.Concept;
        SelectedEditorCategory = row.Dto.CategoryId.HasValue
            ? EditorCategoryOptions.FirstOrDefault(o => o.Id == row.Dto.CategoryId) ?? NoCategoryOption
            : NoCategoryOption;
        EditorAmountText = row.Dto.Amount.ToString("0.00", CultureInfo.InvariantCulture);
        EditorDate = _timeProvider.GetLocalNow().Date;
        SelectedEditorFrequency = FrequencyOptions.FirstOrDefault(f => f.Value == row.Dto.Frequency) ?? FrequencyOptions[0];
        EditorNotes = row.Notes ?? string.Empty;
        EditorError = null;
        IsEditorOpen = true;
    }

    private Task OpenConfirmReminderModal(DueReminderRowViewModel reminder)
    {
        _editingExpenseId = null;
        _confirmingRecurringId = reminder.Id;
        IsEditingCashRegisterExpense = false;
        EditorCashRegisterOriginHint = string.Empty;
        EditorTitle = $"Confirmar pago: {reminder.Concept}";
        EditorConcept = reminder.Concept;
        SelectedEditorCategory = reminder.Dto.CategoryId.HasValue
            ? EditorCategoryOptions.FirstOrDefault(o => o.Id == reminder.Dto.CategoryId) ?? NoCategoryOption
            : NoCategoryOption;
        EditorAmountText = reminder.Dto.DefaultAmount.HasValue
            ? reminder.Dto.DefaultAmount.Value.ToString("0.00", CultureInfo.InvariantCulture)
            : string.Empty;
        EditorDate = _timeProvider.GetLocalNow().Date;
        SelectedEditorFrequency = FrequencyOptions.First(f => f.Value ==
            (reminder.Dto.IsFixedAmount ? ExpenseFrequency.FixedMonthly : ExpenseFrequency.VariableMonthly));
        EditorNotes = reminder.Dto.Notes ?? string.Empty;
        EditorError = null;
        IsEditorOpen = true;
        return Task.CompletedTask;
    }

    private async Task SkipReminderPeriodAsync(DueReminderRowViewModel reminder)
    {
        var result = await _skipRecurring.HandleAsync(reminder.Id);
        if (result.IsFailure)
        {
            _toast.ShowError(result.Error.Message);
            return;
        }

        _toast.ShowSuccess($"Periodo omitido para \"{reminder.Concept}\".");
        await RefreshRecurringAndRemindersAsync();
    }
}
