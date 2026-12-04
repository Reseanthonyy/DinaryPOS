using DinaryPOS.Desktop.Common;

namespace DinaryPOS.Desktop.Features.Reports;

public sealed class ReportsViewModel : PageViewModelBase
{
    public override string ModuleKey => "reports";

    public override string Title => "Reportes";

    public override string Subtitle => "Resumen de ventas, productos más vendidos, utilidad estimada e inventario bajo.";

    public override string IconData => AppIcons.Reports;

    public override string StatusLabel => "Fase futura";

    public override IReadOnlyList<string> PlannedCapabilities =>
    [
        "Ventas por día, rango de fechas y método de pago",
        "Ranking de productos más vendidos y margen estimado",
        "Alertas de stock bajo y valuación de inventario",
    ];
}
