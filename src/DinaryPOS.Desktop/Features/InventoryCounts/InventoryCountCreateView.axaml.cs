using Avalonia;
using Avalonia.Controls;
using DinaryPOS.Desktop.Common;

namespace DinaryPOS.Desktop.Features.InventoryCounts;

public partial class InventoryCountCreateView : UserControl
{
    private readonly ScannerTableViewAttachment _scannerAttachment;

    public InventoryCountCreateView()
    {
        InitializeComponent();
        _scannerAttachment = new ScannerTableViewAttachment(
            host: this,
            searchBox: InventoryCountSearchBox,
            productsList: InventoryCountProductsList,
            getViewModel: () => DataContext as IScannerTableViewModel);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _scannerAttachment.OnAttachedToVisualTree();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _scannerAttachment.OnDetachedFromVisualTree();
        base.OnDetachedFromVisualTree(e);
    }
}
