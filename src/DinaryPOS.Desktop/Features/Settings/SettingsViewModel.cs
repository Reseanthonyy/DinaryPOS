using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Desktop.Common;

namespace DinaryPOS.Desktop.Features.Settings;

public sealed partial class SettingsViewModel : PageViewModelBase
{
    private readonly AppearanceSettingsViewModel _appearanceViewModel;
    private readonly PageViewModelBase _businessViewModel;
    private readonly PageViewModelBase _printingViewModel;
    private readonly SettingsPlaceholderTabViewModel _licenseViewModel;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAppearanceTab))]
    [NotifyPropertyChangedFor(nameof(IsBusinessTab))]
    [NotifyPropertyChangedFor(nameof(IsPrintingTab))]
    [NotifyPropertyChangedFor(nameof(IsLicenseTab))]
    [NotifyPropertyChangedFor(nameof(ActiveTabViewModel))]
    private string _activeTab = "appearance";

    public SettingsViewModel(
        AppearanceSettingsViewModel appearanceViewModel,
        BusinessSettingsViewModel? businessViewModel = null,
        PrintingSettingsViewModel? printingViewModel = null)
    {
        _appearanceViewModel = appearanceViewModel;

        _businessViewModel = (PageViewModelBase?)businessViewModel ?? new SettingsPlaceholderTabViewModel(
            moduleKey: "settings-business",
            title: "Negocio y tickets",
            subtitle: "Datos fiscales, encabezado/pie de ticket e impuestos por defecto.",
            iconData: AppIcons.Store,
            plannedCapabilities:
            [
                "Nombre comercial, RFC, dirección y teléfono en tickets",
                "Encabezado y pie personalizado de ticket",
                "Tasa de IVA por defecto, moneda y unidades de medida",
            ]);

        _printingViewModel = (PageViewModelBase?)printingViewModel ?? new SettingsPlaceholderTabViewModel(
            moduleKey: "settings-printing",
            title: "Impresión y respaldos",
            subtitle: "Hardware de caja, copias de seguridad locales y sincronización.",
            iconData: AppIcons.Printer,
            plannedCapabilities:
            [
                "Selección de impresora térmica ESC/POS y apertura de cajón",
                "Respaldos automáticos y manuales de la base de datos SQLite",
                "Configuración de sincronización offline-first cuando esté habilitada",
            ]);

        _licenseViewModel = new SettingsPlaceholderTabViewModel(
            moduleKey: "settings-license",
            title: "Licencia",
            subtitle: "Activación y estado de licencia de este equipo.",
            iconData: AppIcons.LicenseKey,
            plannedCapabilities:
            [
                "Consulta del estado y vigencia de la licencia activa",
                "Activación y renovación de licencia del punto de venta",
            ]);
    }

    public override string ModuleKey => "settings";

    public override string Title => "Configuración";

    public override string Subtitle => string.Empty;

    public override string IconData => AppIcons.Settings;

    public override string StatusLabel => "Activo";

    public bool IsAppearanceTab => ActiveTab == "appearance";

    public bool IsBusinessTab => ActiveTab == "business";

    public bool IsPrintingTab => ActiveTab == "printing";

    public bool IsLicenseTab => ActiveTab == "license";

    public PageViewModelBase ActiveTabViewModel => ActiveTab switch
    {
        "business" => _businessViewModel,
        "printing" => _printingViewModel,
        "license" => _licenseViewModel,
        _ => _appearanceViewModel,
    };

    public override void OnNavigatedTo()
        => ActiveTabViewModel.OnNavigatedTo();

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
