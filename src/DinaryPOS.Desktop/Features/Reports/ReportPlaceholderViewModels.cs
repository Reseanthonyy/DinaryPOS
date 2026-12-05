using DinaryPOS.Desktop.Common;

namespace DinaryPOS.Desktop.Features.Reports;

public sealed class SalesCollectionsReportViewModel : PageViewModelBase
{
    public override string ModuleKey => "reports-sales-collections";

    public override string Title => "Ventas y cobranza";

    public override string Subtitle => "Desglose de cobros por método de pago y seguimiento de cobranza.";

    public override string IconData => AppIcons.Reports;
}

public sealed class SalesByCustomerReportViewModel : PageViewModelBase
{
    public override string ModuleKey => "reports-sales-by-customer";

    public override string Title => "Ventas por cliente";

    public override string Subtitle => "Resumen de compras realizadas por cada cliente registrado.";

    public override string IconData => AppIcons.Reports;
}

public sealed class ProfitByProductReportViewModel : PageViewModelBase
{
    public override string ModuleKey => "reports-profit-by-product";

    public override string Title => "Ganancias por producto";

    public override string Subtitle => "Utilidad neta generada por producto a partir de los snapshots históricos.";

    public override string IconData => AppIcons.Reports;
}

public sealed class ProfitByCustomerReportViewModel : PageViewModelBase
{
    public override string ModuleKey => "reports-profit-by-customer";

    public override string Title => "Ganancias por cliente";

    public override string Subtitle => "Utilidad acumulada por cliente en el periodo seleccionado.";

    public override string IconData => AppIcons.Reports;
}
