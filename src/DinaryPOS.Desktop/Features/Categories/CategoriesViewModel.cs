using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Features.Categories.DeleteCategory;
using DinaryPOS.Application.Features.Categories.GetCategories;
using DinaryPOS.Application.Features.Categories.SaveCategory;
using DinaryPOS.Desktop.Common;
using DinaryPOS.Desktop.Services;

namespace DinaryPOS.Desktop.Features.Categories;

public sealed partial class CategoriesViewModel : PageViewModelBase
{
    private readonly GetCategoriesHandler _getCategories;
    private readonly SaveCategoryHandler _saveCategory;
    private readonly DeleteCategoryHandler _deleteCategory;
    private readonly IToastService _toast;

    private bool _suppressAutoRefresh;
    private int _loadVersion;
    private CancellationTokenSource? _loadCts;
    private Guid? _editingCategoryId;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private bool _isSaving;

    [ObservableProperty]
    private bool _isEditorOpen;

    [ObservableProperty]
    private string _editorTitle = "Nueva categoría";

    [ObservableProperty]
    private string _editorName = string.Empty;

    [ObservableProperty]
    private string _editorDescription = string.Empty;

    [ObservableProperty]
    private string? _editorError;

    [ObservableProperty]
    private CategoryRowViewModel? _pendingDelete;

    public CategoriesViewModel(
        GetCategoriesHandler getCategories,
        SaveCategoryHandler saveCategory,
        DeleteCategoryHandler deleteCategory,
        IToastService toast)
    {
        _getCategories = getCategories;
        _saveCategory = saveCategory;
        _deleteCategory = deleteCategory;
        _toast = toast;
    }

    public override string ModuleKey => "categories";

    public override string Title => "Categorías";

    public override string Subtitle => string.Empty;

    public override string IconData => AppIcons.Categories;

    public override string StatusLabel => "Activo";

    public ObservableCollection<CategoryRowViewModel> Categories { get; } = [];

    public bool HasCategories => Categories.Count > 0;

    public bool IsEmpty => !IsLoading && Categories.Count == 0;

    public string CountSummary => Categories.Count == 1
        ? "1 categoría"
        : $"{Categories.Count} categorías";

    public bool HasEditorError => !string.IsNullOrWhiteSpace(EditorError);

    public bool IsDeleteConfirmOpen => PendingDelete is not null;

    public string DeleteConfirmTitle => PendingDelete is null
        ? string.Empty
        : $"¿Eliminar \"{PendingDelete.Name}\"?";

    public string DeleteConfirmMessage => PendingDelete switch
    {
        null => string.Empty,
        { ProductCount: > 0 } item =>
            $"Esta categoría tiene {item.ProductCountText.ToLowerInvariant()} asociados. Si la eliminas permanentemente, esos productos quedarán sin categoría.",
        _ => "Esta acción eliminará la categoría permanentemente y no se puede deshacer.",
    };

    public override void OnNavigatedTo()
    {
        _ = LoadAsync();
    }

    partial void OnSearchTextChanged(string value)
    {
        if (!_suppressAutoRefresh)
        {
            _ = DebouncedLoadAsync();
        }
    }

    partial void OnIsLoadingChanged(bool value) => OnPropertyChanged(nameof(IsEmpty));

    partial void OnEditorErrorChanged(string? value) => OnPropertyChanged(nameof(HasEditorError));

    partial void OnPendingDeleteChanged(CategoryRowViewModel? value)
    {
        OnPropertyChanged(nameof(IsDeleteConfirmOpen));
        OnPropertyChanged(nameof(DeleteConfirmTitle));
        OnPropertyChanged(nameof(DeleteConfirmMessage));
    }

    [RelayCommand]
    private void ClearSearch()
    {
        _suppressAutoRefresh = true;
        SearchText = string.Empty;
        _suppressAutoRefresh = false;
        _ = LoadAsync();
    }

    [RelayCommand]
    private void NewCategory()
    {
        _editingCategoryId = null;
        EditorTitle = "Nueva categoría";
        EditorName = string.Empty;
        EditorDescription = string.Empty;
        EditorError = null;
        IsEditorOpen = true;
    }

