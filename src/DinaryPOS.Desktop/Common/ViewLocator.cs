using Avalonia.Controls;
using Avalonia.Controls.Templates;
using DinaryPOS.Desktop.Controls;
using DinaryPOS.Desktop.Features.BusinessIntelligence;
using DinaryPOS.Desktop.Features.CashRegister;
using DinaryPOS.Desktop.Features.Categories;
using DinaryPOS.Desktop.Features.Customers;
using DinaryPOS.Desktop.Features.Dashboard;
using DinaryPOS.Desktop.Features.Expenses;
using DinaryPOS.Desktop.Features.Inventory;
using DinaryPOS.Desktop.Features.InventoryCounts;
using DinaryPOS.Desktop.Features.Pos;
using DinaryPOS.Desktop.Features.Purchases;
using DinaryPOS.Desktop.Features.Quotations;
using DinaryPOS.Desktop.Features.Reports;
using DinaryPOS.Desktop.Features.SalesGroups;
using DinaryPOS.Desktop.Features.Settings;
using DinaryPOS.Desktop.Features.Shrinkages;
using DinaryPOS.Desktop.Features.Suppliers;
using DinaryPOS.Desktop.Features.Users;

namespace DinaryPOS.Desktop.Common;

/// <summary>
/// Explicit, reflection-free ViewLocator mapping ViewModels to Views.
/// </summary>
public sealed class ViewLocator : IDataTemplate
{
    private static readonly Dictionary<Type, Func<Control>> ViewFactories = new()
    {
        [typeof(DashboardViewModel)] = () => new DashboardView(),
        [typeof(BusinessIntelligenceHubViewModel)] = () => new BusinessIntelligenceHubView(),
        [typeof(SmartRestockViewModel)] = () => new SmartRestockView(),
        [typeof(AbcAnalysisViewModel)] = () => new AbcAnalysisView(),
        [typeof(DeadStockViewModel)] = () => new DeadStockView(),
        [typeof(SalesPatternsViewModel)] = () => new SalesPatternsView(),
        [typeof(PosViewModel)] = () => new PosView(),
        [typeof(ProductsHubViewModel)] = () => new ProductsHubView(),
        [typeof(InventoryViewModel)] = () => new InventoryView(),
        [typeof(CatalogImportViewModel)] = () => new CatalogImportView(),
        [typeof(CategoriesViewModel)] = () => new CategoriesView(),
        [typeof(SuppliersViewModel)] = () => new SuppliersView(),
        [typeof(CustomersViewModel)] = () => new CustomersView(),
        [typeof(UsersViewModel)] = () => new UsersView(),
        [typeof(SalesGroupsViewModel)] = () => new SalesGroupsView(),
        [typeof(CashRegisterViewModel)] = () => new CashRegisterView(),
        [typeof(ReportsViewModel)] = () => new ReportsView(),
        [typeof(SalesReportViewModel)] = () => new SalesReportView(),
        [typeof(SalesCollectionsReportViewModel)] = () => new ReportsView(),
        [typeof(SalesByCustomerReportViewModel)] = () => new ReportsView(),
        [typeof(ProfitByProductReportViewModel)] = () => new ProfitByProductReportView(),
        [typeof(ProfitByCustomerReportViewModel)] = () => new ReportsView(),
        [typeof(MonthlyProfitReportViewModel)] = () => new MonthlyProfitReportView(),
        [typeof(ShrinkageReportViewModel)] = () => new ShrinkageReportView(),
        [typeof(PurchasesHubViewModel)] = () => new PurchasesHubView(),
        [typeof(PurchaseDraftsViewModel)] = () => new PurchaseDraftsView(),
        [typeof(PurchaseCreateViewModel)] = () => new PurchaseCreateView(),
        [typeof(CompletedPurchasesViewModel)] = () => new CompletedPurchasesView(),
        [typeof(InventoryCountsHubViewModel)] = () => new InventoryCountsHubView(),
        [typeof(InventoryCountDraftsViewModel)] = () => new InventoryCountDraftsView(),
        [typeof(InventoryCountCreateViewModel)] = () => new InventoryCountCreateView(),
        [typeof(CompletedInventoryCountsViewModel)] = () => new CompletedInventoryCountsView(),
        [typeof(ShrinkagesHubViewModel)] = () => new ShrinkagesHubView(),
        [typeof(ShrinkageDraftsViewModel)] = () => new ShrinkageDraftsView(),
        [typeof(ShrinkageCreateViewModel)] = () => new ShrinkageCreateView(),
        [typeof(CompletedShrinkagesViewModel)] = () => new CompletedShrinkagesView(),
        [typeof(QuotationsHubViewModel)] = () => new QuotationsHubView(),
        [typeof(PendingQuotationsViewModel)] = () => new PendingQuotationsView(),
        [typeof(CompletedQuotationsViewModel)] = () => new CompletedQuotationsView(),
        [typeof(ExpensesHubViewModel)] = () => new ExpensesHubView(),
        [typeof(ExpenseHistoryViewModel)] = () => new ExpenseHistoryView(),
        [typeof(ExpenseCategoriesViewModel)] = () => new ExpenseCategoriesView(),
        [typeof(SettingsViewModel)] = () => new SettingsView(),
        [typeof(AppearanceSettingsViewModel)] = () => new AppearanceSettingsView(),
        [typeof(BusinessSettingsViewModel)] = () => new BusinessSettingsView(),
        [typeof(PrintingSettingsViewModel)] = () => new PrintingSettingsView(),
        [typeof(SettingsPlaceholderTabViewModel)] = () => new ModulePlaceholderView(),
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
