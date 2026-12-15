using POS.WinUI.Core.Services;
using POS.WinUI.ViewModels.Common;
using POS.WinUI.ViewModels.Employees;
using POS.WinUI.ViewModels.Inventory;
using POS.WinUI.ViewModels.Orders;
using POS.WinUI.ViewModels.Products;
using POS.WinUI.ViewModels.Promotions;
using POS.WinUI.ViewModels.Reports;
using POS.WinUI.ViewModels.Settings;
using Wpf.Ui.Controls;

namespace POS.WinUI.ViewModels.Operations;

public sealed class SectionNavigationFactory(IServiceProvider services, SessionService session)
{
    public SectionNavigationViewModel Create(ManagementTabViewModelBase page)
    {
        var navigation = new SectionNavigationViewModel(services, session);
        Func<Task> Do(Action action) => () => { action(); return Task.CompletedTask; };
        void Native(string id, string title, SymbolRegular icon, Action action) => navigation.AddNative(id, () => title, icon, Do(action));
        void Add<T>(string id, string title, SymbolRegular icon, bool allowed) where T : ApiWorkspaceViewModel
        { if (allowed) navigation.AddWorkspace<T>(id, () => title, icon); }
        bool Can(string permission) => session.HasPermission(permission);
        switch (page)
        {
            case InventoryViewModel vm:
                Native("Stock", "Tồn kho", SymbolRegular.Box24, () => vm.IsStockTab = true);
                Native("StockIn", "Nhập kho", SymbolRegular.ArrowDownload24, () => vm.IsStockInTab = true);
                Native("StockTake", "Kiểm kê", SymbolRegular.ClipboardTask24, () => vm.IsStockTakeTab = true);
                Add<SuppliersWorkspaceViewModel>("Suppliers", "Nhà cung cấp", SymbolRegular.People24, Can("suppliers:read"));
                Add<StockHistoryWorkspaceViewModel>("StockHistory", "Lô & Lịch sử", SymbolRegular.History24, Can("inventory:read"));
                navigation.BindNativeState(vm, () => vm.SelectedTabIndex switch { 1 => "StockIn", 2 => "StockTake", _ => "Stock" }, nameof(vm.SelectedTabIndex));
                break;
            case ProductsViewModel vm:
                navigation.AddNative("Products", () => "Danh sách hàng hóa", SymbolRegular.Box24, Do(() => vm.IsProductViewMode = true));
                navigation.AddNative("Categories", () => "Quản lý danh mục", SymbolRegular.Tag24, Do(() => vm.IsCategoryViewMode = true));
                navigation.BindNativeState(vm, () => vm.IsCategoryViewMode ? "Categories" : "Products", nameof(vm.SelectedViewMode));
                break;
            case EmployeesViewModel:
                Native("Employees", "Hồ sơ nhân viên", SymbolRegular.People24, () => { });
                Add<RolesWorkspaceViewModel>("Roles", "Vai trò & Quyền", SymbolRegular.People24, Can("roles:manage"));
                Add<EmployeeHistoryWorkspaceViewModel>("LoginHistory", "Lịch sử đăng nhập", SymbolRegular.History24, Can("employees:login_history"));
                break;
            case OrdersViewModel:
                Native("Invoices", "Hóa đơn & In lại", SymbolRegular.Receipt24, () => { });
                Add<OrderManagementWorkspaceViewModel>("OrderManagement", "Đơn hàng", SymbolRegular.Receipt24, Can("orders:read"));
                break;
            case PromotionsViewModel vm:
                navigation.AddNative("Promotions", () => vm.Loc["promotions.tab_promos"], SymbolRegular.TicketDiagonal24, Do(() => vm.IsPromotionsTab = true));
                if (Can("vouchers:read")) navigation.AddWorkspace<VouchersWorkspaceViewModel>("VoucherManagement", () => vm.Loc["promotions.tab_vouchers"], SymbolRegular.Tag24,
                    onSelect: Do(() => vm.IsVouchersTab = true));
                break;
            case ReportsViewModel vm:
                if (Can("reports:revenue_view")) Native("Revenue", "Doanh thu", SymbolRegular.Money24, () => vm.IsRevenueTab = true);
                if (Can("reports:inventory_view")) Native("Inventory", "Tồn kho", SymbolRegular.Box24, () => vm.IsInventoryTab = true);
                if (navigation.SelectedId == "Inventory") vm.IsInventoryTab = true;
                void Report(string id, string title, string type, bool allowed)
                {
                    if (allowed) navigation.AddWorkspace<AdvancedReportsWorkspaceViewModel>(id, () => title, SymbolRegular.DataPie24, "ReportDetails", model =>
                    { var report = (AdvancedReportsWorkspaceViewModel)model; report.ShowTypeSelector = false; report.ReportType = type; });
                }
                Report("TopSelling", "Bán chạy", "top-selling", Can("reports:revenue_view"));
                Report("SlowMoving", "Bán chậm", "slow-moving", Can("reports:inventory_view"));
                Report("ShiftReport", "Báo cáo ca", "shift", Can("shifts:read") && Can("reports:revenue_view") && Can("orders:read"));
                navigation.BindNativeState(vm, () => vm.IsInventoryTab ? "Inventory" : "Revenue", nameof(vm.SelectedReportType));
                break;
            case SettingsViewModel vm:
                navigation.AddNative("Store", () => "Cửa hàng", SymbolRegular.BuildingShop24, Do(() => vm.SelectStoreTabCommand.Execute(null)));
                navigation.AddNative("Devices", () => "Thiết bị & In", SymbolRegular.Print24, () => vm.SelectDevicesTabCommand.ExecuteAsync(null));
                Add<OrganizationWorkspaceViewModel>("Organization", "Chi nhánh & Quầy", SymbolRegular.BuildingShop24, Can("stores:read"));
                Add<AccountWorkspaceViewModel>("Account", "Tài khoản", SymbolRegular.Person24, true);
                navigation.BindNativeState(vm, () => vm.IsDevicesTab ? "Devices" : "Store", nameof(vm.IsStoreTab), nameof(vm.IsPrinterTab), nameof(vm.IsScannerTab));
                break;
        }
        return navigation;
    }
}