    private void BeginEdit(CategoryRowViewModel row)
    {
        _editingCategoryId = row.Id;
        EditorTitle = "Editar categoría";
        EditorName = row.Name;
        EditorDescription = row.Description ?? string.Empty;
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
            var request = new SaveCategoryRequest(
                Name: EditorName,
                Description: string.IsNullOrWhiteSpace(EditorDescription) ? null : EditorDescription);

            if (_editingCategoryId is null)
            {
                var result = await _saveCategory.CreateAsync(request);
                if (result.IsFailure)
                {
                    EditorError = result.Error.Message;
                    return;
                }

                IsEditorOpen = false;
                SetFeedback($"Categoría \"{EditorName.Trim()}\" creada.", isError: false);
            }
            else
            {
                var result = await _saveCategory.UpdateAsync(_editingCategoryId.Value, request);
                if (result.IsFailure)
                {
                    EditorError = result.Error.Message;
                    return;
                }

                IsEditorOpen = false;
                SetFeedback($"Categoría \"{EditorName.Trim()}\" actualizada.", isError: false);
            }

            await LoadAsync();
        }
        finally
        {
            IsSaving = false;
        }
    }

    private void RequestDelete(CategoryRowViewModel row)
    {
        PendingDelete = row;
    }

    [RelayCommand]
    private void CancelDelete()
    {
        PendingDelete = null;
    }

    [RelayCommand]
    private async Task ConfirmDeleteAsync()
    {
        var target = PendingDelete;
        if (target is null)
        {
            return;
        }

        PendingDelete = null;

        var result = await _deleteCategory.HandleAsync(target.Id);
        if (result.IsFailure)
        {
            SetFeedback(result.Error.Message, isError: true);
            return;
        }

        SetFeedback($"Categoría \"{target.Name}\" eliminada permanentemente.", isError: false);
        await LoadAsync();
    }

    private async Task DebouncedLoadAsync()
    {
        var version = ++_loadVersion;
        var token = ReplaceCts(ref _loadCts);
        try
        {
            await Task.Delay(180, token);
            if (version != _loadVersion || token.IsCancellationRequested)
            {
                return;
            }

            await LoadCoreAsync(version, token);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task LoadAsync()
    {
        var version = ++_loadVersion;
        var token = ReplaceCts(ref _loadCts);
        try
        {
            await LoadCoreAsync(version, token);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task LoadCoreAsync(int version, CancellationToken cancellationToken)
    {
        IsLoading = true;
        try
        {
            var items = await _getCategories.HandleAsync(new CategoryFilter(SearchText), cancellationToken);
            if (version != _loadVersion || cancellationToken.IsCancellationRequested)
            {
                return;
            }

            Categories.Clear();
            foreach (var item in items)
            {
                Categories.Add(new CategoryRowViewModel(
                    item,
                    onEdit: BeginEdit,
                    onDelete: RequestDelete));
            }

            OnPropertyChanged(nameof(HasCategories));
            OnPropertyChanged(nameof(IsEmpty));
            OnPropertyChanged(nameof(CountSummary));
        }
        finally
        {
            if (version == _loadVersion)
            {
                IsLoading = false;
            }
        }
    }

    private static CancellationToken ReplaceCts(ref CancellationTokenSource? slot)
    {
        slot?.Cancel();
        slot?.Dispose();
        var next = new CancellationTokenSource();
        slot = next;
        return next.Token;
    }

    private void SetFeedback(string message, bool isError)
    {
        if (isError)
        {
            _toast.ShowError(message);
        }
        else
        {
            _toast.ShowSuccess(message);
        }
    }
}

public sealed class CategoryRowViewModel
{
    public CategoryRowViewModel(
        CategoryListItemDto dto,
        Action<CategoryRowViewModel> onEdit,
        Action<CategoryRowViewModel> onDelete)
    {
        Id = dto.Id;
        Name = dto.Name;
        Description = dto.Description;
        ProductCount = dto.ProductCount;

        EditCommand = new RelayCommand(() => onEdit(this));
        DeleteCommand = new RelayCommand(() => onDelete(this));
    }

    public Guid Id { get; }

    public string Name { get; }

    public string? Description { get; }

    public bool HasDescription => !string.IsNullOrWhiteSpace(Description);

    public int ProductCount { get; }

    public string ProductCountText => ProductCount == 1
        ? "1 producto"
        : $"{ProductCount} productos";

    public IRelayCommand EditCommand { get; }

    public IRelayCommand DeleteCommand { get; }
}
