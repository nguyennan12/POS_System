using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;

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
    public double BarWidth { get; init; }
    public string StockValueFormatted => $"{StockValue:N0} đ";
    public string DetailLabel => $"{SkuCode} • Tồn: {QtyOnHand:N0}";
}

public sealed partial class ReportsViewModel
{
    public ObservableCollection<RevenueReportBarItem> RevenueChartBars { get; } = [];
    public ObservableCollection<InventoryValueBarItem> InventoryValueBars { get; } = [];

    [ObservableProperty] private string _activePreset = "30days";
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

    public bool HasRevenueChartBars => RevenueChartBars.Count > 0;
    public bool HasInventoryValueBars => InventoryValueBars.Count > 0;

    private void RebuildRevenueAnalytics()
    {
        RevenueChartBars.Clear();

        if (Periods.Count > 0)
        {
            var chronological = Periods.OrderBy(p => p.Period, StringComparer.Ordinal).ToList();
            var maxNet = Math.Max(1m, chronological.Max(p => p.NetRevenue));
            var peakItem = chronological.OrderByDescending(p => p.NetRevenue).First();

            foreach (var p in chronological)
            {
                var height = p.NetRevenue <= 0
                    ? 8.0
                    : Math.Max(14.0, (double)(p.NetRevenue / maxNet) * 145.0);

                RevenueChartBars.Add(new RevenueReportBarItem
                {
                    DateLabel = FormatShortPeriod(p.Period),
                    FullPeriod = p.Period,
                    ShortAmount = FormatCompactMoney(p.NetRevenue),
                    NetRevenue = p.NetRevenue,
                    GrossRevenue = p.Revenue,
                    Discount = p.Discount,
                    Tax = p.Tax,
                    OrderCount = p.OrderCount,
                    BarHeight = height,
                    IsPeak = ReferenceEquals(p, peakItem) && peakItem.NetRevenue > 0
                });
            }

            var avgDaily = Periods.Average(p => p.NetRevenue);
            AverageDailyNetFormatted = $"{avgDaily:N0} đ";
            PeakDayTitle = $"{peakItem.Period} ({peakItem.OrderCount:N0} đơn)";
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

        var baseTotal = NetRevenue + TotalTax + TotalDiscount;
        if (baseTotal > 0)
        {
            NetSharePercent = Math.Round((double)(NetRevenue / baseTotal) * 100.0, 1);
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
                    BarWidth = item.StockValue <= 0 ? 12.0 : Math.Max(20.0, (double)(item.StockValue / maxVal) * 230.0)
                });
            }
        }

        OnPropertyChanged(nameof(HasInventoryValueBars));
    }

    private static string FormatShortPeriod(string period)
    {
        if (DateTime.TryParseExact(period, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
            return dt.ToString("dd/MM");
        return period.Length > 8 ? period[^5..] : period;
    }

    private static string FormatCompactMoney(decimal amount)
    {
        if (amount >= 1_000_000m) return $"{amount / 1_000_000m:0.#}tr";
        if (amount >= 1_000m) return $"{amount / 1_000m:0.#}k";
        return $"{amount:N0}";
    }
}
