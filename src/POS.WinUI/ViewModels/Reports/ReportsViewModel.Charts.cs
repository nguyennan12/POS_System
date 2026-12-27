using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using POS.WinUI.ViewModels.Dashboard;

namespace POS.WinUI.ViewModels.Reports;

public sealed class RevenueReportBarItem
{
    public string DateLabel { get; init; } = string.Empty;
    public string FullPeriod { get; init; } = string.Empty;
    public string ShortAmount { get; init; } = string.Empty;
    public decimal NetRevenue { get; init; }
    public decimal GrossRevenue { get; init; }
    public decimal Discount { get; init; }
    public decimal Tax { get; init; }
    public int OrderCount { get; init; }
    public double BarHeight { get; init; }
    public bool IsPeak { get; init; }
    public string TooltipText =>
        $"{FullPeriod}\nThực thu: {NetRevenue:N0} đ\nTổng thu: {GrossRevenue:N0} đ | Giảm: {Discount:N0} đ | VAT: {Tax:N0} đ\nSố đơn hoàn tất: {OrderCount:N0}";
}

public sealed class InventoryValueBarItem
{
    public int Rank { get; init; }
    public string SkuCode { get; init; } = string.Empty;
    public string ProductName { get; init; } = string.Empty;
    public decimal QtyOnHand { get; init; }
    public decimal StockValue { get; init; }
    public double SharePercent { get; init; }
    public double BarWidth { get; init; }
    public double BarPercent { get; init; }
    public string StockValueFormatted => $"{StockValue:N0} đ";
    public string DetailLabel => $"{SkuCode} • Tồn: {QtyOnHand:N0} • {SharePercent:0.#}% tổng giá trị";
}

public sealed class InventoryCategoryBarItem
{
    public string CategoryName { get; init; } = string.Empty;
    public int SkuCount { get; init; }
    public decimal StockValue { get; init; }
    public double SharePercent { get; init; }
    public double BarPercent { get; init; }
    public string ValueFormatted => $"{StockValue:N0} đ";
    public string MetaLabel => $"{SkuCount:N0} SKU • {SharePercent:0.#}%";
}

public sealed partial class ReportsViewModel
{
    public ObservableCollection<RevenueReportBarItem> RevenueChartBars { get; } = [];
    public ObservableCollection<DashboardChartBarItem> RevenueSplinePoints { get; } = [];
    public ObservableCollection<InventoryValueBarItem> InventoryValueBars { get; } = [];
    public ObservableCollection<InventoryCategoryBarItem> CategoryValueBars { get; } = [];

    [ObservableProperty] private string _activePreset = "30days";
    [ObservableProperty] private string _revenueChartPeriodLabel = "30 ngày";
    [ObservableProperty] private string _averageDailyNetFormatted = "0 đ";
    [ObservableProperty] private string _averageOrderValueFormatted = "0 đ";
    [ObservableProperty] private string _peakDayTitle = "Chưa có dữ liệu";
    [ObservableProperty] private string _peakDayAmountFormatted = "0 đ";
    [ObservableProperty] private double _netSharePercent;
    [ObservableProperty] private double _taxSharePercent;
    [ObservableProperty] private double _discountSharePercent;

    [ObservableProperty] private int _healthySkuCount;
    [ObservableProperty] private double _healthySharePercent;
    [ObservableProperty] private double _lowStockSharePercent;
    [ObservableProperty] private double _outOfStockSharePercent;

    public GridLength HealthySegmentWidth => new(HealthySharePercent > 0 ? HealthySharePercent : 0, GridUnitType.Star);
    public GridLength LowStockSegmentWidth => new(LowStockSharePercent > 0 ? LowStockSharePercent : 0, GridUnitType.Star);
    public GridLength OutOfStockSegmentWidth => new(OutOfStockSharePercent > 0 ? OutOfStockSharePercent : 0, GridUnitType.Star);

    public bool IsTodayPreset => string.Equals(ActivePreset, "today", StringComparison.OrdinalIgnoreCase);
    public bool Is7DaysPreset => string.Equals(ActivePreset, "7days", StringComparison.OrdinalIgnoreCase);
    public bool IsThisMonthPreset => string.Equals(ActivePreset, "thisMonth", StringComparison.OrdinalIgnoreCase);
    public bool Is30DaysPreset => string.Equals(ActivePreset, "30days", StringComparison.OrdinalIgnoreCase);

