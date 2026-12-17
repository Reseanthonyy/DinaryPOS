using Avalonia;
using Avalonia.Controls;
using DinaryPOS.Desktop.Common;

namespace DinaryPOS.Desktop.Features.Shrinkages;

public partial class ShrinkageCreateView : UserControl
{
    private readonly ScannerTableViewAttachment _scannerAttachment;

    public ShrinkageCreateView()
    {
        InitializeComponent();
        _scannerAttachment = new ScannerTableViewAttachment(
            host: this,
            searchBox: ShrinkageSearchBox,
            productsList: ShrinkageProductsList,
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
