using DinaryPOS.Desktop.Common;

namespace DinaryPOS.Desktop.Features.Categories;

public sealed class CategoriesViewModel : PageViewModelBase
{
    public override string ModuleKey => "categories";

    public override string Title => "Categorías";

    public override string Subtitle => "Organización y clasificación estructurada del catálogo de productos.";

    public override string IconData => AppIcons.Categories;

    public override IReadOnlyList<string> PlannedCapabilities =>
    [
        "Alta, edición y activación/desactivación de categorías",
        "Soporte opcional para subcategorías jerárquicas",
        "Filtrado de inventario y reportes por categoría",
    ];
}
