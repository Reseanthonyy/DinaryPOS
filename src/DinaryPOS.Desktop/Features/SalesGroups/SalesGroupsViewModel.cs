using DinaryPOS.Desktop.Common;

namespace DinaryPOS.Desktop.Features.SalesGroups;

public sealed class SalesGroupsViewModel : PageViewModelBase
{
    public override string ModuleKey => "sales-groups";

    public override string Title => "Grupos de Venta";

    public override string Subtitle => "Colecciones y accesos rápidos para mostrar productos frecuentes en el Punto de Venta.";

    public override string IconData => AppIcons.SalesGroups;

    public override IReadOnlyList<string> PlannedCapabilities =>
    [
        "Creación de grupos visuales (ej. Favoritos, Bebidas, Granel, Sin código de barras)",
        "Orden y color personalizado para botones de acceso rápido en Caja",
        "Un producto puede pertenecer a múltiples grupos de venta sin duplicarse",
    ];
}
