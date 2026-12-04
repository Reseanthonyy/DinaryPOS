using DinaryPOS.Application.Features.Categories.DeleteCategory;
using DinaryPOS.Application.Features.Categories.GetCategories;
using DinaryPOS.Application.Features.Categories.SaveCategory;
using DinaryPOS.Application.Features.Inventory;
using DinaryPOS.Application.Features.Suppliers.DeleteSupplier;
using DinaryPOS.Application.Features.Suppliers.GetSuppliers;
using DinaryPOS.Application.Features.Suppliers.SaveSupplier;
using Microsoft.Extensions.DependencyInjection;

namespace DinaryPOS.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddTransient<IInventoryService, InventoryService>();

        // Categories
        services.AddTransient<GetCategoriesHandler>();
        services.AddTransient<SaveCategoryHandler>();
        services.AddTransient<DeleteCategoryHandler>();

        // Suppliers
        services.AddTransient<GetSuppliersHandler>();
        services.AddTransient<SaveSupplierHandler>();
        services.AddTransient<DeleteSupplierHandler>();

        return services;
    }
}
