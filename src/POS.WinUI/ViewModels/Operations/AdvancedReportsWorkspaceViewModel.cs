using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Net.Http;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using POS.Contracts.V1.Categories;
using POS.Contracts.V1.Employees;
using POS.Contracts.V1.Orders;
using POS.Contracts.V1.Reports;
using POS.Contracts.V1.Shifts;
using POS.WinUI.Core.ApiClients;
using POS.WinUI.Core.Services;

namespace POS.WinUI.ViewModels.Operations;

public sealed record ShiftChoice(Guid Id, string Name);
public sealed record TopSellingBarItem(int Rank, string SkuCode, string ProductName, decimal QuantitySold, decimal TotalRevenue, double BarWidth)
{
    public string RevenueFormatted => $"{TotalRevenue:N0} đ";
    public string DetailLabel => $"{SkuCode} • SL: {QuantitySold:N0}";
}
public sealed record SlowMovingBarItem(int Rank, string SkuCode, string ProductName, decimal QtyOnHand, int DaysWithoutSale, double BarWidth)
{
    public string DaysLabel => $"{DaysWithoutSale} ngày chưa bán";
    public string StockLabel => $"{SkuCode} • Tồn: {QtyOnHand:0.##}";
}
public sealed partial class AdvancedReportsWorkspaceViewModel(ReportApiClient reports, CategoryApiClient categories,
    EmployeeApiClient employees, OrderApiClient orders, ShiftApiClient shifts, SessionService session) : ApiWorkspaceViewModel(session)
{
    public override string TabId => "AdvancedReports";
    public override string Title => "Báo cáo chi tiết";
    public override string Subtitle => "Doanh thu theo nhân viên, tồn theo danh mục, bán chạy, bán chậm và báo cáo ca";
    public ObservableCollection<Choice> ReportTypes { get; } = [];
    public ObservableCollection<EmployeeResponse> Employees { get; } = [];
    public ObservableCollection<CategoryResponse> Categories { get; } = [];
    public ObservableCollection<ShiftChoice> Shifts { get; } = [];
    public ObservableCollection<RevenueByPeriodItem> Revenue { get; } = [];
    public ObservableCollection<InventoryReportItem> Inventory { get; } = [];
    public ObservableCollection<TopSellingProductItem> TopSelling { get; } = [];
    public ObservableCollection<SlowMovingItemResponse> SlowMoving { get; } = [];
    public ObservableCollection<OrderSummaryResponse> ShiftOrders { get; } = [];
    public ObservableCollection<TopSellingBarItem> TopSellingBars { get; } = [];
    public ObservableCollection<SlowMovingBarItem> SlowMovingBars { get; } = [];
    [ObservableProperty] private string _reportType = "";
    [ObservableProperty] private bool _showTypeSelector = true;
    [ObservableProperty] private DateTime? _from = DateTime.Today.AddDays(-30);
    [ObservableProperty] private DateTime? _to = DateTime.Today;
    [ObservableProperty] private EmployeeResponse? _employee;
    [ObservableProperty] private CategoryResponse? _category;
    [ObservableProperty] private ShiftChoice? _shift;
    [ObservableProperty] private ShiftSummaryResponse? _shiftSummary;
    [ObservableProperty] private string _limit = "10";
    [ObservableProperty] private string _days = "30";
    [ObservableProperty] private string _summary = "Chọn loại báo cáo và bấm Xem báo cáo.";
    [ObservableProperty] private string _topSellingTotalQty = "0";
    [ObservableProperty] private string _topSellingTotalRevenue = "0 đ";
    [ObservableProperty] private string _topSellingLeader = "—";
    [ObservableProperty] private string _slowMovingTotalStock = "0";
    [ObservableProperty] private string _slowMovingMaxDays = "0 ngày";
    [ObservableProperty] private double _shiftCashSharePercent;
    [ObservableProperty] private double _shiftCardSharePercent;
    [ObservableProperty] private double _shiftQrSharePercent;
    private int _shiftPage = 1;
    public bool IsRevenue => ReportType == "revenue";
    public bool IsInventory => ReportType == "inventory";
    public bool IsTopSelling => ReportType == "top-selling";
    public bool IsSlowMoving => ReportType == "slow-moving";
    public bool IsShift => ReportType == "shift";
    public bool UsesDateRange => IsRevenue || IsTopSelling || IsShift;
    partial void OnFromChanged(DateTime? value) { ResetShifts(); ClearResults(); }
    partial void OnToChanged(DateTime? value) { ResetShifts(); ClearResults(); }
    partial void OnEmployeeChanged(EmployeeResponse? value) => ClearResults();
    partial void OnCategoryChanged(CategoryResponse? value) => ClearResults();
    partial void OnShiftChanged(ShiftChoice? value)
    {
        ClearResults();
        if (!IsLoading && value != null && IsShift)
            _ = RunAsync(LoadReportAsync);
    }
    partial void OnLimitChanged(string value) => ClearResults();
    partial void OnDaysChanged(string value) => ClearResults();
    partial void OnReportTypeChanged(string value)
    {
        ClearResults();
        foreach (var name in new[] { nameof(IsRevenue), nameof(IsInventory), nameof(IsTopSelling), nameof(IsSlowMoving), nameof(IsShift), nameof(UsesDateRange) }) OnPropertyChanged(name);
        if (!IsLoading && !string.IsNullOrWhiteSpace(value) && ReportTypes.Any(t => t.Code == value))
        {
            if (value == "shift")
                _ = FindShiftsAsync();
            else
                _ = RunAsync(LoadReportAsync);
        }
    }
    public override Task InitializeAsync() => RunAsync(async ct =>
    {
        var types = new List<Choice>();
        if (HasPermission("reports:revenue_view")) { types.Add(new("revenue", "Doanh thu")); types.Add(new("top-selling", "Bán chạy")); }
        if (HasPermission("reports:inventory_view")) { types.Add(new("inventory", "Tồn kho")); types.Add(new("slow-moving", "Bán chậm")); }
        if (HasPermission("shifts:read") && HasPermission("reports:revenue_view") && HasPermission("orders:read")) types.Add(new("shift", "Báo cáo ca"));
        Require(types.Count > 0, "Bạn chưa được cấp quyền xem báo cáo.");
        var people = new List<EmployeeResponse>();
        if (HasPermission("employees:read"))
        {
            for (var page = 1; ; page++)
            {
                var result = await employees.GetAllAsync(new(StoreId: StoreId, PageNumber: page, PageSize: 100), ct);
                people.AddRange(result.Items); if (page * 100 >= result.TotalCount) break;
            }
        }
        var categoryItems = new List<CategoryResponse>();
        if (HasPermission("categories:read") && HasPermission("reports:inventory_view"))
        {
            var categoryResult = await categories.GetCategoriesTreeAsync(StoreId, ct);
            Require(categoryResult is { Success: true, Data: not null }, "Không tải được danh mục lọc báo cáo.");
            categoryItems.AddRange(categoryResult!.Data!);
        }
        ct.ThrowIfCancellationRequested(); Replace(ReportTypes, types); Replace(Employees, people); Categories.Clear();
        void AddCategories(IEnumerable<CategoryResponse> items) { foreach (var item in items) { Categories.Add(item); if (item.SubCategories != null) AddCategories(item.SubCategories); } }
        AddCategories(categoryItems); Employee = null; Category = null; Shifts.Clear(); Shift = null;
        var initialType = !string.IsNullOrWhiteSpace(ReportType) && types.Any(t => t.Code == ReportType)
            ? ReportType
            : types[0].Code;
        ReportType = initialType;
        if (initialType == "shift")
            await FindShiftsCoreAsync(ct);
        else
            await LoadReportAsync(ct);
    });
    private (DateTimeOffset From, DateTimeOffset To, int Days, int Limit) Filters()
    {
        if (UsesDateRange) Require(From.HasValue && To.HasValue && From.Value.Date <= To.Value.Date, "Chọn khoảng ngày hợp lệ.");
        var days = 30; var limit = 10;
        if (IsSlowMoving) Require(int.TryParse(Days, out days) && days > 0, "Số ngày bán chậm phải lớn hơn 0.");
        if (IsTopSelling) Require(int.TryParse(Limit, out limit) && limit > 0 && limit <= 100, "Số sản phẩm bán chạy phải từ 1 đến 100.");
        return (new DateTimeOffset((From ?? DateTime.Today).Date), new DateTimeOffset((To ?? DateTime.Today).Date.AddDays(1).AddTicks(-1)), days, limit);
    }
    private void RequireReportPermission()
    {
        Require(ReportTypes.Any(t => t.Code == ReportType), "Chọn loại báo cáo được cấp quyền.");
        Require(HasPermission(IsInventory || IsSlowMoving ? "reports:inventory_view" : "reports:revenue_view"), "Bạn không có quyền xem loại báo cáo này.");
    }
    private async Task LoadReportAsync(CancellationToken ct)
    {
        RequireReportPermission(); var f = Filters(); ClearResults();
        if (IsRevenue)
        {
            var result = await reports.GetRevenueReportAsync(new(f.From, f.To, StoreId, Employee?.Id), ct);
            Require(result is { Success: true, Data: not null }, "Không tải được doanh thu."); ct.ThrowIfCancellationRequested(); Replace(Revenue, result!.Data!.Periods);
            Summary = $"{result.Data.TotalOrders} đơn — Doanh thu thuần: {result.Data.NetRevenue:N0} đ";
        }
        else if (IsInventory)
        {
            var result = await reports.GetInventoryReportAsync(new(StoreId, Category?.Id), ct);
            Require(result is { Success: true, Data: not null }, "Không tải được tồn kho."); ct.ThrowIfCancellationRequested(); Replace(Inventory, result!.Data!.Items);
            Summary = $"{result.Data.TotalSkus} SKU — Giá trị tồn: {result.Data.TotalStockValue:N0} đ";
        }
        else if (IsTopSelling)
        {
            var result = await reports.TopSellingAsync(f.From, f.To, f.Limit, StoreId, ct);
            Require(result is { Success: true, Data: not null }, "Không tải được báo cáo bán chạy."); ct.ThrowIfCancellationRequested(); Replace(TopSelling, result!.Data!); Summary = $"{TopSelling.Count} sản phẩm bán chạy trong kỳ";
            RebuildTopSellingAnalytics();
        }
        else if (IsSlowMoving)
        {
            var result = await reports.SlowMovingAsync(f.Days, StoreId, ct);
            Require(result is { Success: true, Data: not null }, "Không tải được báo cáo bán chậm."); ct.ThrowIfCancellationRequested(); Replace(SlowMoving, result!.Data!); Summary = $"{SlowMoving.Count} sản phẩm không bán trong {f.Days} ngày";
            RebuildSlowMovingAnalytics();
        }
        else
        {
            Require(Shift != null, "Tải và chọn ca để xem báo cáo.");
            var result = await reports.ShiftReportAsync(Shift!.Id, ct);
            Require(result is { Success: true, Data: not null }, "Không tải được báo cáo ca."); ct.ThrowIfCancellationRequested(); ShiftSummary = result!.Data!.Shift; Replace(ShiftOrders, result.Data.Orders);
            Summary = $"{ShiftSummary.RegisterName} — {ShiftSummary.EmployeeName} — Tiền mặt kỳ vọng: {ShiftSummary.ExpectedCash:N0} đ";
            RebuildShiftPaymentMix();
        }
    }
    [RelayCommand] private Task ViewAsync() => RunAsync(LoadReportAsync);
    [RelayCommand] private Task FindShiftsAsync() => RunAsync(FindShiftsCoreAsync, "shifts:read");

    private async Task FindShiftsCoreAsync(CancellationToken ct)
    {
        Require(StoreId.HasValue, "Chọn cửa hàng.");
        var f = Filters();
        var result = await orders.GetOrdersAsync(new(StoreId: StoreId, From: f.From, To: f.To, PageNumber: _shiftPage, PageSize: 100), ct);
        Require(result is { Success: true, Data: not null }, "Không tra được ca từ danh sách đơn.");

        var choices = new List<ShiftChoice>();
        foreach (var id in result!.Data!.Items.Select(o => o.ShiftId).Distinct().Where(id => id != Guid.Empty && Shifts.All(s => s.Id != id)))
        {
            try
            {
                var detail = await shifts.GetShiftByIdAsync(id, ct);
                if (detail is { Success: true, Data: not null })
                    choices.Add(new(id, $"{detail.Data.OpenedAt.LocalDateTime:dd/MM/yyyy HH:mm} — {detail.Data.RegisterName} — {detail.Data.EmployeeName}"));
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException)
            {
                // Skip shifts that no longer exist or belong outside query scope.
            }
        }

        try
        {
            var current = await shifts.GetCurrentShiftAsync(StoreId!.Value, ct: ct);
            if (current is { Success: true, Data: not null } && Shifts.All(s => s.Id != current.Data.ShiftId) && choices.All(s => s.Id != current.Data.ShiftId))
                choices.Insert(0, new(current.Data.ShiftId, $"Ca đang mở — {current.Data.RegisterName} — {current.Data.EmployeeName}"));
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException)
        {
            // No open shift on the store right now (404 / Shift.NotFound) is normal when viewing historical closed shifts.
        }

        ct.ThrowIfCancellationRequested();
        foreach (var choice in choices) Shifts.Add(choice);
        if (_shiftPage * 100 < result.Data.TotalCount) _shiftPage++;

        if (Shift == null && Shifts.Count > 0)
        {
            Shift = Shifts[0];
            await LoadReportAsync(ct);
            return;
        }

        ShowInfo(Shifts.Count == 0
            ? "Không có ca làm việc nào trong khoảng ngày đã chọn."
            : "Đã tải danh sách ca trong kỳ. Chọn ca để xem chi tiết hoặc bấm tải thêm.");
    }
    [RelayCommand] private void ClearEmployee() => Employee = null;
    [RelayCommand] private void ClearCategory() => Category = null;
    [RelayCommand] private void ResetShifts() { Shifts.Clear(); Shift = null; _shiftPage = 1; }
    [RelayCommand] private Task ExportAsync() => RunAsync(async ct =>
    {
        RequireReportPermission(); var f = Filters();
        if (IsShift) Require(Shift != null, "Chọn ca để xuất báo cáo.");
        var parameters = new Dictionary<string, string> { ["from"] = f.From.ToString("O"), ["to"] = f.To.ToString("O"), ["days"] = f.Days.ToString(CultureInfo.InvariantCulture), ["limit"] = f.Limit.ToString(CultureInfo.InvariantCulture) };
        if (StoreId.HasValue) parameters["storeId"] = StoreId.Value.ToString();
        if (IsRevenue && Employee != null) parameters["employeeId"] = Employee.Id.ToString();
        if (IsInventory && Category != null) parameters["categoryId"] = Category.Id.ToString();
        if (IsShift && Shift != null) parameters["shiftId"] = Shift.Id.ToString();
        var dialog = new SaveFileDialog { Filter = "Excel (*.xlsx)|*.xlsx", FileName = $"BaoCao_{ReportType}_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx", AddExtension = true, DefaultExt = ".xlsx" };
        if (dialog.ShowDialog() != true) return;
        var job = await reports.ExportReportAsync(new(ReportType, "xlsx", parameters), ct);
        Require(job is { Success: true, Data: not null }, "Không tạo được yêu cầu xuất báo cáo.");
        for (var attempt = 0; attempt < 60; attempt++)
        {
            var status = await reports.GetExportJobStatusAsync(job!.Data!.JobId, ct);
            Require(status is { Success: true, Data: not null }, "Không đọc được trạng thái xuất báo cáo.");
            if (string.Equals(status!.Data!.Status, "Failed", StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException(status.Data.ErrorMessage ?? "Xuất báo cáo thất bại.");
            if (string.Equals(status.Data.Status, "Completed", StringComparison.OrdinalIgnoreCase))
            {
                var bytes = await reports.DownloadExportReportAsync(job.Data.JobId, ct); Require(bytes.Length > 0, "Máy chủ trả file rỗng.");
                ct.ThrowIfCancellationRequested(); await File.WriteAllBytesAsync(dialog.FileName, bytes, ct); ShowSuccess("Đã lưu báo cáo: " + dialog.FileName); return;
            }
            await Task.Delay(1000, ct);
        }
        throw new InvalidOperationException($"Báo cáo vẫn đang xử lý. Mã yêu cầu: {job!.Data!.JobId}. Chưa lưu file.");
    }, "reports:export");
    private void ClearResults()
    {
        Revenue.Clear(); Inventory.Clear(); TopSelling.Clear(); SlowMoving.Clear(); ShiftOrders.Clear();
        TopSellingBars.Clear(); SlowMovingBars.Clear();
        TopSellingTotalQty = "0"; TopSellingTotalRevenue = "0 đ"; TopSellingLeader = "—";
        SlowMovingTotalStock = "0"; SlowMovingMaxDays = "0 ngày";
        ShiftCashSharePercent = ShiftCardSharePercent = ShiftQrSharePercent = 0;
        ShiftSummary = null; Summary = "Chưa có dữ liệu báo cáo. Bấm Xem báo cáo để tải.";
    }
    private void RebuildTopSellingAnalytics()
    {
        TopSellingBars.Clear();
        if (TopSelling.Count == 0) return;
        TopSellingTotalQty = TopSelling.Sum(x => x.QuantitySold).ToString("N0");
        TopSellingTotalRevenue = $"{TopSelling.Sum(x => x.TotalRevenue):N0} đ";
        var top = TopSelling.OrderByDescending(x => x.TotalRevenue).Take(8).ToList();
        TopSellingLeader = top[0].ProductName;
        var maxRev = Math.Max(1m, top[0].TotalRevenue);
        for (var i = 0; i < top.Count; i++)
        {
            var item = top[i];
            TopSellingBars.Add(new(i + 1, item.SkuCode, item.ProductName, item.QuantitySold, item.TotalRevenue,
                item.TotalRevenue <= 0 ? 12.0 : Math.Max(22.0, (double)(item.TotalRevenue / maxRev) * 280.0)));
        }
    }
    private void RebuildSlowMovingAnalytics()
    {
        SlowMovingBars.Clear();
        if (SlowMoving.Count == 0) return;
        SlowMovingTotalStock = SlowMoving.Sum(x => x.QtyOnHand).ToString("N0");
        var top = SlowMoving.OrderByDescending(x => x.DaysWithoutSale).Take(8).ToList();
        SlowMovingMaxDays = $"{top[0].DaysWithoutSale:N0} ngày";
        var maxDays = Math.Max(1, top[0].DaysWithoutSale);
        for (var i = 0; i < top.Count; i++)
        {
            var item = top[i];
            SlowMovingBars.Add(new(i + 1, item.SkuCode, item.ProductName, item.QtyOnHand, item.DaysWithoutSale,
                Math.Max(22.0, (double)item.DaysWithoutSale / maxDays * 280.0)));
        }
    }
    private void RebuildShiftPaymentMix()
    {
        if (ShiftSummary == null) { ShiftCashSharePercent = ShiftCardSharePercent = ShiftQrSharePercent = 0; return; }
        var total = ShiftSummary.TotalCashSales + ShiftSummary.TotalCardSales + ShiftSummary.TotalQrSales;
        if (total <= 0) { ShiftCashSharePercent = ShiftCardSharePercent = ShiftQrSharePercent = 0; return; }
        ShiftCashSharePercent = Math.Round((double)(ShiftSummary.TotalCashSales / total) * 100.0, 1);
        ShiftCardSharePercent = Math.Round((double)(ShiftSummary.TotalCardSales / total) * 100.0, 1);
        ShiftQrSharePercent = Math.Round((double)(ShiftSummary.TotalQrSales / total) * 100.0, 1);
    }
    protected override void ClearContext() { Employees.Clear(); Categories.Clear(); Shifts.Clear(); Employee = null; Category = null; Shift = null; _shiftPage = 1; ClearResults(); }
}