    partial void OnActivePresetChanged(string value)
    {
        OnPropertyChanged(nameof(IsTodayPreset));
        OnPropertyChanged(nameof(Is7DaysPreset));
        OnPropertyChanged(nameof(IsThisMonthPreset));
        OnPropertyChanged(nameof(Is30DaysPreset));
    }

    public bool HasRevenueChartBars => RevenueChartBars.Count > 0;
    public bool HasInventoryValueBars => InventoryValueBars.Count > 0;
    public bool HasCategoryValueBars => CategoryValueBars.Count > 0;

    private void RebuildRevenueAnalytics()
    {
        RevenueChartBars.Clear();
        RevenueSplinePoints.Clear();

        var fromDay = (FromDate ?? DateTime.Today).Date;
        var toDay = (ToDate ?? DateTime.Today).Date;
        var totalCalendarDays = Math.Max(1, (toDay - fromDay).Days + 1);

        RevenueChartPeriodLabel = ActivePreset?.ToLowerInvariant() switch
        {
            "today" => "Hôm nay",
            "7days" => "7 ngày",
            "thismonth" => "Tháng này",
            "30days" => "30 ngày",
            _ => fromDay == toDay
                ? fromDay.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)
                : $"{fromDay:dd/MM} – {toDay:dd/MM/yyyy}"
        };

        if (Periods.Count > 0)
        {
            var chronological = Periods.OrderBy(p => p.Period, StringComparer.Ordinal).ToList();
            var byPeriod = chronological.ToDictionary(p => p.Period, p => p, StringComparer.Ordinal);
            var peakItem = chronological.OrderByDescending(p => p.NetRevenue).First();

            var displaySeries = new List<POS.Contracts.V1.Reports.RevenueByPeriodItem>();
            if (totalCalendarDays <= 31 && fromDay <= toDay)
            {
                for (var day = fromDay; day <= toDay; day = day.AddDays(1))
                {
                    var key = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                    displaySeries.Add(byPeriod.TryGetValue(key, out var existing)
                        ? existing
                        : new POS.Contracts.V1.Reports.RevenueByPeriodItem(key, 0m, 0m, 0m, 0m, 0));
                }
            }
            else
            {
                displaySeries.AddRange(chronological);
            }

            var maxNet = Math.Max(1m, displaySeries.Max(p => p.NetRevenue));

            foreach (var p in displaySeries)
            {
                var height = p.NetRevenue <= 0
                    ? 8.0
                    : Math.Max(14.0, (double)(p.NetRevenue / maxNet) * 145.0);
                var shortDate = FormatShortPeriod(p.Period);

                RevenueChartBars.Add(new RevenueReportBarItem
                {
                    DateLabel = shortDate,
                    FullPeriod = p.Period,
                    ShortAmount = FormatCompactMoney(p.NetRevenue),
                    NetRevenue = p.NetRevenue,
                    GrossRevenue = p.Revenue,
                    Discount = p.Discount,
                    Tax = p.Tax,
                    OrderCount = p.OrderCount,
                    BarHeight = height,
                    IsPeak = string.Equals(p.Period, peakItem.Period, StringComparison.Ordinal) && peakItem.NetRevenue > 0
                });

                RevenueSplinePoints.Add(new DashboardChartBarItem
                {
                    DateLabel = shortDate,
                    Revenue = p.NetRevenue,
                    OrderCount = p.OrderCount,
                    BarHeight = height
                });
            }

            var avgDaily = NetRevenue / totalCalendarDays;
            AverageDailyNetFormatted = $"{avgDaily:N0} đ";
            PeakDayTitle = $"{FormatDisplayDate(peakItem.Period)} ({peakItem.OrderCount:N0} đơn)";
            PeakDayAmountFormatted = $"{peakItem.NetRevenue:N0} đ";
        }
        else
        {
            AverageDailyNetFormatted = "0 đ";
            PeakDayTitle = "Chưa có dữ liệu";
            PeakDayAmountFormatted = "0 đ";
        }

        AverageOrderValueFormatted = TotalOrders > 0
            ? $"{(NetRevenue / TotalOrders):N0} đ"
            : "0 đ";

