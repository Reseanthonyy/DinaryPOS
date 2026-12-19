using DinaryPOS.Application.Abstractions.Security;
using DinaryPOS.Application.Features.BusinessIntelligence.GetAbcAnalysis;
using DinaryPOS.Application.Features.BusinessIntelligence.GetDeadStock;
using DinaryPOS.Application.Features.BusinessIntelligence.GetSalesPatterns;
using DinaryPOS.Application.Features.BusinessIntelligence.GetSmartRestock;
using DinaryPOS.Application.Features.CashRegister.CloseCashRegister;
using DinaryPOS.Application.Features.CashRegister.DepositCash;
using DinaryPOS.Application.Features.CashRegister.GetActiveCashRegister;
using DinaryPOS.Application.Features.CashRegister.GetCashRegisterCutDetail;
using DinaryPOS.Application.Features.CashRegister.GetCashRegisterCuts;
using DinaryPOS.Application.Features.CashRegister.GetUnpaidPurchasesForCash;
using DinaryPOS.Application.Features.CashRegister.OpenCashRegister;
using DinaryPOS.Application.Features.CashRegister.WithdrawCash;
using DinaryPOS.Application.Features.Categories.DeleteCategory;
using DinaryPOS.Application.Features.Categories.GetCategories;
using DinaryPOS.Application.Features.Categories.SaveCategory;
using DinaryPOS.Application.Features.Customers.DeleteCustomer;
using DinaryPOS.Application.Features.Customers.GetCustomers;
using DinaryPOS.Application.Features.Customers.SaveCustomer;
using DinaryPOS.Application.Features.Dashboard.GetDashboardSummary;
using DinaryPOS.Application.Features.Expenses.DeleteExpense;
using DinaryPOS.Application.Features.Expenses.DeleteExpenseCategory;
using DinaryPOS.Application.Features.Expenses.GetExpenseCategories;
using DinaryPOS.Application.Features.Expenses.GetExpenses;
using DinaryPOS.Application.Features.Expenses.SaveExpense;
using DinaryPOS.Application.Features.Expenses.SaveExpenseCategory;
using DinaryPOS.Application.Features.Inventory.BulkUpdateProducts;
using DinaryPOS.Application.Features.Inventory.ExportProducts;
using DinaryPOS.Application.Features.Inventory.GetInventoryLookups;
using DinaryPOS.Application.Features.Inventory.GetProductById;
using DinaryPOS.Application.Features.Inventory.GetProducts;
using DinaryPOS.Application.Features.Inventory.ImportProducts;
using DinaryPOS.Application.Features.Inventory.QuickCreateLookup;
using DinaryPOS.Application.Features.Inventory.SaveProduct;
using DinaryPOS.Application.Features.Inventory.SetProductActive;
using DinaryPOS.Application.Features.InventoryCounts.CompleteInventoryCountDraft;
using DinaryPOS.Application.Features.InventoryCounts.DeleteInventoryCountDraft;
using DinaryPOS.Application.Features.InventoryCounts.GetInventoryCountCatalog;
using DinaryPOS.Application.Features.InventoryCounts.GetInventoryCountDetail;
using DinaryPOS.Application.Features.InventoryCounts.GetInventoryCounts;
using DinaryPOS.Application.Features.InventoryCounts.SaveInventoryCount;
using DinaryPOS.Application.Features.Purchases.DeletePurchaseDraft;
using DinaryPOS.Application.Features.Purchases.GetPurchaseCatalog;
using DinaryPOS.Application.Features.Purchases.GetPurchaseDetail;
using DinaryPOS.Application.Features.Purchases.GetPurchases;
using DinaryPOS.Application.Features.Purchases.SavePurchase;
using DinaryPOS.Application.Features.Quotations.DeleteQuotation;
using DinaryPOS.Application.Features.Quotations.GetQuotationDetail;
using DinaryPOS.Application.Features.Quotations.GetQuotationForPos;
using DinaryPOS.Application.Features.Quotations.GetQuotations;
using DinaryPOS.Application.Features.Quotations.SaveQuotation;
using DinaryPOS.Application.Features.Reports.CancelSale;
using DinaryPOS.Application.Features.Reports.GetMonthlyExpenseDetails;
using DinaryPOS.Application.Features.Reports.GetMonthlyProfit;
using DinaryPOS.Application.Features.Reports.GetMonthlyShrinkageDetails;
using DinaryPOS.Application.Features.Reports.GetProfitByProduct;
using DinaryPOS.Application.Features.Reports.GetSaleDetail;
using DinaryPOS.Application.Features.Reports.GetSalesReport;
using DinaryPOS.Application.Features.Reports.GetShrinkageReport;
using DinaryPOS.Application.Features.Reports.ReturnSaleItem;
using DinaryPOS.Application.Features.Printing;
using DinaryPOS.Application.Features.Sales.CompleteSale;
using DinaryPOS.Application.Features.Sales.GetPosCatalog;
using DinaryPOS.Application.Features.Sales.PosCustomers;
using DinaryPOS.Application.Features.SalesGroups.DeleteSalesGroup;
using DinaryPOS.Application.Features.SalesGroups.GetSalesGroups;
using DinaryPOS.Application.Features.SalesGroups.SaveSalesGroup;
using DinaryPOS.Application.Features.Settings.GetBusinessProfile;
using DinaryPOS.Application.Features.Settings.SaveBusinessProfile;
using DinaryPOS.Application.Features.Shrinkages.CompleteShrinkageDraft;
using DinaryPOS.Application.Features.Shrinkages.DeleteShrinkageDraft;
using DinaryPOS.Application.Features.Shrinkages.GetShrinkageCatalog;
using DinaryPOS.Application.Features.Shrinkages.GetShrinkageDetail;
using DinaryPOS.Application.Features.Shrinkages.GetShrinkages;
using DinaryPOS.Application.Features.Shrinkages.SaveShrinkage;
using DinaryPOS.Application.Features.Suppliers.DeleteSupplier;
using DinaryPOS.Application.Features.Suppliers.GetSuppliers;
using DinaryPOS.Application.Features.Suppliers.SaveSupplier;
using DinaryPOS.Application.Features.Users;
using Microsoft.Extensions.DependencyInjection;

