using Avalonia.Controls;
using Avalonia.Input;

namespace DinaryPOS.Desktop.Features.Purchases;

public partial class PurchaseCreateView : UserControl
{
    public PurchaseCreateView()
    {
        InitializeComponent();
        PurchaseSearchBox.KeyDown += OnSearchBoxKeyDown;
    }

    private void OnSearchBoxKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Return))
        {
            return;
        }

        if (DataContext is PurchaseCreateViewModel vm && vm.TryProcessBarcodeScan())
        {
            e.Handled = true;
        }
    }
}
