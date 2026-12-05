using DinaryPOS.Desktop.Common;

namespace DinaryPOS.Desktop.Features.Dashboard;

public sealed class DashboardViewModel : PageViewModelBase
{
    public override string ModuleKey => "dashboard";

    public override string Title => "Tablero";

    public override string Subtitle => "Resumen general del negocio: indicadores clave, rentabilidad y alertas de inventario.";

    public override string IconData => AppIcons.Dashboard;

    public override IReadOnlyList<string> PlannedCapabilities =>
    [
        "Indicadores principales: valor del inventario, gastos del mes, pedidos por entregar, cuentas por cobrar y cuentas por pagar",
        "Gráfica horizontal de rentabilidad comparando Ventas vs Compras",
        "Alertas rápidas de productos en desabastecimiento o bajo stock mínimo",
    ];
}