namespace DinaryPOS.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        // Users & Authentication
        services.AddSingleton<ICurrentUserService, CurrentUserService>();
        services.AddTransient<GetAuthStatusHandler>();
        services.AddTransient<SetupInitialAdminHandler>();
        services.AddTransient<LoginHandler>();
        services.AddTransient<LogoutHandler>();
        services.AddTransient<GetUsersHandler>();
        services.AddTransient<SaveUserHandler>();
        services.AddTransient<ToggleUserActiveHandler>();

        // Inventory
        services.AddTransient<GetProductsHandler>();
        services.AddTransient<GetProductByIdHandler>();
        services.AddTransient<GetInventoryLookupsHandler>();
        services.AddTransient<SaveProductHandler>();
        services.AddTransient<SetProductActiveHandler>();
        services.AddTransient<QuickCreateLookupHandler>();
        services.AddTransient<ImportProductsHandler>();
        services.AddTransient<ExportProductsHandler>();
        services.AddTransient<BulkUpdateProductsHandler>();

        // Inventory Counts (Stocktake)
        services.AddTransient<GetInventoryCountCatalogHandler>();
        services.AddTransient<GetInventoryCountsHandler>();
        services.AddTransient<GetInventoryCountDetailHandler>();
        services.AddTransient<SaveInventoryCountHandler>();
        services.AddTransient<CompleteInventoryCountDraftHandler>();
        services.AddTransient<DeleteInventoryCountDraftHandler>();

        // Shrinkages
        services.AddTransient<GetShrinkageCatalogHandler>();
        services.AddTransient<GetShrinkagesHandler>();
        services.AddTransient<GetShrinkageDetailHandler>();
        services.AddTransient<SaveShrinkageHandler>();
        services.AddTransient<CompleteShrinkageDraftHandler>();
        services.AddTransient<DeleteShrinkageDraftHandler>();

        // Categories
        services.AddTransient<GetCategoriesHandler>();
        services.AddTransient<SaveCategoryHandler>();
        services.AddTransient<DeleteCategoryHandler>();

        // Suppliers
        services.AddTransient<GetSuppliersHandler>();
        services.AddTransient<SaveSupplierHandler>();
        services.AddTransient<DeleteSupplierHandler>();

        // Customers
        services.AddTransient<GetCustomersHandler>();
        services.AddTransient<SaveCustomerHandler>();
        services.AddTransient<DeleteCustomerHandler>();

        // Sales Groups
        services.AddTransient<GetSalesGroupsHandler>();
        services.AddTransient<SaveSalesGroupHandler>();
        services.AddTransient<DeleteSalesGroupHandler>();

        // Sales (POS)
        services.AddTransient<GetPosCatalogHandler>();
        services.AddTransient<CompleteSaleHandler>();
        services.AddTransient<PosCustomersHandler>();

        // Quotations
        services.AddTransient<SaveQuotationHandler>();
        services.AddTransient<GetQuotationsHandler>();
        services.AddTransient<GetQuotationDetailHandler>();
        services.AddTransient<GetQuotationForPosHandler>();
        services.AddTransient<DeleteQuotationHandler>();

        // Cash Register
        services.AddTransient<GetActiveCashRegisterHandler>();
        services.AddTransient<OpenCashRegisterHandler>();
        services.AddTransient<DepositCashHandler>();
        services.AddTransient<WithdrawCashHandler>();
        services.AddTransient<CloseCashRegisterHandler>();
        services.AddTransient<GetCashRegisterCutsHandler>();
        services.AddTransient<GetCashRegisterCutDetailHandler>();
        services.AddTransient<GetUnpaidPurchasesForCashHandler>();

        // Reports
        services.AddTransient<GetSalesReportHandler>();
        services.AddTransient<GetSaleDetailHandler>();
        services.AddTransient<GetMonthlyProfitHandler>();
        services.AddTransient<GetMonthlyExpenseDetailsHandler>();
        services.AddTransient<GetMonthlyShrinkageDetailsHandler>();
        services.AddTransient<GetProfitByProductHandler>();
        services.AddTransient<GetShrinkageReportHandler>();
        services.AddTransient<CancelSaleHandler>();
        services.AddTransient<ReturnSaleItemHandler>();

        // Purchases
        services.AddTransient<GetPurchaseCatalogHandler>();
        services.AddTransient<GetPurchasesHandler>();
        services.AddTransient<GetPurchaseDetailHandler>();
        services.AddTransient<SavePurchaseHandler>();
        services.AddTransient<DeletePurchaseDraftHandler>();

        // Expenses
        services.AddTransient<GetExpenseCategoriesHandler>();
        services.AddTransient<SaveExpenseCategoryHandler>();
        services.AddTransient<DeleteExpenseCategoryHandler>();
        services.AddTransient<GetExpensesHandler>();
        services.AddTransient<SaveExpenseHandler>();
        services.AddTransient<DeleteExpenseHandler>();

        // Dashboard
        services.AddTransient<GetDashboardSummaryHandler>();

        // Business Intelligence
        services.AddTransient<GetSmartRestockHandler>();
        services.AddTransient<GetAbcAnalysisHandler>();
        services.AddTransient<GetDeadStockHandler>();
        services.AddTransient<GetSalesPatternsHandler>();

        // Settings & Printing
        services.AddTransient<GetBusinessProfileHandler>();
        services.AddTransient<SaveBusinessProfileHandler>();
        services.AddTransient<BuildReceiptDocumentsHandler>();

        return services;
    }
}
