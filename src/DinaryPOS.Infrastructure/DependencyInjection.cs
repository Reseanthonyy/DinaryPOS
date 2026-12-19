using DinaryPOS.Application.Abstractions.Export;
using DinaryPOS.Application.Abstractions.Import;
using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Abstractions.Printing;
using DinaryPOS.Application.Abstractions.Security;
using DinaryPOS.Application.Abstractions.Storage;
using DinaryPOS.Infrastructure.Export;
using DinaryPOS.Infrastructure.Import;
using DinaryPOS.Infrastructure.Persistence;
using DinaryPOS.Infrastructure.Persistence.Repositories;
using DinaryPOS.Infrastructure.Printing;
using DinaryPOS.Infrastructure.Security;
using DinaryPOS.Infrastructure.Storage;
using Microsoft.Data.Sqlite;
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
        var builder = new SqliteConnectionStringBuilder(
            sqliteConnectionString ?? $"Data Source={AppPaths.DatabasePath}")
        {
            ForeignKeys = true,
            DefaultTimeout = 5,
        };

        services.AddSingleton(TimeProvider.System);
        services.AddDbContextFactory<DinaryPosDbContext>(options =>
            options.UseSqlite(builder.ToString()));

        services.AddSingleton<IDatabaseInitializer, DatabaseInitializer>();
        services.AddSingleton<IProductImageStorage>(_ => new LocalProductImageStorage(dataDirectory));
        services.AddSingleton<IBusinessLogoStorage>(_ => new LocalBusinessLogoStorage(dataDirectory));
        services.AddSingleton<IUserPreferencesStorage>(_ => new LocalUserPreferencesStorage(dataDirectory));
        services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
        services.AddSingleton<IReceiptFormatter, EscPosReceiptFormatter>();
        services.AddSingleton<IRawPrinterTransport, OsRawPrinterTransport>();
        services.AddSingleton<ISystemPrinterDiscovery, SystemPrinterDiscovery>();
        services.AddSingleton<IReceiptPdfExporter, QuestPdfReceiptExporter>();
        services.AddSingleton<ITicketPrinterService, TicketPrinterService>();
        services.AddTransient<IUserRepository, UserRepository>();
        services.AddTransient<IBusinessProfileRepository, BusinessProfileRepository>();
        services.AddTransient<IInventoryRepository, InventoryRepository>();
        services.AddTransient<ICategoryRepository, CategoryRepository>();
        services.AddTransient<ISupplierRepository, SupplierRepository>();
        services.AddTransient<ISalesGroupRepository, SalesGroupRepository>();
        services.AddTransient<ISaleRepository, SaleRepository>();
        services.AddTransient<IQuotationRepository, QuotationRepository>();
        services.AddTransient<ISalesReportRepository, SalesReportRepository>();
        services.AddTransient<ICashRegisterRepository, CashRegisterRepository>();
        services.AddTransient<ICustomerRepository, CustomerRepository>();
        services.AddTransient<IPurchaseRepository, PurchaseRepository>();
        services.AddTransient<IInventoryCountRepository, InventoryCountRepository>();
        services.AddTransient<IShrinkageRepository, ShrinkageRepository>();
        services.AddTransient<IExpenseRepository, ExpenseRepository>();
        services.AddTransient<ICatalogImportRepository, CatalogImportRepository>();
        services.AddTransient<IDashboardRepository, DashboardRepository>();
        services.AddTransient<IBusinessIntelligenceRepository, BusinessIntelligenceRepository>();
        services.AddTransient<IMonthlyProfitRepository, MonthlyProfitRepository>();
        services.AddTransient<IProfitByProductRepository, ProfitByProductRepository>();
        services.AddSingleton<ITabularFileReader, TabularFileReader>();
        services.AddSingleton<ITabularFileWriter, TabularFileWriter>();

        return services;
    }
}
