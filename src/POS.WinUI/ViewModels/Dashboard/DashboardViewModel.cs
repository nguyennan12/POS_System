using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using POS.Contracts.V1.Reports;
using POS.WinUI.Core.ApiClients;
using POS.WinUI.Core.Models;
using POS.WinUI.Core.Services;
using POS.WinUI.ViewModels.Common;
using Wpf.Ui.Controls;

namespace POS.WinUI.ViewModels.Dashboard;

public class DashboardChartBarItem
{
    public string DateLabel { get; set; } = string.Empty;
    public decimal Revenue { get; set; }
    public int OrderCount { get; set; }
    public double BarHeight { get; set; }
    public string FormattedRevenue => Revenue.ToString("N0") + " đ";
    public string TooltipText => $"{DateLabel}: {FormattedRevenue} ({OrderCount} đơn)";
}

/// <summary>
/// ViewModel chính cho phân hệ Tổng quan kinh doanh thời gian thực (Executive Dashboard)
/// </summary>
public sealed partial class DashboardViewModel : ManagementTabViewModelBase
{
    private readonly ReportApiClient _reportApiClient;
    private readonly StoreApiClient _storeApiClient;
    private CancellationTokenSource? _dashboardRequest;
    private bool _suppressStoreReload;
    private bool _isInitialized;

    public override string TabId => "Dashboard";
    public override string Title => Loc["dashboard.title"];
    public override string Subtitle => Loc["dashboard.subtitle"];
    public override SymbolRegular Icon => SymbolRegular.Grid24;

    [ObservableProperty]
    private int _selectedDays = 7;

    public bool IsTodaySelected => SelectedDays == 1;
    public bool Is7DaysSelected => SelectedDays == 7;
    public bool Is14DaysSelected => SelectedDays == 14;
    public bool Is30DaysSelected => SelectedDays == 30;
    public string SelectedPeriodLabel => SelectedDays switch
    {
        1 => "hôm nay",
        7 => "7 ngày",
        14 => "14 ngày",
        30 => "30 ngày",
        _ => $"{SelectedDays} ngày"
    };
    public string ChartSubtitle => SelectedDays == 1
        ? "Biến động doanh thu theo từng khung giờ hôm nay"
        : $"Thống kê doanh số bán lẻ {SelectedDays} ngày gần nhất";

    partial void OnSelectedDaysChanged(int value)
    {
        OnPropertyChanged(nameof(IsTodaySelected));
        OnPropertyChanged(nameof(Is7DaysSelected));
        OnPropertyChanged(nameof(Is14DaysSelected));
        OnPropertyChanged(nameof(Is30DaysSelected));
        OnPropertyChanged(nameof(SelectedPeriodLabel));
        OnPropertyChanged(nameof(ChartSubtitle));
    }

    [ObservableProperty]
    private StoreItem? _selectedStore;

    partial void OnSelectedStoreChanged(StoreItem? value)
    {
        if (!_suppressStoreReload && _isInitialized)
        {
            _ = LoadDashboardAsync();
        }
    }

    [ObservableProperty]
    private ObservableCollection<StoreItem> _stores = new();

    // ── KPI Metrics ────────────────────────────────────────────────────────
    [ObservableProperty]
    private decimal _todayRevenue;

    [ObservableProperty]
    private int _todayOrders;

