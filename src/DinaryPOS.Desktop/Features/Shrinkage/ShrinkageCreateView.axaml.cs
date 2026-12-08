using Avalonia.Controls;
using Avalonia.Input;

namespace DinaryPOS.Desktop.Features.Shrinkage;

public partial class ShrinkageCreateView : UserControl
{
    public ShrinkageCreateView()
    {
        InitializeComponent();
        ShrinkageSearchBox.KeyDown += OnSearchBoxKeyDown;
    }

    private void OnSearchBoxKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Return))
        {
            return;
        }

        if (DataContext is ShrinkageCreateViewModel vm && vm.TryProcessBarcodeScan())
        {
            e.Handled = true;
        }
    }
}
