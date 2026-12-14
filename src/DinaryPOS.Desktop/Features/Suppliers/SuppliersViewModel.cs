using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Features.Suppliers.DeleteSupplier;
using DinaryPOS.Application.Features.Suppliers.GetSuppliers;
using DinaryPOS.Application.Features.Suppliers.SaveSupplier;
using DinaryPOS.Desktop.Common;
using DinaryPOS.Desktop.Services;

namespace DinaryPOS.Desktop.Features.Suppliers;

public sealed partial class SuppliersViewModel : PageViewModelBase
{
    private readonly GetSuppliersHandler _getSuppliers;
    private readonly SaveSupplierHandler _saveSupplier;
    private readonly DeleteSupplierHandler _deleteSupplier;
    private readonly IToastService _toast;

    private bool _suppressAutoRefresh;
    private int _loadVersion;
    private CancellationTokenSource? _loadCts;
    private Guid? _editingSupplierId;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private bool _isSaving;

    [ObservableProperty]
    private bool _isEditorOpen;

    [ObservableProperty]
    private string _editorTitle = "Nuevo proveedor";

    [ObservableProperty]
    private string _editorName = string.Empty;

    [ObservableProperty]
    private string _editorContactName = string.Empty;

    [ObservableProperty]
    private string _editorPhone = string.Empty;

    [ObservableProperty]
    private string _editorEmail = string.Empty;

    [ObservableProperty]
    private string _editorNotes = string.Empty;

    [ObservableProperty]
    private string? _editorError;

    [ObservableProperty]
    private SupplierRowViewModel? _pendingDelete;

    public SuppliersViewModel(
        GetSuppliersHandler getSuppliers,
        SaveSupplierHandler saveSupplier,
        DeleteSupplierHandler deleteSupplier,
        IToastService toast)
    {
        _getSuppliers = getSuppliers;
        _saveSupplier = saveSupplier;
        _deleteSupplier = deleteSupplier;
        _toast = toast;
    }

    public override string ModuleKey => "suppliers";

    public override string Title => "Proveedores";

    public override string Subtitle => string.Empty;

    public override string IconData => AppIcons.Suppliers;

    public override string StatusLabel => "Activo";

    public ObservableCollection<SupplierRowViewModel> Suppliers { get; } = [];

    public bool HasSuppliers => Suppliers.Count > 0;

    public bool IsEmpty => !IsLoading && Suppliers.Count == 0;

    public string CountSummary => Suppliers.Count == 1
        ? "1 proveedor"
        : $"{Suppliers.Count} proveedores";

    public bool HasEditorError => !string.IsNullOrWhiteSpace(EditorError);

    public bool IsDeleteConfirmOpen => PendingDelete is not null;

    public string DeleteConfirmTitle => PendingDelete is null
        ? string.Empty
        : $"¿Eliminar \"{PendingDelete.Name}\"?";

    public string DeleteConfirmMessage => PendingDelete switch
    {
        null => string.Empty,
        { ProductCount: > 0 } item =>
            $"Este proveedor tiene {item.ProductCountText.ToLowerInvariant()} asociados. Si lo eliminas permanentemente, esos productos quedarán sin proveedor.",
        _ => "Esta acción eliminará el proveedor permanentemente y no se puede deshacer.",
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

    partial void OnPendingDeleteChanged(SupplierRowViewModel? value)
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
    private void NewSupplier()
    {
        _editingSupplierId = null;
        EditorTitle = "Nuevo proveedor";
        EditorName = string.Empty;
        EditorContactName = string.Empty;
        EditorPhone = string.Empty;
        EditorEmail = string.Empty;
        EditorNotes = string.Empty;
        EditorError = null;
        IsEditorOpen = true;
    }

    private void BeginEdit(SupplierRowViewModel row)
    {
        _editingSupplierId = row.Id;
        EditorTitle = "Editar proveedor";
        EditorName = row.Name;
        EditorContactName = row.ContactName ?? string.Empty;
        EditorPhone = row.Phone ?? string.Empty;
        EditorEmail = row.Email ?? string.Empty;
        EditorNotes = row.Notes ?? string.Empty;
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
    private async Task SaveSupplierAsync()
    {
        if (IsSaving)
        {
            return;
        }

        IsSaving = true;
        EditorError = null;

        try
        {
            var request = new SaveSupplierRequest(
                Name: EditorName,
                ContactName: NullIfBlank(EditorContactName),
                Phone: NullIfBlank(EditorPhone),
                Email: NullIfBlank(EditorEmail),
                Notes: NullIfBlank(EditorNotes));

            if (_editingSupplierId is null)
            {
                var result = await _saveSupplier.CreateAsync(request);
                if (result.IsFailure)
                {
                    EditorError = result.Error.Message;
                    return;
                }

                IsEditorOpen = false;
                SetFeedback($"Proveedor \"{EditorName.Trim()}\" creado.", isError: false);
            }
            else
            {
                var result = await _saveSupplier.UpdateAsync(_editingSupplierId.Value, request);
                if (result.IsFailure)
                {
                    EditorError = result.Error.Message;
                    return;
                }

                IsEditorOpen = false;
                SetFeedback($"Proveedor \"{EditorName.Trim()}\" actualizado.", isError: false);
            }

            await LoadAsync();
        }
        finally
        {
            IsSaving = false;
        }
    }

    private void RequestDelete(SupplierRowViewModel row)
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

        var result = await _deleteSupplier.HandleAsync(target.Id);
        if (result.IsFailure)
        {
            SetFeedback(result.Error.Message, isError: true);
            return;
        }

        SetFeedback($"Proveedor \"{target.Name}\" eliminado permanentemente.", isError: false);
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
            var items = await _getSuppliers.HandleAsync(new SupplierFilter(SearchText), cancellationToken);
            if (version != _loadVersion || cancellationToken.IsCancellationRequested)
            {
                return;
            }

            Suppliers.Clear();
            foreach (var item in items)
            {
                Suppliers.Add(new SupplierRowViewModel(
                    item,
                    onEdit: BeginEdit,
                    onDelete: RequestDelete));
            }

            OnPropertyChanged(nameof(HasSuppliers));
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

    private static string? NullIfBlank(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public sealed class SupplierRowViewModel
{
    public SupplierRowViewModel(
        SupplierListItemDto dto,
        Action<SupplierRowViewModel> onEdit,
        Action<SupplierRowViewModel> onDelete)
    {
        Id = dto.Id;
        Name = dto.Name;
        ContactName = dto.ContactName;
        Phone = dto.Phone;
        Email = dto.Email;
        Notes = dto.Notes;
        ProductCount = dto.ProductCount;

        EditCommand = new RelayCommand(() => onEdit(this));
        DeleteCommand = new RelayCommand(() => onDelete(this));
    }

    public Guid Id { get; }

    public string Name { get; }

    public string? ContactName { get; }

    public string ContactDisplay => string.IsNullOrWhiteSpace(ContactName) ? "—" : ContactName;

    public string? Phone { get; }

    public bool HasPhone => !string.IsNullOrWhiteSpace(Phone);

    public string? Email { get; }

    public bool HasEmail => !string.IsNullOrWhiteSpace(Email);

    public bool HasNoContactChannels => !HasPhone && !HasEmail;

    public string? Notes { get; }

    public bool HasNotes => !string.IsNullOrWhiteSpace(Notes);

    public int ProductCount { get; }

    public string ProductCountText => ProductCount == 1
        ? "1 producto"
        : $"{ProductCount} productos";

    public IRelayCommand EditCommand { get; }

    public IRelayCommand DeleteCommand { get; }
}
