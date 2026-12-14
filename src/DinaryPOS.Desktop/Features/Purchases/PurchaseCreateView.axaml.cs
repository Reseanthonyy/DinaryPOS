using Avalonia;
using Avalonia.Controls;
using DinaryPOS.Desktop.Common;

namespace DinaryPOS.Desktop.Features.Purchases;

public partial class PurchaseCreateView : UserControl
{
    private readonly ScannerTableViewAttachment _scannerAttachment;

    public PurchaseCreateView()
    {
        InitializeComponent();
        _scannerAttachment = new ScannerTableViewAttachment(
            host: this,
            searchBox: PurchaseSearchBox,
            productsList: PurchaseProductsList,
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
