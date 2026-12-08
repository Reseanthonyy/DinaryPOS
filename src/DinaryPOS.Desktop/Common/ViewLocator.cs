using Avalonia.Controls;
using Avalonia.Controls.Templates;
using DinaryPOS.Desktop.Features.CashRegister;
using DinaryPOS.Desktop.Features.Categories;
using DinaryPOS.Desktop.Features.Dashboard;
using DinaryPOS.Desktop.Features.Expenses;
using DinaryPOS.Desktop.Features.Inventory;
using DinaryPOS.Desktop.Features.Pos;
using DinaryPOS.Desktop.Features.Purchases;
using DinaryPOS.Desktop.Features.Reports;
using DinaryPOS.Desktop.Features.SalesGroups;
using DinaryPOS.Desktop.Features.Settings;
using DinaryPOS.Desktop.Features.Shrinkage;
using DinaryPOS.Desktop.Features.Suppliers;

namespace DinaryPOS.Desktop.Common;

/// <summary>
/// Explicit, reflection-free ViewLocator mapping ViewModels to Views.
/// </summary>
public sealed class ViewLocator : IDataTemplate
{
    private static readonly Dictionary<Type, Func<Control>> ViewFactories = new()
    {
        [typeof(DashboardViewModel)] = () => new DashboardView(),
        [typeof(PosViewModel)] = () => new PosView(),
        [typeof(ProductsHubViewModel)] = () => new ProductsHubView(),
        [typeof(InventoryViewModel)] = () => new InventoryView(),
        [typeof(CatalogImportViewModel)] = () => new CatalogImportView(),
        [typeof(CategoriesViewModel)] = () => new CategoriesView(),
        [typeof(SuppliersViewModel)] = () => new SuppliersView(),
        [typeof(SalesGroupsViewModel)] = () => new SalesGroupsView(),
        [typeof(CashRegisterViewModel)] = () => new CashRegisterView(),
        [typeof(ReportsViewModel)] = () => new ReportsView(),
        [typeof(SalesReportViewModel)] = () => new SalesReportView(),
        [typeof(SalesCollectionsReportViewModel)] = () => new ReportsView(),
        [typeof(SalesByCustomerReportViewModel)] = () => new ReportsView(),
        [typeof(ProfitByProductReportViewModel)] = () => new ReportsView(),
        [typeof(ProfitByCustomerReportViewModel)] = () => new ReportsView(),
        [typeof(PurchasesHubViewModel)] = () => new PurchasesHubView(),
        [typeof(PurchaseDraftsViewModel)] = () => new PurchaseDraftsView(),
        [typeof(PurchaseCreateViewModel)] = () => new PurchaseCreateView(),
        [typeof(CompletedPurchasesViewModel)] = () => new CompletedPurchasesView(),
        [typeof(ExpensesHubViewModel)] = () => new ExpensesHubView(),
        [typeof(ExpenseHistoryViewModel)] = () => new ExpenseHistoryView(),
        [typeof(RecurringExpensesViewModel)] = () => new RecurringExpensesView(),
        [typeof(ExpenseCategoriesViewModel)] = () => new ExpenseCategoriesView(),
        [typeof(ShrinkageHubViewModel)] = () => new ShrinkageHubView(),
        [typeof(ShrinkageDraftsViewModel)] = () => new ShrinkageDraftsView(),
        [typeof(ShrinkageCreateViewModel)] = () => new ShrinkageCreateView(),
        [typeof(CompletedShrinkagesViewModel)] = () => new CompletedShrinkagesView(),
        [typeof(SettingsViewModel)] = () => new SettingsView(),
    };

    public Control? Build(object? param)
    {
        if (param is null)
        {
            return null;
        }

        if (ViewFactories.TryGetValue(param.GetType(), out var factory))
        {
            return factory();
        }

        return new TextBlock
        {
            Text = $"Vista no registrada para: {param.GetType().Name}",
        };
    }

    public bool Match(object? data) => data is ViewModelBase;
}
