using DinaryPOS.Desktop.Common;
using Microsoft.Extensions.DependencyInjection;

namespace DinaryPOS.Desktop.Navigation;

public sealed class NavigationService : INavigationService
{
    private readonly IServiceProvider _serviceProvider;

    public NavigationService(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    public PageViewModelBase? CurrentPage { get; private set; }

    public event EventHandler<PageViewModelBase>? CurrentPageChanged;

    public void NavigateTo<TViewModel>() where TViewModel : PageViewModelBase
        => NavigateTo(typeof(TViewModel));

    public void NavigateTo(Type pageViewModelType)
    {
        if (!typeof(PageViewModelBase).IsAssignableFrom(pageViewModelType))
        {
            throw new ArgumentException(
                $"{pageViewModelType.Name} must inherit from {nameof(PageViewModelBase)}.",
                nameof(pageViewModelType));
        }

        var page = (PageViewModelBase)_serviceProvider.GetRequiredService(pageViewModelType);
        CurrentPage = page;
        page.OnNavigatedTo();
        CurrentPageChanged?.Invoke(this, page);
    }
}
