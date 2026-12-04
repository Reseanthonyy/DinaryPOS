using DinaryPOS.Desktop.Common;

namespace DinaryPOS.Desktop.Features.Settings;

public sealed class SettingsViewModel : PageViewModelBase
{
    public override string ModuleKey => "settings";

    public override string Title => "Configuración";

    public override string Subtitle => "Datos del negocio, impuestos por defecto, hardware simulado/real y sincronización.";

    public override string IconData => AppIcons.Settings;

    public override string StatusLabel => "Fase futura";

    public override IReadOnlyList<string> PlannedCapabilities =>
    [
        "Datos del negocio y encabezado/pie de ticket",
        "Tasa de IVA por defecto, moneda y unidades de medida",
        "Selección de impresora térmica ESC/POS, cajón y respaldos SQLite",
        "Configuración de sincronización offline-first cuando esté habilitada",
    ];
}
