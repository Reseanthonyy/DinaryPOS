using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Features.Expenses.DeleteRecurringExpense;
using DinaryPOS.Application.Features.Expenses.GetExpenseCategories;
using DinaryPOS.Application.Features.Expenses.GetRecurringExpenses;
using DinaryPOS.Application.Features.Expenses.SaveRecurringExpense;
using DinaryPOS.Application.Features.Expenses.ToggleRecurringExpense;
using DinaryPOS.Desktop.Common;
using DinaryPOS.Desktop.Services;
using DinaryPOS.Domain.Expenses;

namespace DinaryPOS.Desktop.Features.Expenses;

public sealed record RecurrencePeriodOption(RecurrencePeriod Value, string Label)
{
    public override string ToString() => Label;
}

public sealed record RecurringModeOption(bool IsFixedAuto, string Label)
{
    public override string ToString() => Label;
}

public sealed partial class RecurringExpenseRowViewModel : ObservableObject
{
    private readonly Action<RecurringExpenseRowViewModel> _onEdit;
    private readonly Func<RecurringExpenseRowViewModel, Task> _onToggleActive;
    private readonly Action<RecurringExpenseRowViewModel> _onDelete;

    public RecurringExpenseRowViewModel(
        RecurringExpenseDto dto,
        Action<RecurringExpenseRowViewModel> onEdit,
        Func<RecurringExpenseRowViewModel, Task> onToggleActive,
        Action<RecurringExpenseRowViewModel> onDelete)
    {
        Dto = dto;
        _onEdit = onEdit;
        _onToggleActive = onToggleActive;
        _onDelete = onDelete;
    }

    public RecurringExpenseDto Dto { get; }

    public Guid Id => Dto.Id;

    public string Concept => Dto.Concept;

    public string CategoryName => Dto.CategoryName;

    public string ModeLabel => Dto.IsFixedAmount && Dto.AutoRegister
        ? "Fijo automático"
        : Dto.IsFixedAmount
            ? "Fijo manual"
            : "Variable con recordatorio";

    public string PeriodLabel => RecurringExpensesViewModel.FormatPeriod(Dto.Period);

    public string AmountDisplay => Dto.DefaultAmount.HasValue
        ? $"${Dto.DefaultAmount.Value:N2}"
        : "Variable";

    public string NextDueDateDisplay => Dto.NextDueDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    public bool IsActive => Dto.IsActive;

    public string StatusText => IsActive ? "Activo" : "Pausado";

    public string ToggleLabel => IsActive ? "Pausar" : "Activar";

    [RelayCommand]
    private void Edit() => _onEdit(this);

    [RelayCommand]
    private Task ToggleActiveAsync() => _onToggleActive(this);

    [RelayCommand]
    private void RequestDelete() => _onDelete(this);
}

public sealed partial class RecurringExpensesViewModel : PageViewModelBase
{
    private static readonly ExpenseCategoryOption NoCategoryOption = new(null, "Sin categoría");

    private readonly GetRecurringExpensesHandler _getRecurring;
    private readonly GetExpenseCategoriesHandler _getCategories;
    private readonly SaveRecurringExpenseHandler _saveRecurring;
    private readonly ToggleRecurringExpenseHandler _toggleRecurring;
    private readonly DeleteRecurringExpenseHandler _deleteRecurring;
    private readonly TimeProvider _timeProvider;
    private readonly IToastService _toast;

    private int _loadVersion;
    private Guid? _editingId;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private bool _isSaving;

    [ObservableProperty]
    private bool _isEditorOpen;

    [ObservableProperty]
    private string _editorTitle = "Nuevo gasto programado";

    [ObservableProperty]
    private string _editorConcept = string.Empty;

