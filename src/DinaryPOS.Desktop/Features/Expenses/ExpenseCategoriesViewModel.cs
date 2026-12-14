using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Features.Expenses.DeleteExpenseCategory;
using DinaryPOS.Application.Features.Expenses.GetExpenseCategories;
using DinaryPOS.Application.Features.Expenses.SaveExpenseCategory;
using DinaryPOS.Desktop.Common;
using DinaryPOS.Desktop.Services;

namespace DinaryPOS.Desktop.Features.Expenses;

public sealed partial class ExpenseCategoryRowViewModel : ObservableObject
{
    private readonly Action<ExpenseCategoryRowViewModel> _onEdit;
    private readonly Action<ExpenseCategoryRowViewModel> _onDelete;

    public ExpenseCategoryRowViewModel(
        ExpenseCategoryDto dto,
        Action<ExpenseCategoryRowViewModel> onEdit,
        Action<ExpenseCategoryRowViewModel> onDelete)
    {
        Dto = dto;
        _onEdit = onEdit;
        _onDelete = onDelete;
    }

    public ExpenseCategoryDto Dto { get; }

    public Guid Id => Dto.Id;

    public string Name => Dto.Name;

    public string UsageSummary => Dto.ExpensesCount == 1
        ? "1 registro"
        : $"{Dto.ExpensesCount} registros";

    [RelayCommand]
    private void Edit() => _onEdit(this);

    [RelayCommand]
    private void RequestDelete() => _onDelete(this);
}

public sealed partial class ExpenseCategoriesViewModel : PageViewModelBase
{
    private readonly GetExpenseCategoriesHandler _getCategories;
    private readonly SaveExpenseCategoryHandler _saveCategory;
    private readonly DeleteExpenseCategoryHandler _deleteCategory;
    private readonly IToastService _toast;

    private List<ExpenseCategoryDto> _allCategories = [];
    private int _loadVersion;
    private Guid? _editingId;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private bool _isSaving;

    [ObservableProperty]
    private bool _isEditorOpen;

    [ObservableProperty]
    private string _editorTitle = "Nueva categoría de gasto";

    [ObservableProperty]
    private string _editorName = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasEditorError))]
    private string? _editorError;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDeleteConfirmOpen))]
    [NotifyPropertyChangedFor(nameof(DeleteConfirmTitle))]
    [NotifyPropertyChangedFor(nameof(DeleteConfirmMessage))]
    private ExpenseCategoryRowViewModel? _pendingDelete;

    public ExpenseCategoriesViewModel(
        GetExpenseCategoriesHandler getCategories,
        SaveExpenseCategoryHandler saveCategory,
        DeleteExpenseCategoryHandler deleteCategory,
        IToastService toast)
    {
        _getCategories = getCategories;
        _saveCategory = saveCategory;
        _deleteCategory = deleteCategory;
        _toast = toast;
    }

    public override string ModuleKey => "expenses-categories";

    public override string Title => "Categorías de gastos";

    public override string Subtitle => string.Empty;

    public override string IconData => AppIcons.Categories;

    public ObservableCollection<ExpenseCategoryRowViewModel> Categories { get; } = [];

    public bool HasCategories => Categories.Count > 0;

    public bool IsEmpty => !IsLoading && Categories.Count == 0;

    public bool HasEditorError => !string.IsNullOrWhiteSpace(EditorError);

    public string CountSummary => Categories.Count == 1
        ? "1 categoría"
        : $"{Categories.Count} categorías";

    public bool IsDeleteConfirmOpen => PendingDelete is not null;

    public string DeleteConfirmTitle => PendingDelete is null
        ? string.Empty
        : $"¿Eliminar \"{PendingDelete.Name}\"?";

    public string DeleteConfirmMessage => PendingDelete is null
        ? string.Empty
        : "Los gastos existentes de esta categoría se conservarán como \"Sin categoría\".";

    public override void OnNavigatedTo() => _ = LoadAsync();

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    [RelayCommand]
    private void NewCategory()
    {
        _editingId = null;
        EditorTitle = "Nueva categoría";
        EditorName = string.Empty;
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
    private async Task SaveCategoryAsync()
    {
        if (IsSaving)
        {
            return;
        }

        IsSaving = true;
        EditorError = null;
        try
        {
            var result = await _saveCategory.HandleAsync(new SaveExpenseCategoryRequest(_editingId, EditorName));
            if (result.IsFailure)
            {
                EditorError = result.Error.Message;
                return;
            }

            var wasEdit = _editingId.HasValue;
            IsEditorOpen = false;
            _toast.ShowSuccess(wasEdit ? "Categoría actualizada." : "Categoría creada.");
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

        var result = await _deleteCategory.HandleAsync(target.Id);
        PendingDelete = null;
        if (result.IsFailure)
        {
            _toast.ShowError(result.Error.Message);
            return;
        }

        _toast.ShowSuccess("Categoría eliminada.");
        await LoadAsync();
    }

    public async Task LoadAsync()
    {
        var version = ++_loadVersion;
        IsLoading = true;
        OnPropertyChanged(nameof(IsEmpty));

        try
        {
            _allCategories = (await _getCategories.HandleAsync()).ToList();
            if (version == _loadVersion)
            {
                ApplyFilter();
            }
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

    private void ApplyFilter()
    {
        var term = SearchText?.Trim() ?? string.Empty;
        IReadOnlyList<ExpenseCategoryDto> filtered;
        if (string.IsNullOrEmpty(term))
        {
            filtered = _allCategories;
        }
        else
        {
            var normalizedTerm = SearchTextNormalizer.Normalize(term);
            filtered = _allCategories
                .Where(c => SearchTextNormalizer.Matches(c.Name, normalizedTerm))
                .ToList();
        }

        Categories.Clear();
        foreach (var dto in filtered)
        {
            Categories.Add(new ExpenseCategoryRowViewModel(
                dto,
                OpenEditModal,
                row => PendingDelete = row));
        }

        OnPropertyChanged(nameof(HasCategories));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(CountSummary));
    }

    private void OpenEditModal(ExpenseCategoryRowViewModel row)
    {
        _editingId = row.Id;
        EditorTitle = "Editar categoría";
        EditorName = row.Name;
        EditorError = null;
        IsEditorOpen = true;
    }
}
