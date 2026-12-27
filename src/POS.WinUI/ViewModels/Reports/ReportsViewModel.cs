using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using POS.Contracts.V1.Reports;
using POS.WinUI.Core.ApiClients;
using POS.WinUI.Core.Models;
using POS.WinUI.Core.Services;
using POS.WinUI.ViewModels.Common;
using Wpf.Ui.Controls;

namespace POS.WinUI.ViewModels.Reports;

/// <summary>
/// ViewModel cho phân hệ Báo cáo doanh thu đa chiều & Báo cáo tồn kho (T57)
/// </summary>
public sealed partial class ReportsViewModel : ManagementTabViewModelBase
{
    private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);
    private readonly ReportApiClient _reportApiClient;
    private readonly StoreApiClient _storeApiClient;

    public override string TabId => "Reports";
    public override string Title => Loc["reports.title"];
    public override string Subtitle => Loc["reports.subtitle"];
    public override SymbolRegular Icon => SymbolRegular.DataPie24;

    // ── Tab Type (0: Revenue, 1: Inventory) ─────────────────────────────────
    [ObservableProperty]
    private int _selectedReportType = 0;

    public bool IsRevenueTab
    {
        get => SelectedReportType == 0;
        set
        {
            if (value && SelectedReportType != 0)
            {
                SelectedReportType = 0;
                OnPropertyChanged(nameof(IsRevenueTab));
                OnPropertyChanged(nameof(IsInventoryTab));
                if (_isInitialized) _ = LoadCurrentReportAsync();
            }
        }
    }

    public bool IsInventoryTab
    {
        get => SelectedReportType == 1;
        set
        {
            if (value && SelectedReportType != 1)
            {
                SelectedReportType = 1;
                OnPropertyChanged(nameof(IsRevenueTab));
                OnPropertyChanged(nameof(IsInventoryTab));
                if (_isInitialized) _ = LoadCurrentReportAsync();
            }
        }
    }

    // ── Date Filters ────────────────────────────────────────────────────────
    [ObservableProperty]
    private DateTime? _fromDate = DateTime.Today.AddDays(-29);

    [ObservableProperty]
    private DateTime? _toDate = DateTime.Today;

    partial void OnFromDateChanged(DateTime? value)
    {
        if (_suppressFilterReload) return;
        ActivePreset = string.Empty;
        if (_isInitialized && value.HasValue && ToDate.HasValue)
        {
            if (value.Value.Date <= ToDate.Value.Date) _ = LoadCurrentReportAsync();
            else ShowWarning("Ngày bắt đầu phải trước hoặc bằng ngày kết thúc.");
        }
    }

    partial void OnToDateChanged(DateTime? value)
    {
        if (_suppressFilterReload) return;
        ActivePreset = string.Empty;
        if (_isInitialized && FromDate.HasValue && value.HasValue)
        {
            if (FromDate.Value.Date <= value.Value.Date) _ = LoadCurrentReportAsync();
            else ShowWarning("Ngày bắt đầu phải trước hoặc bằng ngày kết thúc.");
        }
    }

    // ── Store Filters ───────────────────────────────────────────────────────
    [ObservableProperty]
    private ObservableCollection<StoreItem> _stores = new();

    [ObservableProperty]
    private StoreItem? _selectedStore;

    // ── Revenue Report Metrics ──────────────────────────────────────────────
    [ObservableProperty]
    private decimal _totalRevenue;

    [ObservableProperty]
    private decimal _totalDiscount;

    [ObservableProperty]
    private decimal _totalTax;

    [ObservableProperty]
    private decimal _netRevenue;

    [ObservableProperty]
    private int _totalOrders;

    [ObservableProperty]
    private ObservableCollection<RevenueByPeriodItem> _periods = new();

    public bool HasPeriods => Periods.Count > 0;

    public string TotalRevenueFormatted => TotalRevenue.ToString("N0") + " đ";
    public string TotalDiscountFormatted => TotalDiscount.ToString("N0") + " đ";
    public string TotalTaxFormatted => TotalTax.ToString("N0") + " đ";
    public string NetRevenueFormatted => NetRevenue.ToString("N0") + " đ";

    // ── Inventory Report Metrics ────────────────────────────────────────────
    [ObservableProperty]
    private int _totalSkus;

    [ObservableProperty]
    private decimal _totalStockValue;

    [ObservableProperty]
    private int _outOfStockCount;

    [ObservableProperty]
    private int _lowStockCount;

    [ObservableProperty]
    private ObservableCollection<InventoryReportItem> _inventoryItems = new();

    [ObservableProperty]
    private ObservableCollection<InventoryReportItem> _filteredInventoryItems = new();

    [ObservableProperty]
    private string _inventorySearchText = string.Empty;

    partial void OnInventorySearchTextChanged(string value) => ApplyInventorySearchFilter();

    public bool HasInventoryItems => InventoryItems.Count > 0;
    public int FilteredInventoryCount => FilteredInventoryItems.Count;
    public string TotalStockValueFormatted => TotalStockValue.ToString("N0") + " đ";

    // ── Export State ────────────────────────────────────────────────────────
    [ObservableProperty]
    private bool _isExporting;

    public bool CanExport => !IsExporting && HasPermission("reports:export");

    partial void OnIsExportingChanged(bool value) => OnPropertyChanged(nameof(CanExport));

    private CancellationTokenSource? _reportRequest;
    private bool _isInitialized;
    private bool _suppressFilterReload;

    public bool HasNoPeriods => !IsLoading && Periods.Count == 0;
    public bool HasNoInventoryItems => !IsLoading && InventoryItems.Count == 0;

    public ReportsViewModel(
        ReportApiClient reportApiClient,
        StoreApiClient storeApiClient,
        SessionService sessionService, EmployeeApiClient? employees = null, CategoryApiClient? categories = null) : base(sessionService)
    {
        _reportApiClient = reportApiClient;
        _storeApiClient = storeApiClient;
        _filterEmployees = employees;
        _filterCategories = categories;

        if (!HasPermission("reports:revenue_view") && HasPermission("reports:inventory_view"))
        {
            _selectedReportType = 1;
        }

        _ = InitializeAsync();
    }

    private async Task InitializeAsync()
    {
        await LoadStoresAsync();
        await LoadFilterOptionsAsync();
        _isInitialized = true;
        await LoadCurrentReportAsync();
    }

    private async Task LoadStoresAsync()
    {
        try
        {
            if (IsOwner)
            {
                var response = await _storeApiClient.GetAllAsync();
                if (response?.Success == true && response.Data != null)
                {
                    _suppressFilterReload = true;
                    try
                    {
                        Stores.Clear();
                        Stores.Add(new StoreItem { Id = Guid.Empty, Name = "Tất cả chi nhánh" });
                        StoreItem? matched = null;
                        foreach (var s in response.Data)
                        {
                            var item = new StoreItem { Id = s.Id, Name = s.Name };
                            Stores.Add(item);
                            if (!string.IsNullOrWhiteSpace(CurrentStoreId) &&
                                s.Id.ToString().Equals(CurrentStoreId, StringComparison.OrdinalIgnoreCase))
                            {
                                matched = item;
                            }
                        }
                        SelectedStore = matched ?? Stores.FirstOrDefault();
                    }
                    finally
                    {
                        _suppressFilterReload = false;
                    }
                }
            }
        }
        catch
        {
            // Bỏ qua lỗi kết nối store
        }
    }

    [RelayCommand]
    public async Task SwitchTabAsync(object? parameter)
    {
        int tabIndex = 0;
        if (parameter is int i)
        {
            tabIndex = i;
        }
        else if (parameter is string s && int.TryParse(s, out var parsed))
        {
            tabIndex = parsed;
        }

        SelectedReportType = tabIndex;
        OnPropertyChanged(nameof(IsRevenueTab));
        OnPropertyChanged(nameof(IsInventoryTab));
        await LoadCurrentReportAsync();
    }

    [RelayCommand]
    public async Task SetPresetPeriodAsync(string preset)
    {
        var today = DateTime.Today;
        _suppressFilterReload = true;
        try
        {
            switch (preset?.ToLower())
            {
                case "today":
                    ActivePreset = "today";
                    FromDate = today;
                    ToDate = today;
                    break;
                case "7days":
                    ActivePreset = "7days";
                    FromDate = today.AddDays(-6);
                    ToDate = today;
                    break;
                case "30days":
                    ActivePreset = "30days";
                    FromDate = today.AddDays(-29);
                    ToDate = today;
                    break;
                case "thismonth":
                    ActivePreset = "thisMonth";
                    FromDate = new DateTime(today.Year, today.Month, 1);
                    ToDate = today;
                    break;
            }
        }
        finally
        {
            _suppressFilterReload = false;
        }

        await LoadCurrentReportAsync();
    }

    private void ClearRevenueData()
    {
        TotalRevenue = 0;
        TotalDiscount = 0;
        TotalTax = 0;
        NetRevenue = 0;
        TotalOrders = 0;
        OnPropertyChanged(nameof(TotalRevenueFormatted));
        OnPropertyChanged(nameof(TotalDiscountFormatted));
        OnPropertyChanged(nameof(TotalTaxFormatted));
        OnPropertyChanged(nameof(NetRevenueFormatted));
        Periods.Clear();
        OnPropertyChanged(nameof(HasPeriods));
        OnPropertyChanged(nameof(HasNoPeriods));
        RebuildRevenueAnalytics();
    }

    private void ClearInventoryData()
    {
        TotalSkus = 0;
        TotalStockValue = 0;
        OutOfStockCount = 0;
        LowStockCount = 0;
        OnPropertyChanged(nameof(TotalStockValueFormatted));
        InventoryItems.Clear();
        FilteredInventoryItems.Clear();
        OnPropertyChanged(nameof(HasInventoryItems));
        OnPropertyChanged(nameof(FilteredInventoryCount));
        OnPropertyChanged(nameof(HasNoInventoryItems));
        RebuildInventoryAnalytics();
    }

    private void ApplyInventorySearchFilter()
    {
        var query = (InventorySearchText ?? string.Empty).Trim();
        FilteredInventoryItems.Clear();
        IEnumerable<InventoryReportItem> source = InventoryItems;
        if (!string.IsNullOrEmpty(query))
        {
            source = source.Where(i =>
                i.SkuCode.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                i.ProductName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                i.CategoryName.Contains(query, StringComparison.OrdinalIgnoreCase));
        }

        foreach (var item in source)
        {
            FilteredInventoryItems.Add(item);
        }

        OnPropertyChanged(nameof(FilteredInventoryCount));
    }

    private Guid? ResolveEffectiveStoreId()
    {
        if (SelectedStore != null)
        {
            return SelectedStore.Id != Guid.Empty ? SelectedStore.Id : null;
        }

        if (!string.IsNullOrWhiteSpace(CurrentStoreId) && Guid.TryParse(CurrentStoreId, out var parsedStoreId))
        {
            return parsedStoreId;
        }

        return null;
    }

    [RelayCommand]
    public async Task LoadCurrentReportAsync()
    {
        var requiredPermission = IsRevenueTab ? "reports:revenue_view" : "reports:inventory_view";
        if (!HasPermission(requiredPermission))
        {
            if (IsRevenueTab) ClearRevenueData();
            else ClearInventoryData();
            ShowError("Bạn không có quyền xem loại báo cáo này.");
            return;
        }

        if (IsRevenueTab && (!FromDate.HasValue || !ToDate.HasValue || FromDate.Value.Date > ToDate.Value.Date))
        {
            ClearRevenueData();
            ShowError("Khoảng ngày không hợp lệ. Ngày bắt đầu phải nhỏ hơn hoặc bằng ngày kết thúc.");
            return;
        }

        _reportRequest?.Cancel();
        _reportRequest?.Dispose();
        var requestCts = _reportRequest = new CancellationTokenSource();
        var ct = requestCts.Token;

        IsLoading = true;
        OnPropertyChanged(nameof(HasNoPeriods));
        OnPropertyChanged(nameof(HasNoInventoryItems));

        try
        {
            var storeId = ResolveEffectiveStoreId();

            if (IsRevenueTab)
            {
                var employeeId = ReportEmployee is { Id: var eid } && eid != Guid.Empty ? eid : (Guid?)null;
                var request = new RevenueReportFilterRequest(
                    From: new DateTimeOffset(FromDate!.Value.Date, VietnamOffset),
                    To: new DateTimeOffset(ToDate!.Value.Date.AddDays(1).AddTicks(-1), VietnamOffset),
                    StoreId: storeId, EmployeeId: employeeId);

                var response = await _reportApiClient.GetRevenueReportAsync(request, ct);
                ct.ThrowIfCancellationRequested();
                if (response?.Success == true && response.Data != null)
                {
                    var data = response.Data;
                    TotalRevenue = data.TotalRevenue;
                    TotalDiscount = data.TotalDiscount;
                    TotalTax = data.TotalTax;
                    NetRevenue = data.NetRevenue;
                    TotalOrders = data.TotalOrders;

                    OnPropertyChanged(nameof(TotalRevenueFormatted));
                    OnPropertyChanged(nameof(TotalDiscountFormatted));
                    OnPropertyChanged(nameof(TotalTaxFormatted));
                    OnPropertyChanged(nameof(NetRevenueFormatted));

                    Periods.Clear();
                    foreach (var p in data.Periods)
                    {
                        Periods.Add(p);
                    }
                    OnPropertyChanged(nameof(HasPeriods));
                    RebuildRevenueAnalytics();
                }
                else
                {
                    ClearRevenueData();
                    ShowError(response?.Error?.Message ?? response?.Message ?? "Không thể tải báo cáo doanh thu.");
                }
            }
            else
            {
                var categoryId = ReportCategory is { Id: var cid } && cid != Guid.Empty ? cid : (Guid?)null;
                var request = new InventoryReportFilterRequest(StoreId: storeId, CategoryId: categoryId);
                var response = await _reportApiClient.GetInventoryReportAsync(request, ct);
                ct.ThrowIfCancellationRequested();
                if (response?.Success == true && response.Data != null)
                {
                    var data = response.Data;
                    IReadOnlyList<InventoryReportItem> displayItems = data.Items;
                    var totalSkus = data.TotalSkus;
                    var outOfStock = data.OutOfStockCount;
                    var lowStock = data.LowStockCount;

                    // Safety-net aggregation when viewing "Tất cả chi nhánh" against a backend
                    // returning per-branch SKU rows with identical SkuCode.
                    if (!storeId.HasValue && data.Items.Count > 1)
                    {
                        var distinctCodes = data.Items
                            .Select(i => string.IsNullOrWhiteSpace(i.SkuCode) ? i.SkuId.ToString("N") : i.SkuCode.Trim().ToUpperInvariant())
                            .Distinct()
                            .Count();

                        if (distinctCodes < data.Items.Count)
                        {
                            var merged = data.Items
                                .GroupBy(i => string.IsNullOrWhiteSpace(i.SkuCode) ? i.SkuId.ToString("N") : i.SkuCode.Trim().ToUpperInvariant())
                                .Select(g =>
                                {
                                    var first = g.OrderByDescending(x => x.QtyOnHand).First();
                                    var qty = g.Sum(x => x.QtyOnHand);
                                    var val = g.Sum(x => x.StockValue);
                                    var avgCost = qty > 0 ? Math.Round(val / qty, 2) : first.CostPrice;
                                    return new InventoryReportItem(
                                        first.SkuId,
                                        first.SkuCode,
                                        first.ProductName,
                                        first.CategoryName,
                                        qty,
                                        avgCost,
                                        val);
                                })
                                .ToList();

                            displayItems = merged;
                            totalSkus = merged.Count;
                            outOfStock = merged.Count(i => i.QtyOnHand <= 0);
                            var scaledLow = (int)Math.Round((double)data.LowStockCount * merged.Count / data.Items.Count);
                            lowStock = Math.Clamp(scaledLow, 0, Math.Max(0, totalSkus - outOfStock));
                        }
                    }

                    var sortedItems = displayItems
                        .OrderByDescending(i => i.StockValue)
                        .ThenBy(i => i.ProductName, StringComparer.OrdinalIgnoreCase)
                        .ToList();

                    TotalSkus = totalSkus;
                    TotalStockValue = sortedItems.Sum(i => i.StockValue);
                    OutOfStockCount = outOfStock;
                    LowStockCount = lowStock;

                    OnPropertyChanged(nameof(TotalStockValueFormatted));

                    InventoryItems.Clear();
                    foreach (var item in sortedItems)
                    {
                        InventoryItems.Add(item);
                    }
                    ApplyInventorySearchFilter();
                    OnPropertyChanged(nameof(HasInventoryItems));
                    RebuildInventoryAnalytics();
                }
                else
                {
                    ClearInventoryData();
                    ShowError(response?.Error?.Message ?? response?.Message ?? "Không thể tải báo cáo tồn kho.");
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            if (!ct.IsCancellationRequested)
            {
                if (IsRevenueTab) ClearRevenueData();
                else ClearInventoryData();
                ShowError($"Lỗi khi tải báo cáo: {ex.Message}");
            }
        }
        finally
        {
            if (ReferenceEquals(_reportRequest, requestCts))
            {
                IsLoading = false;
                OnPropertyChanged(nameof(HasNoPeriods));
                OnPropertyChanged(nameof(HasNoInventoryItems));
            }
        }
    }

    [RelayCommand]
    public async Task ExportExcelAsync()
    {
        if (IsExporting) return;
        if (!HasPermission("reports:export"))
        {
            ShowError("Bạn không có quyền xuất báo cáo.");
            return;
        }

        if (IsRevenueTab && (!FromDate.HasValue || !ToDate.HasValue || FromDate.Value.Date > ToDate.Value.Date))
        {
            ShowError("Khoảng ngày không hợp lệ. Ngày bắt đầu phải nhỏ hơn hoặc bằng ngày kết thúc.");
            return;
        }

        var type = IsRevenueTab ? "revenue" : "inventory";
        var downloadsDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        var dialog = new SaveFileDialog
        {
            Filter = "Excel (*.xlsx)|*.xlsx",
            FileName = $"BaoCao_{type}_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx",
            AddExtension = true,
            DefaultExt = ".xlsx",
            InitialDirectory = Directory.Exists(downloadsDir)
                ? downloadsDir
                : Environment.GetFolderPath(Environment.SpecialFolder.Desktop)
        };
        if (dialog.ShowDialog() != true) return;

        IsExporting = true;

        try
        {
            var storeId = ResolveEffectiveStoreId();

            var parameters = new Dictionary<string, string>();
            if (IsRevenueTab && ReportEmployee is { Id: var eid } && eid != Guid.Empty) parameters["employeeId"] = eid.ToString();
            if (IsInventoryTab && ReportCategory is { Id: var cid } && cid != Guid.Empty) parameters["categoryId"] = cid.ToString();
            if (storeId.HasValue)
            {
                parameters["storeId"] = storeId.Value.ToString();
            }

            if (IsRevenueTab)
            {
                parameters["from"] = new DateTimeOffset(FromDate!.Value.Date, VietnamOffset).ToString("o");
                parameters["to"] = new DateTimeOffset(ToDate!.Value.Date.AddDays(1).AddTicks(-1), VietnamOffset).ToString("o");
            }

            var exportRequest = new ExportReportRequest(
                Type: type,
                Format: "xlsx",
                Params: parameters);

            ShowInfo("Đang tạo lệnh xuất báo cáo Excel...");
            var jobResponse = await _reportApiClient.ExportReportAsync(exportRequest);

            if (jobResponse?.Success == true && jobResponse.Data != null)
            {
                var jobId = jobResponse.Data.JobId;
                byte[]? fileBytes = null;

                // Poll for completion (up to 30 seconds)
                for (int i = 0; i < 30; i++)
                {
                    var statusResponse = await _reportApiClient.GetExportJobStatusAsync(jobId);
                    if (statusResponse?.Success == true && statusResponse.Data != null)
                    {
                        var status = statusResponse.Data.Status?.ToLower();
                        if (status == "completed")
                        {
                            fileBytes = await _reportApiClient.DownloadExportReportAsync(jobId);
                            break;
                        }
                        if (status == "failed")
                        {
                            ShowError($"Lỗi xuất file: {statusResponse.Data.ErrorMessage ?? "Không xác định"}");
                            return;
                        }
                    }
                    await Task.Delay(1000);
                }

                if (fileBytes != null && fileBytes.Length > 0)
                {
                    await File.WriteAllBytesAsync(dialog.FileName, fileBytes);
                    ShowSuccess($"Xuất file Excel thành công! Lưu tại:\n{dialog.FileName}");

                    try
                    {
                        Process.Start(new ProcessStartInfo(dialog.FileName) { UseShellExecute = true });
                    }
                    catch
                    {
                        // File đã lưu, bỏ qua nếu hệ thống không tự mở file
                    }
                }
                else
                {
                    ShowError("Hết thời gian chờ tạo file Excel. Vui lòng thử lại.");
                }
            }
            else
            {
                ShowError(jobResponse?.Error?.Message ?? jobResponse?.Message ?? "Không thể yêu cầu xuất file báo cáo.");
            }
        }
        catch (Exception ex)
        {
            ShowError($"Lỗi khi xuất file Excel: {ex.Message}");
        }
        finally
        {
            IsExporting = false;
        }
    }
}
