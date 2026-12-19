using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Abstractions.Security;
using DinaryPOS.Application.Features.Settings;
using DinaryPOS.Application.Features.Settings.GetBusinessProfile;
using DinaryPOS.Application.Features.Settings.SaveBusinessProfile;
using DinaryPOS.Desktop.Common;
using DinaryPOS.Desktop.Services;
using DinaryPOS.Domain.Users;

namespace DinaryPOS.Desktop.Features.Settings;

public sealed partial class BusinessSettingsViewModel : PageViewModelBase
{
    private readonly GetBusinessProfileHandler _getProfile;
    private readonly SaveBusinessProfileHandler _saveProfile;
    private readonly IImagePickerService _imagePicker;
    private readonly ICurrentUserService _currentUserService;
    private readonly IToastService _toast;

    private string? _pendingNewLogoSourcePath;
    private bool _removeLogoRequested;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private bool _isSaving;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsReadOnly))]
    private bool _isAdministrator;

    [ObservableProperty]
    private string _businessName = string.Empty;

    [ObservableProperty]
    private string _taxId = string.Empty;

    [ObservableProperty]
    private string _address = string.Empty;

    [ObservableProperty]
    private string _phone = string.Empty;

    [ObservableProperty]
    private string _ticketHeader = string.Empty;

    [ObservableProperty]
    private string _ticketFooter = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLogo))]
    private string? _logoPreviewPath;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string? _errorMessage;

    public BusinessSettingsViewModel(
        GetBusinessProfileHandler getProfile,
        SaveBusinessProfileHandler saveProfile,
        IImagePickerService imagePicker,
        ICurrentUserService currentUserService,
        IToastService toast)
    {
        _getProfile = getProfile;
        _saveProfile = saveProfile;
        _imagePicker = imagePicker;
        _currentUserService = currentUserService;
        _toast = toast;

        RefreshRole();
    }

    public override string ModuleKey => "settings-business";

    public override string Title => "Negocio y tickets";

    public override string Subtitle => string.Empty;

    public override string IconData => AppIcons.Store;

    public override string StatusLabel => "Activo";

    public bool IsReadOnly => !IsAdministrator;

    public bool HasLogo => !string.IsNullOrWhiteSpace(LogoPreviewPath);

    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);

    public override void OnNavigatedTo()
    {
        RefreshRole();
        _ = LoadAsync();
    }

    public async Task LoadAsync()
    {
        RefreshRole();
        IsLoading = true;
        ErrorMessage = null;
        try
        {
            var dto = await _getProfile.HandleAsync();
            ApplyDto(dto);
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private async Task PickLogoAsync()
    {
        if (!IsAdministrator)
        {
            return;
        }

        var path = await _imagePicker.PickImageFileAsync();
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        _pendingNewLogoSourcePath = path;
        _removeLogoRequested = false;
        LogoPreviewPath = path;
    }

    [RelayCommand]
    private void RemoveLogo()
    {
        if (!IsAdministrator)
        {
            return;
        }

        _pendingNewLogoSourcePath = null;
        _removeLogoRequested = true;
        LogoPreviewPath = null;
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (IsSaving)
        {
            return;
        }

        RefreshRole();
        if (!IsAdministrator)
        {
            ErrorMessage = "Solo un Administrador puede modificar los datos del negocio y tickets.";
            return;
        }

        ErrorMessage = null;
        IsSaving = true;
        try
        {
            var result = await _saveProfile.HandleAsync(new SaveBusinessProfileRequest(
                BusinessName: BusinessName,
                TaxId: TaxId,
                Address: Address,
                Phone: Phone,
                TicketHeader: TicketHeader,
                TicketFooter: TicketFooter,
                NewLogoSourceFilePath: _pendingNewLogoSourcePath,
                RemoveLogo: _removeLogoRequested));

            if (result.IsFailure)
            {
                ErrorMessage = result.Error.Message;
                return;
            }

            ApplyDto(result.Value);
            _toast.ShowSuccess("Datos del negocio y ticket guardados correctamente.");
        }
        finally
        {
            IsSaving = false;
        }
    }

    private void RefreshRole()
        => IsAdministrator = _currentUserService.CurrentUser?.Role == UserRole.Administrator;

    private void ApplyDto(BusinessProfileDto dto)
    {
        BusinessName = dto.BusinessName;
        TaxId = dto.TaxId ?? string.Empty;
        Address = dto.Address ?? string.Empty;
        Phone = dto.Phone ?? string.Empty;
        TicketHeader = dto.TicketHeader ?? string.Empty;
        TicketFooter = dto.TicketFooter ?? string.Empty;
        LogoPreviewPath = dto.LogoAbsolutePath;
        _pendingNewLogoSourcePath = null;
        _removeLogoRequested = false;
    }
}
