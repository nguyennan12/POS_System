using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using POS.WinUI.Core.ApiClients;
using POS.WinUI.Core.Services;
using POS.WinUI.ViewModels.Auth;
using POS.WinUI.ViewModels.AiAssistant;
using POS.WinUI.ViewModels.Cashier;
using POS.WinUI.ViewModels.CustomerFacing;
using POS.WinUI.ViewModels.Customers;
using POS.WinUI.ViewModels.Dashboard;
using POS.WinUI.ViewModels.Employees;
using POS.WinUI.ViewModels.Inventory;
using POS.WinUI.ViewModels.Orders;
using POS.WinUI.ViewModels.Products;
using POS.WinUI.ViewModels.Promotions;
using POS.WinUI.ViewModels.Reports;
using POS.WinUI.ViewModels.Settings;
using POS.WinUI.ViewModels.Shell;
using POS.WinUI.ViewModels.SmartStore;
using POS.WinUI.Views.Auth;
using POS.WinUI.Views.Cashier;
using POS.WinUI.Views.CustomerFacing;
using POS.WinUI.Views.Customers;
using POS.WinUI.Views.Dashboard;
using POS.WinUI.Views.Employees;
using POS.WinUI.Views.Inventory;
using POS.WinUI.Views.Orders;
using POS.WinUI.Views.Products;
using POS.WinUI.Views.Promotions;
using POS.WinUI.Views.Reports;
using POS.WinUI.Views.Settings;
using POS.WinUI.Views.Shell;
using POS.WinUI.Views.SmartStore;