    [ObservableProperty]
    private ExpenseCategoryOption? _selectedCategory = NoCategoryOption;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AmountFieldLabel))]
    [NotifyPropertyChangedFor(nameof(AmountPlaceholder))]
    private RecurringModeOption _selectedMode;

    [ObservableProperty]
    private string _editorAmountText = string.Empty;

    [ObservableProperty]
    private RecurrencePeriodOption _selectedPeriod;

    [ObservableProperty]
    private DateTime? _editorNextDueDate = DateTime.Today;

    [ObservableProperty]
    private string _editorNotes = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasEditorError))]
    private string? _editorError;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDeleteConfirmOpen))]
    [NotifyPropertyChangedFor(nameof(DeleteConfirmTitle))]
    [NotifyPropertyChangedFor(nameof(DeleteConfirmMessage))]
    private RecurringExpenseRowViewModel? _pendingDelete;

    public RecurringExpensesViewModel(
        GetRecurringExpensesHandler getRecurring,
        GetExpenseCategoriesHandler getCategories,
        SaveRecurringExpenseHandler saveRecurring,
        ToggleRecurringExpenseHandler toggleRecurring,
        DeleteRecurringExpenseHandler deleteRecurring,
        TimeProvider timeProvider,
        IToastService toast)
    {
        _getRecurring = getRecurring;
        _getCategories = getCategories;
        _saveRecurring = saveRecurring;
        _toggleRecurring = toggleRecurring;
        _deleteRecurring = deleteRecurring;
        _timeProvider = timeProvider;
        _toast = toast;

        ModeOptions =
        [
            new(true, "Fijo automático (se registra solo en la fecha)"),
            new(false, "Variable con recordatorio (te avisa para capturar el monto real)"),
        ];
        _selectedMode = ModeOptions[0];

        PeriodOptions =
        [
            new(RecurrencePeriod.Weekly, "Semanal"),
            new(RecurrencePeriod.Biweekly, "Quincenal"),
            new(RecurrencePeriod.Monthly, "Mensual"),
            new(RecurrencePeriod.Bimonthly, "Bimestral"),
            new(RecurrencePeriod.Annual, "Anual"),
        ];
        _selectedPeriod = PeriodOptions[2];
    }

    public override string ModuleKey => "expenses-recurring";

    public override string Title => "Gastos programados";

    public override string Subtitle => string.Empty;

    public override string IconData => AppIcons.CalendarClock;

    public ObservableCollection<RecurringExpenseRowViewModel> Rules { get; } = [];

    public ObservableCollection<ExpenseCategoryOption> CategoryOptions { get; } = [NoCategoryOption];

    public IReadOnlyList<RecurringModeOption> ModeOptions { get; }

    public IReadOnlyList<RecurrencePeriodOption> PeriodOptions { get; }

    public bool HasRules => Rules.Count > 0;

    public bool IsEmpty => !IsLoading && Rules.Count == 0;

    public bool HasEditorError => !string.IsNullOrWhiteSpace(EditorError);

    public string AmountFieldLabel => SelectedMode.IsFixedAuto
        ? "Monto fijo ($)"
        : "Monto base aproximado (opcional)";

    public string AmountPlaceholder => SelectedMode.IsFixedAuto
        ? "Ej. 350.00"
        : "Déjalo vacío si cambia cada recibo";

    public bool IsDeleteConfirmOpen => PendingDelete is not null;

    public string DeleteConfirmTitle => PendingDelete is null
        ? string.Empty
        : $"¿Eliminar regla \"{PendingDelete.Concept}\"?";

    public string DeleteConfirmMessage => PendingDelete is null
        ? string.Empty
        : "Los gastos ya registrados en el historial se conservarán intactos.";

    public static string FormatPeriod(RecurrencePeriod period) => period switch
    {
        RecurrencePeriod.Weekly => "Semanal",
        RecurrencePeriod.Biweekly => "Quincenal",
        RecurrencePeriod.Monthly => "Mensual",
        RecurrencePeriod.Bimonthly => "Bimestral",
        RecurrencePeriod.Annual => "Anual",
        _ => "Mensual",
    };

    public override void OnNavigatedTo() => _ = LoadAsync();

    [RelayCommand]
    private void OpenNewRule()
    {
        _editingId = null;
        EditorTitle = "Nuevo gasto programado";
        EditorConcept = string.Empty;
        SelectedCategory = NoCategoryOption;
        SelectedMode = ModeOptions[0];
        EditorAmountText = string.Empty;
        SelectedPeriod = PeriodOptions[2];
        EditorNextDueDate = _timeProvider.GetLocalNow().Date;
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
    private async Task SaveRuleAsync()
    {
        if (IsSaving)
        {
            return;
        }

        decimal? parsedAmount = null;
        if (!string.IsNullOrWhiteSpace(EditorAmountText))
        {
            if (!decimal.TryParse(EditorAmountText.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var val) &&
                !decimal.TryParse(EditorAmountText.Trim(), NumberStyles.Number, CultureInfo.CurrentCulture, out val))
            {
                EditorError = "Ingresa un monto numérico válido.";
                return;
            }

            parsedAmount = val;
        }

        var nextDueDate = DateOnly.FromDateTime(EditorNextDueDate ?? _timeProvider.GetLocalNow().Date);
        var isFixed = SelectedMode.IsFixedAuto;

        IsSaving = true;
        EditorError = null;
        try
        {
            var result = await _saveRecurring.HandleAsync(new SaveRecurringExpenseRequest(
                Id: _editingId,
                Concept: EditorConcept,
                CategoryId: SelectedCategory?.Id,
                IsFixedAmount: isFixed,
                DefaultAmount: parsedAmount,
                Period: SelectedPeriod.Value,
                NextDueDate: nextDueDate,
                AutoRegister: isFixed,
                Notes: EditorNotes));

            if (result.IsFailure)
            {
                EditorError = result.Error.Message;
                return;
            }

            var wasEdit = _editingId.HasValue;
            IsEditorOpen = false;
            _toast.ShowSuccess(wasEdit ? "Regla actualizada." : "Gasto programado creado.");
            await LoadAsync();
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

        var result = await _deleteRecurring.HandleAsync(target.Id);
        PendingDelete = null;
        if (result.IsFailure)
        {
            _toast.ShowError(result.Error.Message);
            return;
        }

        _toast.ShowSuccess("Gasto programado eliminado.");
        await LoadAsync();
    }

    public async Task LoadAsync()
    {
        var version = ++_loadVersion;
        IsLoading = true;
        OnPropertyChanged(nameof(IsEmpty));

        try
        {
            var categoriesTask = _getCategories.HandleAsync();
            var rulesTask = _getRecurring.HandleAsync();
            await Task.WhenAll(categoriesTask, rulesTask);

            if (version != _loadVersion)
            {
                return;
            }

            var prevCatId = SelectedCategory?.Id;
            CategoryOptions.Clear();
            CategoryOptions.Add(NoCategoryOption);
            foreach (var cat in await categoriesTask)
            {
                CategoryOptions.Add(new ExpenseCategoryOption(cat.Id, cat.Name));
            }

            SelectedCategory = prevCatId.HasValue
                ? CategoryOptions.FirstOrDefault(o => o.Id == prevCatId) ?? NoCategoryOption
                : NoCategoryOption;

            Rules.Clear();
            foreach (var dto in await rulesTask)
            {
                Rules.Add(new RecurringExpenseRowViewModel(
                    dto,
                    OpenEditModal,
                    ToggleRuleActiveAsync,
                    row => PendingDelete = row));
            }

            OnPropertyChanged(nameof(HasRules));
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

    private void OpenEditModal(RecurringExpenseRowViewModel row)
    {
        _editingId = row.Id;
        EditorTitle = "Editar gasto programado";
        EditorConcept = row.Concept;
        SelectedCategory = row.Dto.CategoryId.HasValue
            ? CategoryOptions.FirstOrDefault(o => o.Id == row.Dto.CategoryId) ?? NoCategoryOption
            : NoCategoryOption;
        SelectedMode = row.Dto.IsFixedAmount && row.Dto.AutoRegister ? ModeOptions[0] : ModeOptions[1];
        EditorAmountText = row.Dto.DefaultAmount.HasValue
            ? row.Dto.DefaultAmount.Value.ToString("0.00", CultureInfo.InvariantCulture)
            : string.Empty;
        SelectedPeriod = PeriodOptions.FirstOrDefault(p => p.Value == row.Dto.Period) ?? PeriodOptions[2];
        EditorNextDueDate = row.Dto.NextDueDate.ToDateTime(TimeOnly.MinValue);
        EditorNotes = row.Dto.Notes ?? string.Empty;
        EditorError = null;
        IsEditorOpen = true;
    }

    private async Task ToggleRuleActiveAsync(RecurringExpenseRowViewModel row)
    {
        var result = await _toggleRecurring.HandleAsync(row.Id, !row.IsActive);
        if (result.IsFailure)
        {
            _toast.ShowError(result.Error.Message);
            return;
        }

        _toast.ShowSuccess(row.IsActive ? "Gasto programado pausado." : "Gasto programado reactivado.");
        await LoadAsync();
    }
}
