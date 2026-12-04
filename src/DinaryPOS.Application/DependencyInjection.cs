using DinaryPOS.Application.Features.Inventory;
using Microsoft.Extensions.DependencyInjection;

namespace DinaryPOS.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddTransient<IInventoryService, InventoryService>();

        return services;
    }
}
