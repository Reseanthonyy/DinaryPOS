using DinaryPOS.Application;
using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Features.Customers.DeleteCustomer;
using DinaryPOS.Application.Features.Customers.GetCustomers;
using DinaryPOS.Application.Features.Customers.SaveCustomer;
using DinaryPOS.Application.Features.Inventory.SaveProduct;
using DinaryPOS.Application.Features.Reports.GetSalesReport;
using DinaryPOS.Application.Features.Sales.CompleteSale;
using DinaryPOS.Application.Features.Sales.PosCustomers;
using DinaryPOS.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DinaryPOS.Infrastructure.Tests;

public sealed class CustomerRepositoryTests : IAsyncLifetime
{
    private readonly string _tempDir;
    private readonly ServiceProvider _services;

    public CustomerRepositoryTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"dinarypos-customers-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        var dbPath = Path.Combine(_tempDir, "test.db");

        var collection = new ServiceCollection();
        collection
            .AddApplication()
            .AddInfrastructure(
                sqliteConnectionString: $"Data Source={dbPath}",
                dataDirectory: _tempDir);

        _services = collection.BuildServiceProvider();
    }

    public async Task InitializeAsync()
    {
        var initializer = _services.GetRequiredService<IDatabaseInitializer>();
        await initializer.InitializeAsync();
    }

    public async Task DisposeAsync()
    {
        await _services.DisposeAsync();
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task CustomerCrudAndSoftDelete_ShouldPersistNotesCountSalesAndPreserveHistory()
    {
        var saveCustomer = _services.GetRequiredService<SaveCustomerHandler>();
        var getCustomers = _services.GetRequiredService<GetCustomersHandler>();
        var deleteCustomer = _services.GetRequiredService<DeleteCustomerHandler>();
        var posCustomers = _services.GetRequiredService<PosCustomersHandler>();
        var saveProduct = _services.GetRequiredService<SaveProductHandler>();
        var completeSale = _services.GetRequiredService<CompleteSaleHandler>();
        var salesReport = _services.GetRequiredService<GetSalesReportHandler>();

        // 1. Create customer with Notes
        var createResult = await saveCustomer.HandleAsync(new SaveCustomerRequest(
            Id: null,
            Name: "José Hernández",
            Phone: "5511223344",
            Email: "jose@ejemplo.com",
            Notes: "Calle Hidalgo #12"));
        Assert.True(createResult.IsSuccess);
        var customerId = createResult.Value;

        // 2. Seed product and complete 1 sale assigned to this customer
        var unitId = (await _services.GetRequiredService<IInventoryRepository>().GetLookupsAsync()).Units[0].Id;
        var prodResult = await saveProduct.CreateAsync(new SaveProductRequest(
            Name: "Agua 1L",
            Description: null,
            LocationReference: null,
            Barcode: "75099901",
            CurrentStock: 20m,
            MinStock: 2m,
            MaxStock: null,
            UnitOfMeasureId: unitId,
            CategoryId: null,
            SupplierId: null,
            PurchasePrice: 8m,
            SalePrice: 15m,
            WholesaleMinQuantity: null,
            WholesalePrice: null,
            TaxRate: null,
            SourceImageFilePath: null,
            RemoveExistingImage: false,
            SalesGroupIds: []));
        Assert.True(prodResult.IsSuccess);

        var saleResult = await completeSale.HandleAsync(new CompleteSaleRequest(
            Items: [new CompleteSaleItemRequest(prodResult.Value, 2m)],
            CashAmount: 30m,
            CardAmount: 0m,
            TransferAmount: 0m,
            CustomerId: customerId,
            IsQuickPayExact: true));
        Assert.True(saleResult.IsSuccess);

        // 3. GetListAsync shows SalesCount = 1 and searches accent-insensitively across Notes too
        var byNote = await getCustomers.HandleAsync(new CustomerFilter("hidalgo"));
        var dto = Assert.Single(byNote);
        Assert.Equal("José Hernández", dto.Name);
        Assert.Equal("Calle Hidalgo #12", dto.Notes);
        Assert.Equal(1, dto.SalesCount);

        // 4. Update customer fields & notes
        var updateResult = await saveCustomer.HandleAsync(new SaveCustomerRequest(
            Id: customerId,
            Name: "José M. Hernández",
            Phone: "5599887766",
            Email: null,
            Notes: "Nota actualizada"));
        Assert.True(updateResult.IsSuccess);

        var updatedList = await getCustomers.HandleAsync();
        var updatedDto = Assert.Single(updatedList);
        Assert.Equal("José M. Hernández", updatedDto.Name);
        Assert.Equal("Nota actualizada", updatedDto.Notes);

        // 5. Soft delete hides from directory & POS search, preserves historical sale snapshot, and frees name
        var deleteResult = await deleteCustomer.HandleAsync(customerId);
        Assert.True(deleteResult.IsSuccess);

        Assert.Empty(await getCustomers.HandleAsync());
        Assert.Empty(await posCustomers.SearchAsync("Hernández"));

        var report = await salesReport.HandleAsync(new SalesReportFilter());
        var saleItem = Assert.Single(report.Rows);
        Assert.Equal("José Hernández", saleItem.CustomerName);

        var recreateResult = await saveCustomer.HandleAsync(new SaveCustomerRequest(
            Id: null,
            Name: "José M. Hernández",
            Phone: null,
            Email: null,
            Notes: null));
        Assert.True(recreateResult.IsSuccess);
    }
}
