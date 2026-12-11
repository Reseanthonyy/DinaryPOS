using Avalonia.Controls;
using Avalonia.Input;

namespace DinaryPOS.Desktop.Features.InventoryCounts;

public partial class InventoryCountCreateView : UserControl
{
    public InventoryCountCreateView()
    {
        InitializeComponent();
        InventoryCountSearchBox.KeyDown += OnSearchBoxKeyDown;
    }

    private void OnSearchBoxKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Return))
        {
            return;
        }

        if (DataContext is InventoryCountCreateViewModel vm && vm.TryProcessBarcodeScan())
        {
            e.Handled = true;
        }
    }
}
