using DinaryPOS.Desktop.Common;

namespace DinaryPOS.Desktop.Features.Tools;

public sealed class ToolsViewModel : PageViewModelBase
{
    public override string ModuleKey => "tools";

    public override string Title => "Respaldos y Utilidades";

    public override string Subtitle => "Respaldo local de base de datos y utilidades operativas del sistema.";

    public override string IconData => AppIcons.Tools;

    public override IReadOnlyList<string> PlannedCapabilities =>
    [
        "Exportación y restauración manual de respaldos de la base de datos SQLite",
        "Utilidades operativas (compras, merma y ajustes masivos cuando se requieran)",
    ];
}
