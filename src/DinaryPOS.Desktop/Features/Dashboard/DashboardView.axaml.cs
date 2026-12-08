using Avalonia;
using Avalonia.Controls;
using Avalonia.Styling;

namespace DinaryPOS.Desktop.Features.Dashboard;

public partial class DashboardView : UserControl
{
    public DashboardView()
    {
        InitializeComponent();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ActualThemeVariantChanged += OnThemeVariantChanged;
        ApplyCurrentTheme();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        ActualThemeVariantChanged -= OnThemeVariantChanged;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnThemeVariantChanged(object? sender, EventArgs e)
        => ApplyCurrentTheme();

    private void ApplyCurrentTheme()
    {
        if (DataContext is DashboardViewModel vm)
        {
            vm.ApplyThemeColors(ActualThemeVariant == ThemeVariant.Dark);
        }
    }
}
