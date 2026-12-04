using DinaryPOS.Desktop.Common;

namespace DinaryPOS.Desktop.Navigation;

public interface INavigationService
{
    PageViewModelBase? CurrentPage { get; }

    event EventHandler<PageViewModelBase>? CurrentPageChanged;

    void NavigateTo(Type pageViewModelType);

    void NavigateTo<TViewModel>() where TViewModel : PageViewModelBase;
}
