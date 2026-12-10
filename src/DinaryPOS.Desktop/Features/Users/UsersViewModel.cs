using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Abstractions.Security;
using DinaryPOS.Application.Features.Users;
using DinaryPOS.Desktop.Common;
using DinaryPOS.Desktop.Services;
using DinaryPOS.Domain.Users;

namespace DinaryPOS.Desktop.Features.Users;

public sealed record UserRoleOption(UserRole Role, string Label)
{
    public override string ToString() => Label;
}

public sealed partial class UsersViewModel : PageViewModelBase
{
    private readonly GetUsersHandler _getUsers;
    private readonly SaveUserHandler _saveUser;
    private readonly ToggleUserActiveHandler _toggleUserActive;
    private readonly ICurrentUserService _currentUserService;
    private readonly IToastService _toast;

    private bool _suppressAutoRefresh;
    private int _loadVersion;
    private Guid? _editingUserId;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAllStatusSelected))]
    [NotifyPropertyChangedFor(nameof(IsActiveStatusSelected))]
    [NotifyPropertyChangedFor(nameof(IsInactiveStatusSelected))]
    private string _statusFilter = "all";

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private bool _isSaving;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCreatingNewUser))]
    [NotifyPropertyChangedFor(nameof(PasswordLabel))]
    [NotifyPropertyChangedFor(nameof(PasswordPlaceholder))]
    private bool _isEditorOpen;

    [ObservableProperty]
    private string _editorTitle = "Nuevo usuario";

    [ObservableProperty]
    private string _editorFullName = string.Empty;

    [ObservableProperty]
    private string _editorUsername = string.Empty;

    [ObservableProperty]
    private string _editorEmail = string.Empty;

    [ObservableProperty]
    private UserRoleOption _selectedEditorRole;

    [ObservableProperty]
    private string _editorPassword = string.Empty;

    [ObservableProperty]
    private string _editorConfirmPassword = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasEditorError))]
    private string? _editorError;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsToggleConfirmOpen))]
    [NotifyPropertyChangedFor(nameof(ToggleConfirmTitle))]
    [NotifyPropertyChangedFor(nameof(ToggleConfirmMessage))]
    [NotifyPropertyChangedFor(nameof(ToggleConfirmButtonText))]
    private UserRowViewModel? _pendingToggleUser;

    public UsersViewModel(
        GetUsersHandler getUsers,
        SaveUserHandler saveUser,
        ToggleUserActiveHandler toggleUserActive,
        ICurrentUserService currentUserService,
        IToastService toast)
    {
        _getUsers = getUsers;
        _saveUser = saveUser;
        _toggleUserActive = toggleUserActive;
        _currentUserService = currentUserService;
        _toast = toast;

        RoleOptions =
        [
            new(UserRole.Cashier, "Cajero"),
            new(UserRole.Administrator, "Administrador"),
        ];
        _selectedEditorRole = RoleOptions[0];
    }

    public override string ModuleKey => "users";

    public override string Title => "Usuarios";

    public override string Subtitle => "Cuentas de acceso, roles y control de operadores de la tienda.";

    public override string IconData => AppIcons.Users;

    public override string StatusLabel => "Activo";

    public ObservableCollection<UserRowViewModel> Users { get; } = [];

    public IReadOnlyList<UserRoleOption> RoleOptions { get; }

    public bool IsAllStatusSelected => StatusFilter == "all";

    public bool IsActiveStatusSelected => StatusFilter == "active";

    public bool IsInactiveStatusSelected => StatusFilter == "inactive";

    public bool HasUsers => Users.Count > 0;

    public bool IsEmpty => !IsLoading && Users.Count == 0;

    public string CountSummary => Users.Count == 1
        ? "1 usuario"
        : $"{Users.Count} usuarios";

    public bool IsCreatingNewUser => _editingUserId is null;

    public string PasswordLabel => IsCreatingNewUser
        ? "Contraseña *"
        : "Nueva contraseña (opcional)";

    public string PasswordPlaceholder => IsCreatingNewUser
        ? "Mínimo 4 caracteres"
        : "Dejar vacío para conservar la actual";

    public bool HasEditorError => !string.IsNullOrWhiteSpace(EditorError);

    public bool IsToggleConfirmOpen => PendingToggleUser is not null;

    public string ToggleConfirmTitle => PendingToggleUser switch
    {
        null => string.Empty,
        { IsActive: true } u => $"¿Desactivar a \"{u.FullName}\"?",
        { } u => $"¿Reactivar a \"{u.FullName}\"?",
    };

    public string ToggleConfirmMessage => PendingToggleUser switch
    {
        null => string.Empty,
        { IsActive: true } => "Este usuario ya no podrá iniciar sesión, pero todo su historial de ventas, compras y gastos permanecerá intacto.",
        _ => "Este usuario podrá volver a iniciar sesión en la aplicación.",
    };

    public string ToggleConfirmButtonText => PendingToggleUser?.IsActive == true
        ? "Desactivar"
        : "Reactivar";

    public override void OnNavigatedTo()
    {
        _ = LoadAsync();
    }

    partial void OnSearchTextChanged(string value)
    {
        if (_suppressAutoRefresh)
        {
            return;
        }

        _ = DebouncedLoadAsync();
    }

    partial void OnIsLoadingChanged(bool value) => OnPropertyChanged(nameof(IsEmpty));

    [RelayCommand]
    private void SetStatusFilter(string filter)
    {
        if (StatusFilter == filter)
        {
            return;
        }

        StatusFilter = filter;
        _ = LoadAsync();
    }

    public async Task LoadAsync()
    {
        var version = ++_loadVersion;
        IsLoading = true;
        try
        {
            bool? activeFilter = StatusFilter switch
            {
                "active" => true,
                "inactive" => false,
                _ => null,
            };

            var rows = await _getUsers.HandleAsync(SearchText, activeFilter);
            if (version != _loadVersion)
            {
                return;
            }

            var currentUserId = _currentUserService.CurrentUser?.Id;
            Users.Clear();
            foreach (var row in rows)
            {
                Users.Add(new UserRowViewModel(
                    row,
                    isCurrentUser: currentUserId == row.Id,
                    onEdit: BeginEdit,
                    onRequestToggleActive: u => PendingToggleUser = u));
            }

            OnPropertyChanged(nameof(HasUsers));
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

    private async Task DebouncedLoadAsync()
    {
        var version = ++_loadVersion;
        await Task.Delay(220);
        if (version != _loadVersion)
        {
            return;
        }

        await LoadAsync();
    }

    [RelayCommand]
    private void NewUser()
    {
        _editingUserId = null;
        EditorTitle = "Nuevo usuario";
        EditorFullName = string.Empty;
        EditorUsername = string.Empty;
        EditorEmail = string.Empty;
        SelectedEditorRole = RoleOptions[0];
        EditorPassword = string.Empty;
        EditorConfirmPassword = string.Empty;
        EditorError = null;
        OnPropertyChanged(nameof(IsCreatingNewUser));
        OnPropertyChanged(nameof(PasswordLabel));
        OnPropertyChanged(nameof(PasswordPlaceholder));
        IsEditorOpen = true;
    }

    private void BeginEdit(UserRowViewModel row)
    {
        _editingUserId = row.Id;
        EditorTitle = "Editar usuario";
        EditorFullName = row.FullName;
        EditorUsername = row.Username;
        EditorEmail = row.Email ?? string.Empty;
        SelectedEditorRole = RoleOptions.FirstOrDefault(r => r.Role == row.Role) ?? RoleOptions[0];
        EditorPassword = string.Empty;
        EditorConfirmPassword = string.Empty;
        EditorError = null;
        OnPropertyChanged(nameof(IsCreatingNewUser));
        OnPropertyChanged(nameof(PasswordLabel));
        OnPropertyChanged(nameof(PasswordPlaceholder));
        IsEditorOpen = true;
    }

    [RelayCommand]
    private void CancelEditor()
    {
        IsEditorOpen = false;
        EditorError = null;
        EditorPassword = string.Empty;
        EditorConfirmPassword = string.Empty;
        _editingUserId = null;
    }

    [RelayCommand]
    private async Task SaveUserAsync()
    {
        if (IsSaving)
        {
            return;
        }

        EditorError = null;

        var hasPasswordInput = !string.IsNullOrEmpty(EditorPassword) || !string.IsNullOrEmpty(EditorConfirmPassword);
        if (_editingUserId is null || hasPasswordInput)
        {
            if (!string.Equals(EditorPassword, EditorConfirmPassword, StringComparison.Ordinal))
            {
                EditorError = "Las contraseñas no coinciden.";
                return;
            }
        }

        IsSaving = true;
        try
        {
            var result = await _saveUser.HandleAsync(new SaveUserRequest(
                Id: _editingUserId,
                FullName: EditorFullName,
                Username: EditorUsername,
                Email: EditorEmail,
                Role: SelectedEditorRole.Role,
                Password: hasPasswordInput ? EditorPassword : null));

            if (result.IsFailure)
            {
                EditorError = result.Error.Message;
                return;
            }

            var wasEdit = _editingUserId.HasValue;
            var savedName = EditorFullName.Trim();
            CancelEditor();
            await LoadAsync();
            _toast.ShowSuccess(wasEdit
                ? $"Usuario \"{savedName}\" actualizado."
                : $"Usuario \"{savedName}\" creado.");
        }
        finally
        {
            IsSaving = false;
        }
    }

    [RelayCommand]
    private void CancelToggleConfirm() => PendingToggleUser = null;

    [RelayCommand]
    private async Task ConfirmToggleActiveAsync()
    {
        if (PendingToggleUser is null)
        {
            return;
        }

        var target = PendingToggleUser;
        var nextActive = !target.IsActive;
        PendingToggleUser = null;

        var result = await _toggleUserActive.HandleAsync(target.Id, nextActive);
        if (result.IsFailure)
        {
            _toast.ShowError(result.Error.Message);
            return;
        }

        await LoadAsync();
        _toast.ShowSuccess(nextActive
            ? $"Usuario \"{target.FullName}\" reactivado."
            : $"Usuario \"{target.FullName}\" desactivado.");
    }

    public void ResetSearchWithoutReload()
    {
        _suppressAutoRefresh = true;
        SearchText = string.Empty;
        _suppressAutoRefresh = false;
    }
}

public sealed class UserRowViewModel
{
    public UserRowViewModel(
        UserSummaryDto dto,
        bool isCurrentUser,
        Action<UserRowViewModel> onEdit,
        Action<UserRowViewModel> onRequestToggleActive)
    {
        Dto = dto;
        IsCurrentUser = isCurrentUser;
        EditCommand = new RelayCommand(() => onEdit(this));
        ToggleActiveCommand = new RelayCommand(() => onRequestToggleActive(this));
    }

    public UserSummaryDto Dto { get; }

    public Guid Id => Dto.Id;

    public string FullName => Dto.FullName;

    public string Username => Dto.Username;

    public string UsernameDisplay => $"@{Dto.Username}";

    public string? Email => Dto.Email;

    public bool HasEmail => !string.IsNullOrWhiteSpace(Dto.Email);

    public string EmailDisplay => HasEmail ? Dto.Email! : "—";

    public UserRole Role => Dto.Role;

    public bool IsAdministrator => Dto.Role == UserRole.Administrator;

    public string RoleLabel => IsAdministrator ? "Administrador" : "Cajero";

    public bool IsActive => Dto.IsActive;

    public string StatusLabel => IsActive ? "Activo" : "Inactivo";

    public bool IsCurrentUser { get; }

    public string LastLoginDisplay => Dto.LastLoginAtUtc.HasValue
        ? Dto.LastLoginAtUtc.Value.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)
        : "Sin accesos";

    public string ToggleActionLabel => IsActive ? "Desactivar" : "Reactivar";

    public IRelayCommand EditCommand { get; }

    public IRelayCommand ToggleActiveCommand { get; }
}
