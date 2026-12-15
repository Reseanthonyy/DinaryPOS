using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Features.Customers.DeleteCustomer;
using DinaryPOS.Application.Features.Customers.GetCustomers;
using DinaryPOS.Application.Features.Customers.SaveCustomer;
using DinaryPOS.Desktop.Common;
using DinaryPOS.Desktop.Services;

namespace DinaryPOS.Desktop.Features.Customers;

public sealed partial class CustomersViewModel : PageViewModelBase, IDisposable
{
    private readonly GetCustomersHandler _getCustomers;
    private readonly SaveCustomerHandler _saveCustomer;
    private readonly DeleteCustomerHandler _deleteCustomer;
    private readonly IToastService _toast;

    private bool _suppressAutoRefresh;
    private int _loadVersion;
    private CancellationTokenSource? _loadCts;
    private Guid? _editingCustomerId;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private bool _isSaving;

    [ObservableProperty]
    private bool _isEditorOpen;

    [ObservableProperty]
    private string _editorTitle = "Nuevo cliente";

    [ObservableProperty]
    private string _editorName = string.Empty;

    [ObservableProperty]
    private string _editorPhone = string.Empty;

    [ObservableProperty]
    private string _editorEmail = string.Empty;

    [ObservableProperty]
    private string _editorNotes = string.Empty;

    [ObservableProperty]
    private string? _editorError;

    [ObservableProperty]
    private CustomerRowViewModel? _pendingDelete;

    public CustomersViewModel(
        GetCustomersHandler getCustomers,
        SaveCustomerHandler saveCustomer,
        DeleteCustomerHandler deleteCustomer,
        IToastService toast)
    {
        _getCustomers = getCustomers;
        _saveCustomer = saveCustomer;
        _deleteCustomer = deleteCustomer;
        _toast = toast;
    }

    public override string ModuleKey => "customers";

    public override string Title => "Clientes";

    public override string Subtitle => string.Empty;

    public override string IconData => AppIcons.Customer;

    public override string StatusLabel => "Activo";

    public ObservableCollection<CustomerRowViewModel> Customers { get; } = [];

    public bool HasCustomers => Customers.Count > 0;

    public bool IsEmpty => !IsLoading && Customers.Count == 0;

    public string CountSummary => Customers.Count == 1
        ? "1 cliente"
        : $"{Customers.Count} clientes";

    public bool HasEditorError => !string.IsNullOrWhiteSpace(EditorError);

    public bool IsDeleteConfirmOpen => PendingDelete is not null;

    public string DeleteConfirmTitle => PendingDelete is null
        ? string.Empty
        : $"¿Eliminar a \"{PendingDelete.Name}\"?";

    public string DeleteConfirmMessage => PendingDelete switch
    {
        null => string.Empty,
        { SalesCount: > 0 } item =>
            $"Este cliente tiene {item.SalesCountText.ToLowerInvariant()} registradas. Se ocultará del directorio y del Punto de Venta, conservando su nombre en los tickets históricos.",
        _ => "El cliente se ocultará del directorio y del Punto de Venta. Podrás volver a registrarlo después si lo necesitas.",
    };

    public override void OnNavigatedTo()
        => _ = LoadAsync();

    partial void OnSearchTextChanged(string value)
    {
        if (!_suppressAutoRefresh)
        {
            _ = DebouncedLoadAsync();
        }
    }

    partial void OnIsLoadingChanged(bool value) => OnPropertyChanged(nameof(IsEmpty));

    partial void OnEditorErrorChanged(string? value) => OnPropertyChanged(nameof(HasEditorError));