        // NetRevenue already includes TotalTax (GrandTotal = Subtotal - Discount + Tax)
        var preTaxNet = Math.Max(0m, NetRevenue - TotalTax);
        var baseTotal = preTaxNet + TotalTax + TotalDiscount;
        if (baseTotal > 0)
        {
            NetSharePercent = Math.Round((double)(preTaxNet / baseTotal) * 100.0, 1);
            TaxSharePercent = Math.Round((double)(TotalTax / baseTotal) * 100.0, 1);
            DiscountSharePercent = Math.Round((double)(TotalDiscount / baseTotal) * 100.0, 1);
        }
        else
        {
            NetSharePercent = TaxSharePercent = DiscountSharePercent = 0;
        }

        OnPropertyChanged(nameof(HasRevenueChartBars));
    }

    private void RebuildInventoryAnalytics()
    {
        InventoryValueBars.Clear();
        CategoryValueBars.Clear();

        HealthySkuCount = Math.Max(0, TotalSkus - OutOfStockCount - LowStockCount);
        if (TotalSkus > 0)
        {
            HealthySharePercent = Math.Round((double)HealthySkuCount / TotalSkus * 100.0, 1);
            LowStockSharePercent = Math.Round((double)LowStockCount / TotalSkus * 100.0, 1);
            OutOfStockSharePercent = Math.Round((double)OutOfStockCount / TotalSkus * 100.0, 1);
        }
        else
        {
            HealthySharePercent = LowStockSharePercent = OutOfStockSharePercent = 0;
        }

        OnPropertyChanged(nameof(HealthySegmentWidth));
        OnPropertyChanged(nameof(LowStockSegmentWidth));
        OnPropertyChanged(nameof(OutOfStockSegmentWidth));

        var totalValue = Math.Max(1m, TotalStockValue);

        var top5 = InventoryItems
            .OrderByDescending(i => i.StockValue)
            .Take(5)
            .ToList();

        if (top5.Count > 0)
        {
            var maxVal = Math.Max(1m, top5[0].StockValue);
            for (var i = 0; i < top5.Count; i++)
            {
                var item = top5[i];
                InventoryValueBars.Add(new InventoryValueBarItem
                {
                    Rank = i + 1,
                    SkuCode = item.SkuCode,
                    ProductName = item.ProductName,
                    QtyOnHand = item.QtyOnHand,
                    StockValue = item.StockValue,
                    SharePercent = TotalStockValue > 0 ? Math.Round((double)(item.StockValue / totalValue) * 100.0, 1) : 0,
                    BarWidth = item.StockValue <= 0 ? 12.0 : Math.Max(20.0, (double)(item.StockValue / maxVal) * 230.0),
                    BarPercent = item.StockValue <= 0 ? 4.0 : Math.Max(8.0, (double)(item.StockValue / maxVal) * 100.0)
                });
            }
        }

        var topCategories = InventoryItems
            .GroupBy(i => string.IsNullOrWhiteSpace(i.CategoryName) ? "Chưa phân loại" : i.CategoryName.Trim())
            .Select(g => new
            {
                CategoryName = g.Key,
                SkuCount = g.Count(),
                StockValue = g.Sum(x => x.StockValue)
            })
            .OrderByDescending(x => x.StockValue)
            .Take(4)
            .ToList();

        if (topCategories.Count > 0)
        {
            var maxCatVal = Math.Max(1m, topCategories[0].StockValue);
            foreach (var c in topCategories)
            {
                CategoryValueBars.Add(new InventoryCategoryBarItem
                {
                    CategoryName = c.CategoryName,
                    SkuCount = c.SkuCount,
                    StockValue = c.StockValue,
                    SharePercent = TotalStockValue > 0 ? Math.Round((double)(c.StockValue / totalValue) * 100.0, 1) : 0,
                    BarPercent = c.StockValue <= 0 ? 4.0 : Math.Max(8.0, (double)(c.StockValue / maxCatVal) * 100.0)
                });
            }
        }

        OnPropertyChanged(nameof(HasInventoryValueBars));
        OnPropertyChanged(nameof(HasCategoryValueBars));
    }

    private static string FormatShortPeriod(string period)
    {
        if (DateTime.TryParseExact(period, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
            return dt.ToString("dd/MM");
        return period.Length > 8 ? period[^5..] : period;
    }

    private static string FormatDisplayDate(string period)
    {
        if (DateTime.TryParseExact(period, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
            return dt.ToString("dd/MM/yyyy");
        return period;
    }

    private static string FormatCompactMoney(decimal amount)
    {
        if (amount >= 1_000_000m) return $"{amount / 1_000_000m:0.#}tr";
        if (amount >= 1_000m) return $"{amount / 1_000m:0.#}k";
        return $"{amount:N0}";
    }
}
