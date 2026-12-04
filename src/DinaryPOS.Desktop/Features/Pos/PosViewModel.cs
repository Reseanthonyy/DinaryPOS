using DinaryPOS.Desktop.Common;

namespace DinaryPOS.Desktop.Features.Pos;

public sealed class PosViewModel : PageViewModelBase
{
    public override string ModuleKey => "pos";

    public override string Title => "Punto de Venta";

    public override string Subtitle => "Operación de caja, escaneo rápido, cobro y accesos por grupos de venta.";

    public override string IconData => AppIcons.Pos;

    public override string StatusLabel => "Prioritario · Fase inicial";

    public override bool IsPriorityModule => true;

    public override IReadOnlyList<string> PlannedCapabilities =>
    [
        "Búsqueda instantánea por código de barras, SKU/referencia o nombre",
        "Panel rápido de grupos de venta (Favoritos, más vendidos, accesos rápidos)",
        "Aplicación automática de precio de mayoreo según cantidad",
        "Cálculo de IVA, descuentos y cobro con pagos simples o mixtos",
        "Emisión de ticket simulado y anulación controlada de ventas",
    ];
}
