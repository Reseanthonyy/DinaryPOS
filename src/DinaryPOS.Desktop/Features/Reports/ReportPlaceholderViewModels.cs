using DinaryPOS.Desktop.Common;

namespace DinaryPOS.Desktop.Features.Reports;

public sealed class SalesCollectionsReportViewModel : PageViewModelBase
{
    public override string ModuleKey => "reports-sales-collections";

    public override string Title => "Ventas y cobranza";

    public override string Subtitle => string.Empty;

    public override string IconData => AppIcons.Reports;
}

public sealed class SalesByCustomerReportViewModel : PageViewModelBase
{
    public override string ModuleKey => "reports-sales-by-customer";

    public override string Title => "Ventas por cliente";

    public override string Subtitle => string.Empty;

    public override string IconData => AppIcons.Reports;
}

public sealed class ProfitByCustomerReportViewModel : PageViewModelBase
{
    public override string ModuleKey => "reports-profit-by-customer";

    public override string Title => "Ganancias por cliente";

    public override string Subtitle => string.Empty;

    public override string IconData => AppIcons.Reports;
}