    [ObservableProperty]
    private decimal _averageOrderValue;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsGrowthPositive))]
    [NotifyPropertyChangedFor(nameof(GrowthPercentageFormatted))]
    [NotifyPropertyChangedFor(nameof(GrowthBadgeBackground))]
    [NotifyPropertyChangedFor(nameof(GrowthBadgeBorderBrush))]
    [NotifyPropertyChangedFor(nameof(GrowthForeground))]
    [NotifyPropertyChangedFor(nameof(GrowthIcon))]
    private decimal _revenueGrowthPercentage;

    [ObservableProperty]
    private int _lowStockCount;

    [ObservableProperty]
    private int _expiringSoonCount;

    [ObservableProperty]
    private int _pendingStockTakeCount;

    public bool IsGrowthPositive => RevenueGrowthPercentage >= 0;
    public string GrowthBadgeBackground => IsGrowthPositive ? "#ECFDF5" : "#FEF2F2";
    public string GrowthBadgeBorderBrush => IsGrowthPositive ? "#A7F3D0" : "#FECACA";
    public string GrowthForeground => IsGrowthPositive ? "#059669" : "#DC2626";
    public SymbolRegular GrowthIcon => IsGrowthPositive ? SymbolRegular.ArrowTrending24 : SymbolRegular.ArrowTrendingDown24;
    public string TodayRevenueFormatted => TodayRevenue.ToString("N0") + " đ";
    public string AverageOrderValueFormatted => AverageOrderValue.ToString("N0") + " đ";
    public string GrowthPercentageFormatted => (RevenueGrowthPercentage >= 0 ? "+" : "") + RevenueGrowthPercentage.ToString("F1") + "%";

    // ── Collections ────────────────────────────────────────────────────────
    [ObservableProperty]
    private ObservableCollection<DashboardChartBarItem> _chartBars = new();

    [ObservableProperty]
    private ObservableCollection<TopSellingProductItem> _topSellingProducts = new();

    public bool HasTopSellingProducts => TopSellingProducts.Count > 0;

    public DashboardViewModel(
        ReportApiClient reportApiClient,
        StoreApiClient storeApiClient,
        SessionService sessionService) : base(sessionService)
    {
        _reportApiClient = reportApiClient;
        _storeApiClient = storeApiClient;

        _ = InitializeAsync();
    }

    private async Task InitializeAsync()
    {
        await LoadStoresAsync();
        _isInitialized = true;
        await LoadDashboardAsync();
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
                    _suppressStoreReload = true;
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
                        _suppressStoreReload = false;
                    }
                }
            }
        }
        catch
        {
            // Bỏ qua lỗi load store danh sách nếu đang offline
        }
    }

    [RelayCommand]
    public async Task LoadDashboardAsync()
    {
        if (!HasPermission("reports:dashboard_view"))
        {
            ShowError("Bạn không có quyền xem Dashboard tổng quan.");
            return;
        }

        _dashboardRequest?.Cancel();
        _dashboardRequest?.Dispose();
        var requestCts = _dashboardRequest = new CancellationTokenSource();
        var ct = requestCts.Token;

        IsLoading = true;

        try
        {
            Guid? storeId = null;
            if (SelectedStore != null)
            {
                if (SelectedStore.Id != Guid.Empty)
                {
                    storeId = SelectedStore.Id;
                }
            }
            else if (!string.IsNullOrWhiteSpace(CurrentStoreId) && Guid.TryParse(CurrentStoreId, out var parsedStoreId))
            {
                storeId = parsedStoreId;
            }

            var response = await _reportApiClient.GetDashboardSummaryAsync(storeId, SelectedDays, ct);
            ct.ThrowIfCancellationRequested();
            if (response?.Success == true && response.Data != null)
            {
                var data = response.Data;
                TodayRevenue = data.TodayRevenue;
                TodayOrders = data.TodayOrders;
                AverageOrderValue = data.AverageOrderValue;
                RevenueGrowthPercentage = data.RevenueGrowthPercentage;

                LowStockCount = data.Alerts.LowStockItemCount;
                ExpiringSoonCount = data.Alerts.ExpiringSoonBatchCount;
                PendingStockTakeCount = data.Alerts.PendingStockTakeCount;

                // Re-notify computed getters
                OnPropertyChanged(nameof(IsGrowthPositive));
                OnPropertyChanged(nameof(TodayRevenueFormatted));
                OnPropertyChanged(nameof(AverageOrderValueFormatted));
                OnPropertyChanged(nameof(GrowthPercentageFormatted));

                // Process chart bars
                ChartBars.Clear();
                if (data.RevenueChart.Any())
                {
                    var maxRevenue = Math.Max(1m, data.RevenueChart.Max(x => x.Revenue));
                    foreach (var item in data.RevenueChart)
                    {
                        var normalizedHeight = item.Revenue == 0 ? 6.0 : Math.Max(12.0, (double)(item.Revenue / maxRevenue) * 160.0);
                        ChartBars.Add(new DashboardChartBarItem
                        {
                            DateLabel = !string.IsNullOrWhiteSpace(item.Label) ? item.Label : item.Date.ToString("dd/MM"),
                            Revenue = item.Revenue,
                            OrderCount = item.OrderCount,
                            BarHeight = normalizedHeight
                        });
                    }
                }

                // Process top selling products
                TopSellingProducts.Clear();
                foreach (var p in data.TopSellingProducts)
                {
                    TopSellingProducts.Add(p);
                }
                OnPropertyChanged(nameof(HasTopSellingProducts));
            }
            else
            {
                ShowError(response?.Error?.Message ?? response?.Message ?? "Không thể tải số liệu tổng quan Dashboard.");
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            if (!ct.IsCancellationRequested)
                ShowError($"Lỗi khi nạp dữ liệu Dashboard: {ex.Message}");
        }
        finally
        {
            if (ReferenceEquals(_dashboardRequest, requestCts))
            {
                IsLoading = false;
            }
        }
    }

    [RelayCommand]
    public async Task SetDaysFilterAsync(object? parameter)
    {
        int d = 7;
        if (parameter is int i) d = i;
        else if (parameter is string s && int.TryParse(s, out var parsed)) d = parsed;

        SelectedDays = d;
        await LoadDashboardAsync();
    }

    [RelayCommand]
    public async Task OnStoreChangedAsync()
    {
        await LoadDashboardAsync();
    }

    public override void Dispose()
    {
        _dashboardRequest?.Cancel();
        _dashboardRequest?.Dispose();
        _dashboardRequest = null;
        base.Dispose();
    }
}