    partial void OnPendingDeleteChanged(CustomerRowViewModel? value)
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
    private void NewCustomer()
    {
        _editingCustomerId = null;
        EditorTitle = "Nuevo cliente";
        EditorName = string.Empty;
        EditorPhone = string.Empty;
        EditorEmail = string.Empty;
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
    private async Task SaveCustomerAsync()
    {
        if (IsSaving)
        {
            return;
        }

        IsSaving = true;
        EditorError = null;

        try
        {
            var result = await _saveCustomer.HandleAsync(new SaveCustomerRequest(
                Id: _editingCustomerId,
                Name: EditorName,
                Phone: EditorPhone,
                Email: EditorEmail,
                Notes: EditorNotes));

            if (result.IsFailure)
            {
                EditorError = result.Error.Message;
                return;
            }

            IsEditorOpen = false;
            await LoadAsync();
            _toast.ShowSuccess(_editingCustomerId is null ? "Cliente creado." : "Cliente actualizado.");
        }
        finally
        {
            IsSaving = false;
        }
    }

    [RelayCommand]
    private void CancelDelete()
        => PendingDelete = null;

    [RelayCommand]
    private async Task ConfirmDeleteAsync()
    {
        if (PendingDelete is null)
        {
            return;
        }

        var target = PendingDelete;
        PendingDelete = null;

        var result = await _deleteCustomer.HandleAsync(target.Id);
        if (result.IsFailure)
        {
            _toast.ShowError(result.Error.Message);
            return;
        }

        await LoadAsync();
        _toast.ShowSuccess($"Cliente \"{target.Name}\" eliminado.");
    }

    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        var version = ++_loadVersion;
        _loadCts?.Cancel();
        _loadCts?.Dispose();
        _loadCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var linkedToken = _loadCts.Token;

        IsLoading = true;
        try
        {
            var items = await _getCustomers.HandleAsync(new CustomerFilter(SearchText), linkedToken);
            if (version != _loadVersion || linkedToken.IsCancellationRequested)
            {
                return;
            }

            Customers.Clear();
            foreach (var item in items)
            {
                Customers.Add(new CustomerRowViewModel(
                    item,
                    onEdit: OpenEdit,
                    onDelete: row => PendingDelete = row));
            }

            OnPropertyChanged(nameof(HasCustomers));
            OnPropertyChanged(nameof(IsEmpty));
            OnPropertyChanged(nameof(CountSummary));
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            if (version == _loadVersion)
            {
                IsLoading = false;
            }
        }
    }

    private async Task DebouncedLoadAsync()
    {
        var version = ++_loadVersion;
        _loadCts?.Cancel();
        _loadCts?.Dispose();
        _loadCts = new CancellationTokenSource();
        var token = _loadCts.Token;

        try
        {
            await Task.Delay(180, token);
            if (version != _loadVersion || token.IsCancellationRequested)
            {
                return;
            }

            await LoadAsync(token);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void OpenEdit(CustomerRowViewModel row)
    {
        _editingCustomerId = row.Id;
        EditorTitle = "Editar cliente";
        EditorName = row.Name;
        EditorPhone = row.Phone ?? string.Empty;
        EditorEmail = row.Email ?? string.Empty;
        EditorNotes = row.Notes ?? string.Empty;
        EditorError = null;
        IsEditorOpen = true;
    }

    public void Dispose()
    {
        _loadCts?.Cancel();
        _loadCts?.Dispose();
        _loadCts = null;
    }
}

public sealed class CustomerRowViewModel
{
    public CustomerRowViewModel(
        CustomerListItemDto dto,
        Action<CustomerRowViewModel> onEdit,
        Action<CustomerRowViewModel> onDelete)
    {
        Id = dto.Id;
        Name = dto.Name;
        Phone = dto.Phone;
        Email = dto.Email;
        Notes = dto.Notes;
        SalesCount = dto.SalesCount;

        EditCommand = new RelayCommand(() => onEdit(this));
        DeleteCommand = new RelayCommand(() => onDelete(this));
    }

    public Guid Id { get; }

    public string Name { get; }

    public string? Phone { get; }

    public string? Email { get; }

    public string? Notes { get; }

    public int SalesCount { get; }

    public bool HasNotes => !string.IsNullOrWhiteSpace(Notes);

    public string PhoneDisplay => string.IsNullOrWhiteSpace(Phone) ? "—" : Phone;

    public string EmailDisplay => string.IsNullOrWhiteSpace(Email) ? "—" : Email;

    public string SalesCountText => SalesCount == 1
        ? "1 venta"
        : $"{SalesCount} ventas";

    public IRelayCommand EditCommand { get; }

    public IRelayCommand DeleteCommand { get; }
}
