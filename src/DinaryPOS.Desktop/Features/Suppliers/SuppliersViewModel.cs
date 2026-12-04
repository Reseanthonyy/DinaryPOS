using DinaryPOS.Desktop.Common;

namespace DinaryPOS.Desktop.Features.Suppliers;

public sealed class SuppliersViewModel : PageViewModelBase
{
    public override string ModuleKey => "suppliers";

    public override string Title => "Proveedores";

    public override string Subtitle => "Directorio de proveedores, datos de contacto y vínculo con compras e inventario.";

    public override string IconData => AppIcons.Suppliers;

    public override IReadOnlyList<string> PlannedCapabilities =>
    [
        "Registro de datos de contacto, identificación fiscal y notas comerciales",
        "Asociación de proveedor principal o múltiples proveedores por producto",
        "Consulta de productos suministrados y entradas de compra",
    ];
}
