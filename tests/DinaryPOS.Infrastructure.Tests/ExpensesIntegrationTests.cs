using DinaryPOS.Application;
using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Application.Features.Expenses.DeleteExpense;
using DinaryPOS.Application.Features.Expenses.DeleteExpenseCategory;
using DinaryPOS.Application.Features.Expenses.GetExpenseCategories;
using DinaryPOS.Application.Features.Expenses.GetExpenses;
using DinaryPOS.Application.Features.Expenses.SaveExpense;
using DinaryPOS.Application.Features.Expenses.SaveExpenseCategory;
using DinaryPOS.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DinaryPOS.Infrastructure.Tests;

public sealed class ExpensesIntegrationTests : IAsyncLifetime
{
    private readonly string _tempDir;
    private readonly ServiceProvider _services;

    public ExpensesIntegrationTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"dinarypos-expenses-tests-{Guid.NewGuid():N}");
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
    public async Task SeedCategories_SaveEditAndDeleteCategory_ShouldSetNullOnExistingExpenses()
    {
        var getCategories = _services.GetRequiredService<GetExpenseCategoriesHandler>();
        var saveCategory = _services.GetRequiredService<SaveExpenseCategoryHandler>();
        var deleteCategory = _services.GetRequiredService<DeleteExpenseCategoryHandler>();
        var saveExpense = _services.GetRequiredService<SaveExpenseHandler>();
        var getExpenses = _services.GetRequiredService<GetExpensesHandler>();

        var seeded = await getCategories.HandleAsync();
        Assert.Contains(seeded, c => c.Name == "Renta");
        Assert.Contains(seeded, c => c.Name == "Servicios");
        Assert.Contains(seeded, c => c.Name == "Insumos y bolsas");

        var catResult = await saveCategory.HandleAsync(new SaveExpenseCategoryRequest(null, "Papelería"));
        Assert.True(catResult.IsSuccess);

        var expResult = await saveExpense.HandleAsync(new SaveExpenseRequest(
            Id: null,
            Concept: "Rollos térmicos",
            CategoryId: catResult.Value,
            Amount: 180m,
            ExpenseDate: new DateOnly(2026, 12, 8),
            Notes: "Paquete de 10"));
        Assert.True(expResult.IsSuccess);

        var deleteCatResult = await deleteCategory.HandleAsync(catResult.Value);
        Assert.True(deleteCatResult.IsSuccess);

        var expenses = await getExpenses.HandleAsync(new ExpensesFilter());
        var row = Assert.Single(expenses.Rows);
        Assert.Null(row.CategoryId);
        Assert.Equal("Sin categoría", row.CategoryName);
        Assert.Equal(180m, expenses.TotalAmount);
    }

    [Fact]
    public async Task ManualDatesSearchInvertedRangeAndDuplicateCategories_ShouldBehaveConsistently()
    {
        var saveCategory = _services.GetRequiredService<SaveExpenseCategoryHandler>();
        var saveExpense = _services.GetRequiredService<SaveExpenseHandler>();
        var getExpenses = _services.GetRequiredService<GetExpensesHandler>();
        var deleteExpense = _services.GetRequiredService<DeleteExpenseHandler>();

        // Duplicate category with different casing/accents should be rejected
        var dup = await saveCategory.HandleAsync(new SaveExpenseCategoryRequest(null, "  servícios "));
        Assert.True(dup.IsFailure);

        // Past and future manual dates allowed
        var exp1 = await saveExpense.HandleAsync(new SaveExpenseRequest(null, "Bolsas plásticas", null, 80m, new DateOnly(2026, 11, 20), "Mayo"));
        Assert.True(exp1.IsSuccess);
        Assert.True((await saveExpense.HandleAsync(new SaveExpenseRequest(null, "Renta adelantada", null, 3000m, new DateOnly(2027, 1, 1), null))).IsSuccess);

        // Accent-insensitive search
        var searchBolsas = await getExpenses.HandleAsync(new ExpensesFilter(SearchText: "plasticas"));
        var found = Assert.Single(searchBolsas.Rows);
        Assert.Equal("Bolsas plásticas", found.Concept);

        // Inverted custom date range returns empty with $0.00
        var inverted = await getExpenses.HandleAsync(new ExpensesFilter(
            FromDate: new DateOnly(2026, 12, 31),
            ToDate: new DateOnly(2026, 12, 1)));
        Assert.Empty(inverted.Rows);
        Assert.Equal(0m, inverted.TotalAmount);

        // Delete manual expense permanently
        Assert.True((await deleteExpense.HandleAsync(exp1.Value)).IsSuccess);
        var remaining = await getExpenses.HandleAsync(new ExpensesFilter());
        Assert.Single(remaining.Rows);
    }

    [Fact]
    public async Task GetExpenses_PaginationLeftJoinAndSearchPagination_ShouldPreserveFullDatasetTotalAmount()
    {
        var saveCategory = _services.GetRequiredService<SaveExpenseCategoryHandler>();
        var saveExpense = _services.GetRequiredService<SaveExpenseHandler>();
        var getExpenses = _services.GetRequiredService<GetExpensesHandler>();

        var catRes = await saveCategory.HandleAsync(new SaveExpenseCategoryRequest(null, "Logística"));
        Assert.True(catRes.IsSuccess);

        // Create 5 expenses: 3 with category "Logística" ($100, $200, $300), 2 without category ($50, $75) -> Total = $725
        await saveExpense.HandleAsync(new SaveExpenseRequest(null, "Flete 1", catRes.Value, 100m, new DateOnly(2026, 12, 1), "Envío"));
        await saveExpense.HandleAsync(new SaveExpenseRequest(null, "Flete 2", catRes.Value, 200m, new DateOnly(2026, 12, 2), "Envío"));
        await saveExpense.HandleAsync(new SaveExpenseRequest(null, "Papel", null, 50m, new DateOnly(2026, 12, 3), null));
        await saveExpense.HandleAsync(new SaveExpenseRequest(null, "Flete 3", catRes.Value, 300m, new DateOnly(2026, 12, 4), "Envío"));
        await saveExpense.HandleAsync(new SaveExpenseRequest(null, "Cinta", null, 75m, new DateOnly(2026, 12, 5), null));

        var page1 = await getExpenses.HandleAsync(new ExpensesFilter(), new PageRequest(1, 2));
        Assert.Equal(5, page1.Count);
        Assert.Equal(725.00m, page1.TotalAmount);
        Assert.Equal(1, page1.PageNumber);
        Assert.Equal(2, page1.Rows.Count);
        Assert.Equal(["Cinta", "Flete 3"], page1.Rows.Select(r => r.Concept).ToArray());
        Assert.Equal("Sin categoría", page1.Rows[0].CategoryName);
        Assert.Equal("Logística", page1.Rows[1].CategoryName);

        var page3 = await getExpenses.HandleAsync(new ExpensesFilter(), new PageRequest(3, 2));
        Assert.Equal(5, page3.Count);
        Assert.Equal(725.00m, page3.TotalAmount);
        Assert.Equal(3, page3.PageNumber);
        Assert.Equal("Flete 1", Assert.Single(page3.Rows).Concept);

        // Accent-insensitive search by category "logistica" across pages -> 3 matches, total = $600
        var searchPage1 = await getExpenses.HandleAsync(new ExpensesFilter(SearchText: "logistica"), new PageRequest(1, 2));
        Assert.Equal(3, searchPage1.Count);
        Assert.Equal(600.00m, searchPage1.TotalAmount);
        Assert.Equal(["Flete 3", "Flete 2"], searchPage1.Rows.Select(r => r.Concept).ToArray());

        var searchPage2 = await getExpenses.HandleAsync(new ExpensesFilter(SearchText: "logistica"), new PageRequest(2, 2));
        Assert.Equal(3, searchPage2.Count);
        Assert.Equal(600.00m, searchPage2.TotalAmount);
        Assert.Equal("Flete 1", Assert.Single(searchPage2.Rows).Concept);
    }
}
