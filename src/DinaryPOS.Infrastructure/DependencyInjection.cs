using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Abstractions.Storage;
using DinaryPOS.Infrastructure.Persistence;
using DinaryPOS.Infrastructure.Persistence.Repositories;
using DinaryPOS.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DinaryPOS.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        string? sqliteConnectionString = null,
        string? dataDirectory = null)
    {
        var connectionString = sqliteConnectionString ?? $"Data Source={AppPaths.DatabasePath}";

        services.AddSingleton(TimeProvider.System);
        services.AddDbContextFactory<DinaryPosDbContext>(options =>
            options.UseSqlite(connectionString));

        services.AddSingleton<IDatabaseInitializer, DatabaseInitializer>();
        services.AddSingleton<IProductImageStorage>(_ => new LocalProductImageStorage(dataDirectory));
        services.AddTransient<IInventoryRepository, InventoryRepository>();
        services.AddTransient<ICategoryRepository, CategoryRepository>();
        services.AddTransient<ISupplierRepository, SupplierRepository>();
        services.AddTransient<ISalesGroupRepository, SalesGroupRepository>();
        services.AddTransient<ISaleRepository, SaleRepository>();
        services.AddTransient<ICustomerRepository, CustomerRepository>();

        return services;
    }
}