namespace POS.WinUI.Core.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddWinUIServices(this IServiceCollection services)
    {
        // ── Core Services ─────────────────────────────────────────
        services.AddSingleton<LocalDeviceSettingsService>();
        services.AddSingleton<AiChatHistoryStore>();
        services.AddSingleton<SessionService>();
        services.AddSingleton<NetworkStatusService>();
        services.AddSingleton<INavigationService, NavigationService>();
        services.AddSingleton<ICfdDisplayService, CfdDisplayService>();
        services.AddSingleton<ICfdSyncService, LocalMessengerCfdSyncService>();
        services.AddSingleton<IQueryCacheService, QueryCacheService>();
        services.AddSingleton<IConfirmDialogService, ConfirmDialogService>();
        services.AddSingleton<IInvoiceOutputService, InvoiceOutputService>();
        services.AddTransient<IPaidSaleReceiptService, PaidSaleReceiptService>();
        services.AddSingleton(_ => LocalizationService.Instance);

        // ── ApiClients & Handlers ──────────────────────────────────
        services.AddTransient<OperationsApiClient>();
        services.AddSingleton<POS.WinUI.ViewModels.Operations.SectionNavigationFactory>();
        services.AddSingleton<POS.WinUI.ViewModels.Operations.AccountNavigationViewModel>();
        services.AddTransient<POS.WinUI.ViewModels.Operations.SuppliersWorkspaceViewModel>();
        services.AddTransient<POS.WinUI.ViewModels.Operations.RolesWorkspaceViewModel>();
        services.AddTransient<POS.WinUI.ViewModels.Operations.OrganizationWorkspaceViewModel>();
        services.AddTransient<POS.WinUI.ViewModels.Operations.EmployeeHistoryWorkspaceViewModel>();
        services.AddTransient<POS.WinUI.ViewModels.Operations.SkuPoliciesWorkspaceViewModel>();
        services.AddTransient<POS.WinUI.ViewModels.Operations.StockHistoryWorkspaceViewModel>();
        services.AddTransient<POS.WinUI.ViewModels.Operations.SePayWorkspaceViewModel>();
        services.AddTransient<POS.WinUI.ViewModels.Operations.TranslationWorkspaceViewModel>();
        services.AddTransient<POS.WinUI.ViewModels.Operations.AccountWorkspaceViewModel>();
        services.AddTransient<POS.WinUI.ViewModels.Operations.VouchersWorkspaceViewModel>();
        services.AddTransient<POS.WinUI.ViewModels.Operations.OrderManagementWorkspaceViewModel>();
        services.AddTransient<POS.WinUI.ViewModels.Operations.AdvancedReportsWorkspaceViewModel>();
        services.AddTransient<NetworkStatusHandler>();
        services.AddTransient<StoreApiClient>();
        services.AddTransient<RegisterApiClient>();
        services.AddTransient<AuthApiClient>();
        services.AddTransient<ShiftApiClient>();
        services.AddTransient<CategoryApiClient>();
        services.AddTransient<InventoryApiClient>();
        services.AddTransient<CustomerApiClient>();
        services.AddTransient<VoucherApiClient>();
        services.AddTransient<PromotionApiClient>();
        services.AddTransient<OrderApiClient>();
        services.AddTransient<AiOrderProposalApiClient>();
        services.AddTransient<InvoiceApiClient>();
        services.AddTransient<ProductApiClient>();
        services.AddTransient<ConfigApiClient>();
        services.AddTransient<ReportApiClient>();
        services.AddTransient<EmployeeApiClient>();
        // AI turns can execute and audit several POS tools before a provider error.
        // Use a client without automatic retries so a send is never replayed.
        services.AddHttpClient<AiAssistantApiClient>((provider, client) =>
        {
            var configuration = provider.GetRequiredService<IConfiguration>();
            client.BaseAddress = new Uri(configuration["ApiSettings:BaseUrl"] ?? "http://localhost:5000/");
            client.Timeout = TimeSpan.FromSeconds(130);
            client.DefaultRequestHeaders.TryAddWithoutValidation("X-Device-Id", Environment.MachineName);
        }).AddHttpMessageHandler<NetworkStatusHandler>();
        services.AddTransient<StoreLayoutApiClient>();
        services.AddTransient<ProductPlacementApiClient>();
        services.AddTransient<CashierScannerApiClient>();

        // ── ViewModels ────────────────────────────────────────────
        services.AddSingleton<MainWindowViewModel>();
        services.AddTransient<ManagementMainViewModel>();
        services.AddTransient<LoginViewModel>();
        services.AddTransient<PosCashierMainViewModel>();
        services.AddSingleton<CfdStandbyViewModel>();
        services.AddSingleton<CfdLiveCartViewModel>();

        // ── 9 Feature ViewModels ──────────────────────────────────
        services.AddTransient<DashboardViewModel>();
        AddSectionPage<OrdersViewModel>(services);
        AddSectionPage<ProductsViewModel>(services);
        AddSectionPage<InventoryViewModel>(services);
        services.AddTransient<CustomersViewModel>();
        AddSectionPage<PromotionsViewModel>(services);
        AddSectionPage<EmployeesViewModel>(services);
        AddSectionPage<ReportsViewModel>(services);
        AddSectionPage<SettingsViewModel>(services);
        services.AddSingleton<AiAssistantViewModel>();
        services.AddTransient<StoreLayoutViewModel>();
        services.AddTransient<StoreMapViewModel>();
        services.AddTransient<LayoutEditorViewModel>();
        services.AddTransient<ProductPlacementViewModel>();
        services.AddTransient<PickingRouteViewModel>();

        // ── Views ─────────────────────────────────────────────────
        services.AddSingleton<MainWindow>();
        services.AddTransient<ManagementMainView>();
        services.AddTransient<LoginView>();
        services.AddTransient<PosCashierMainView>();
        services.AddSingleton<CfdStandbyView>();
        services.AddSingleton<CfdLiveCartView>();
        services.AddTransient<DashboardView>();
        services.AddTransient<frmDashboard>();
        services.AddTransient<OrdersView>();
        services.AddTransient<frmInvoiceView>();
        services.AddTransient<ProductsView>();
        services.AddTransient<frmProductList>();
        services.AddTransient<frmProductEdit>();
        services.AddTransient<InventoryView>();
        services.AddTransient<frmStockIn>();
        services.AddTransient<frmStockTake>();
        services.AddTransient<frmStockAlert>();
        services.AddTransient<CustomersView>();
        services.AddTransient<PromotionsView>();
        services.AddTransient<EmployeesView>();
        services.AddTransient<frmEmployeeList>();
        services.AddTransient<frmEmployeeEdit>();
        services.AddTransient<ReportsView>();
        services.AddTransient<frmReport>();
        services.AddTransient<SettingsView>();
        services.AddTransient<StoreLayoutView>();
        services.AddTransient<StoreMapControl>();
        services.AddTransient<LayoutEditorControl>();
        services.AddTransient<ProductPlacementModal>();
        services.AddTransient<PickingRouteControl>();

        return services;
    }
    private static void AddSectionPage<T>(IServiceCollection services) where T : POS.WinUI.ViewModels.Common.ManagementTabViewModelBase
    {
        services.AddTransient<T>(provider =>
        {
            var page = ActivatorUtilities.CreateInstance<T>(provider);
            page.ConfigureSections(provider.GetRequiredService<POS.WinUI.ViewModels.Operations.SectionNavigationFactory>());
            return page;
        });
    }

}
