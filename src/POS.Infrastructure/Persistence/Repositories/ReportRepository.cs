using Microsoft.EntityFrameworkCore;
using POS.Application.Abstractions.Persistence;
using POS.Contracts.V1.Orders;
using POS.Contracts.V1.Reports;
using POS.Contracts.V1.Shifts;
using POS.Domain.Inventory.Enums;
using POS.Domain.Orders.Enums;

namespace POS.Infrastructure.Persistence.Repositories;

public class ReportRepository : IReportRepository
{
    private sealed class DashboardDailyAggregate
    {
        public DateTime Day { get; set; }
        public decimal Revenue { get; set; }
        public int OrderCount { get; set; }
    }

    private sealed class DashboardHourlyAggregate
    {
        public int Hour { get; set; }
        public decimal Revenue { get; set; }
        public int OrderCount { get; set; }
    }
    private readonly AppDbContext _context;
    private readonly IShiftRepository _shiftRepository;

    public ReportRepository(AppDbContext context, IShiftRepository shiftRepository)
    {
        _context = context;
        _shiftRepository = shiftRepository;
    }

    public async Task<RevenueReportResponse> GetRevenueReportAsync(
        DateTimeOffset? from,
        DateTimeOffset? to,
        Guid? storeId,
        Guid? employeeId,
        CancellationToken cancellationToken = default)
    {
        var (timezone, _) = await ResolveStoreTimeZoneAsync(storeId, cancellationToken);
        var nowUtc = DateTime.UtcNow;
        var todayLocal = TimeZoneInfo.ConvertTimeFromUtc(nowUtc, timezone).Date;
        var fromUtc = from?.UtcDateTime ?? TimeZoneInfo.ConvertTimeToUtc(todayLocal.AddDays(-29), timezone);
        var toUtc = to?.UtcDateTime ?? nowUtc;

        if (fromUtc > toUtc)
        {
            return new RevenueReportResponse(
                TotalRevenue: 0m,
                TotalDiscount: 0m,
                TotalTax: 0m,
                NetRevenue: 0m,
                TotalOrders: 0,
                Periods: Array.Empty<RevenueByPeriodItem>());
        }

        var query = _context.Orders.AsNoTracking()
            .Where(o => o.PaidAt != null && o.Status == OrderStatus.Paid);

        query = query.Where(o => o.PaidAt >= fromUtc && o.PaidAt <= toUtc);

        if (storeId.HasValue)
        {
            query = query.Where(o => o.StoreId == storeId.Value);
        }

        if (employeeId.HasValue)
        {
            query = query.Where(o => o.CreatedBy == employeeId.Value);
        }

        var orderRecords = await query
            .Select(o => new
            {
                PaidAt = o.PaidAt!.Value,
                o.Subtotal,
                o.DiscountTotal,
                o.TaxTotal,
                o.GrandTotal
            })
            .ToListAsync(cancellationToken);

        var periods = orderRecords
            .GroupBy(o => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(o.PaidAt, DateTimeKind.Utc), timezone).ToString("yyyy-MM-dd"))
            .OrderBy(g => g.Key)
            .Select(g => new RevenueByPeriodItem(
                Period: g.Key,
                Revenue: g.Sum(x => x.Subtotal),
                Discount: g.Sum(x => x.DiscountTotal),
                Tax: g.Sum(x => x.TaxTotal),
                NetRevenue: g.Sum(x => x.GrandTotal),
                OrderCount: g.Count()
            ))
            .ToList();

        var totalRevenue = orderRecords.Sum(x => x.Subtotal);
        var totalDiscount = orderRecords.Sum(x => x.DiscountTotal);
        var totalTax = orderRecords.Sum(x => x.TaxTotal);
        var netRevenue = orderRecords.Sum(x => x.GrandTotal);
        var totalOrders = orderRecords.Count;

        return new RevenueReportResponse(
            TotalRevenue: totalRevenue,
            TotalDiscount: totalDiscount,
            TotalTax: totalTax,
            NetRevenue: netRevenue,
            TotalOrders: totalOrders,
            Periods: periods);
    }

    public async Task<IReadOnlyList<TopSellingProductItem>> GetTopSellingAsync(
        DateTimeOffset? from,
        DateTimeOffset? to,
        int limit,
        Guid? storeId = null,
        CancellationToken cancellationToken = default)
    {
        var fromUtc = from?.UtcDateTime ?? DateTime.UtcNow.Date.AddDays(-30);
        var toUtc = to?.UtcDateTime ?? DateTime.UtcNow;
        var takeCount = limit > 0 ? limit : 5;

        var query = _context.OrderItems.AsNoTracking()
            .Where(oi => oi.Order.PaidAt != null && oi.Order.Status == OrderStatus.Paid);

        query = query.Where(oi => oi.Order.PaidAt >= fromUtc && oi.Order.PaidAt <= toUtc);

        if (storeId.HasValue)
        {
            query = query.Where(oi => oi.Order.StoreId == storeId.Value);

            var grouped = await query
                .GroupBy(oi => oi.SkuId)
                .Select(g => new
                {
                    SkuId = g.Key,
                    QuantitySold = g.Sum(x => x.Qty),
                    TotalRevenue = g.Sum(x => x.LineTotal)
                })
                .OrderByDescending(x => x.QuantitySold)
                .ThenByDescending(x => x.TotalRevenue)
                .Take(takeCount)
                .ToListAsync(cancellationToken);

            if (!grouped.Any())
            {
                return Array.Empty<TopSellingProductItem>();
            }

            var skuIds = grouped.Select(x => x.SkuId).ToList();
            var skuDict = await _context.Skus.AsNoTracking()
                .Include(s => s.Product)
                .Where(s => skuIds.Contains(s.Id))
                .ToDictionaryAsync(s => s.Id, cancellationToken);

            return grouped
                .Select(g =>
                {
                    skuDict.TryGetValue(g.SkuId, out var sku);
                    return new TopSellingProductItem(
                        SkuId: g.SkuId,
                        SkuCode: sku?.SkuCode ?? string.Empty,
                        ProductName: sku?.Product?.Name ?? string.Empty,
                        QuantitySold: g.QuantitySold,
                        TotalRevenue: g.TotalRevenue);
                })
                .OrderByDescending(x => x.QuantitySold)
                .ThenByDescending(x => x.TotalRevenue)
                .ThenBy(x => x.SkuCode, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        // Chain-wide view ("Tất cả chi nhánh"): each branch has its own SkuId for the same SkuCode.
        // Aggregate across branches by SkuCode (fallback to SkuId when code is empty) so identical
        // products do not appear multiple times in Top N.
        var allSkuTotals = await query
            .GroupBy(oi => oi.SkuId)
            .Select(g => new
            {
                SkuId = g.Key,
                QuantitySold = g.Sum(x => x.Qty),
                TotalRevenue = g.Sum(x => x.LineTotal)
            })
            .ToListAsync(cancellationToken);

        if (allSkuTotals.Count == 0)
        {
            return Array.Empty<TopSellingProductItem>();
        }

        var allSkuIds = allSkuTotals.Select(x => x.SkuId).ToList();
        var allSkus = await _context.Skus.AsNoTracking()
            .Include(s => s.Product)
            .Where(s => allSkuIds.Contains(s.Id))
            .ToDictionaryAsync(s => s.Id, cancellationToken);

        return allSkuTotals
            .GroupBy(x =>
            {
                allSkus.TryGetValue(x.SkuId, out var sku);
                return !string.IsNullOrWhiteSpace(sku?.SkuCode)
                    ? sku.SkuCode.Trim().ToUpperInvariant()
                    : x.SkuId.ToString("N");
            })
            .Select(g =>
            {
                var representative = g
                    .OrderByDescending(x => x.QuantitySold)
                    .ThenByDescending(x => x.TotalRevenue)
                    .First();
                allSkus.TryGetValue(representative.SkuId, out var sku);
                return new TopSellingProductItem(
                    SkuId: representative.SkuId,
                    SkuCode: sku?.SkuCode ?? string.Empty,
                    ProductName: sku?.Product?.Name ?? string.Empty,
                    QuantitySold: g.Sum(x => x.QuantitySold),
                    TotalRevenue: g.Sum(x => x.TotalRevenue));
            })
            .OrderByDescending(x => x.QuantitySold)
            .ThenByDescending(x => x.TotalRevenue)
            .ThenBy(x => x.SkuCode, StringComparer.OrdinalIgnoreCase)
            .Take(takeCount)
            .ToList();
    }

    public async Task<InventoryReportResponse> GetInventoryReportAsync(
        Guid? storeId,
        Guid? categoryId,
        CancellationToken cancellationToken = default)
    {
        var query = _context.StockEntries.AsNoTracking()
            .Include(se => se.Sku)
                .ThenInclude(s => s.Product)
                    .ThenInclude(p => p.Category)
            .AsQueryable();

        if (storeId.HasValue)
        {
            query = query.Where(se => se.StoreId == storeId.Value);
        }

        if (categoryId.HasValue)
        {
            query = query.Where(se => se.Sku.Product.CategoryId == categoryId.Value);
        }

        var entries = await query.ToListAsync(cancellationToken);

        List<InventoryReportItem> items;
        int outOfStockCount;
        int lowStockCount;

        if (storeId.HasValue)
        {
            items = entries
                .Select(e =>
                {
                    var costPrice = e.AverageCost > 0 ? e.AverageCost : (e.Sku?.CostPrice ?? 0);
                    var stockValue = e.QtyOnHand * costPrice;

                    return new InventoryReportItem(
                        SkuId: e.SkuId,
                        SkuCode: e.Sku?.SkuCode ?? string.Empty,
                        ProductName: e.Sku?.Product?.Name ?? string.Empty,
                        CategoryName: e.Sku?.Product?.Category?.Name ?? string.Empty,
                        QtyOnHand: e.QtyOnHand,
                        CostPrice: costPrice,
                        StockValue: stockValue);
                })
                .OrderBy(i => i.ProductName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(i => i.SkuCode, StringComparer.OrdinalIgnoreCase)
                .ToList();

            outOfStockCount = entries.Count(e => e.QtyOnHand <= 0);
            lowStockCount = entries.Count(e => e.QtyOnHand > 0 && e.QtyOnHand <= e.MinStock);
        }
        else
        {
            // Chain-wide ("Tất cả chi nhánh"): each branch owns a separate Sku row with the same SkuCode.
            // Group by normalized SkuCode (fallback to SkuId) so products are aggregated across branches
            // instead of appearing duplicated once per branch.
            var aggregated = entries
                .GroupBy(e => !string.IsNullOrWhiteSpace(e.Sku?.SkuCode)
                    ? e.Sku!.SkuCode.Trim().ToUpperInvariant()
                    : e.SkuId.ToString("N"))
                .Select(g =>
                {
                    var first = g
                        .OrderByDescending(x => x.QtyOnHand)
                        .ThenBy(x => x.SkuId)
                        .First();
                    var qtyOnHand = g.Sum(x => x.QtyOnHand);
                    var stockValue = g.Sum(x => x.QtyOnHand * (x.AverageCost > 0 ? x.AverageCost : (x.Sku?.CostPrice ?? 0)));
                    var costPrice = qtyOnHand > 0
                        ? Math.Round(stockValue / qtyOnHand, 2)
                        : (first.AverageCost > 0 ? first.AverageCost : (first.Sku?.CostPrice ?? 0));
                    var minStock = g.Sum(x => x.MinStock);

                    return new
                    {
                        Item = new InventoryReportItem(
                            SkuId: first.SkuId,
                            SkuCode: first.Sku?.SkuCode ?? string.Empty,
                            ProductName: first.Sku?.Product?.Name ?? string.Empty,
                            CategoryName: first.Sku?.Product?.Category?.Name ?? string.Empty,
                            QtyOnHand: qtyOnHand,
                            CostPrice: costPrice,
                            StockValue: stockValue),
                        MinStock = minStock
                    };
                })
                .OrderByDescending(x => x.Item.StockValue)
                .ThenBy(x => x.Item.ProductName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(x => x.Item.SkuCode, StringComparer.OrdinalIgnoreCase)
                .ToList();

            items = aggregated.Select(x => x.Item).ToList();
            outOfStockCount = aggregated.Count(x => x.Item.QtyOnHand <= 0);
            lowStockCount = aggregated.Count(x => x.Item.QtyOnHand > 0 && x.Item.QtyOnHand <= x.MinStock);
        }

        var totalSkus = items.Count;
        var totalStockValue = items.Sum(i => i.StockValue);

        return new InventoryReportResponse(
            TotalSkus: totalSkus,
            TotalStockValue: totalStockValue,
            OutOfStockCount: outOfStockCount,
            LowStockCount: lowStockCount,
            Items: items);
    }

    public async Task<IReadOnlyList<SlowMovingItemResponse>> GetSlowMovingItemsAsync(
        int days,
        Guid? storeId = null,
        CancellationToken cancellationToken = default)
    {
        var daysThreshold = days > 0 ? days : 30;
        var nowUtc = DateTime.UtcNow;

        var stockQuery = _context.StockEntries.AsNoTracking()
            .Include(se => se.Sku)
                .ThenInclude(s => s.Product)
            .Where(se => se.QtyOnHand > 0);

        if (storeId.HasValue)
        {
            stockQuery = stockQuery.Where(se => se.StoreId == storeId.Value);
        }

        var stockEntries = await stockQuery.ToListAsync(cancellationToken);
        if (!stockEntries.Any())
        {
            return Array.Empty<SlowMovingItemResponse>();
        }

        var skuIds = stockEntries.Select(e => e.SkuId).Distinct().ToList();

        var lastSales = await _context.OrderItems.AsNoTracking()
            .Where(oi => skuIds.Contains(oi.SkuId) && oi.Order.PaidAt != null && oi.Order.Status == OrderStatus.Paid
                && (!storeId.HasValue || oi.Order.StoreId == storeId.Value))
            .GroupBy(oi => oi.SkuId)
            .Select(g => new
            {
                SkuId = g.Key,
                LastSoldAt = g.Max(oi => oi.Order.PaidAt)
            })
            .ToDictionaryAsync(x => x.SkuId, x => x.LastSoldAt, cancellationToken);

        var groupedStock = stockEntries
            .GroupBy(e => storeId.HasValue
                ? e.SkuId.ToString("N")
                : (!string.IsNullOrWhiteSpace(e.Sku?.SkuCode)
                    ? e.Sku!.SkuCode.Trim().ToUpperInvariant()
                    : e.SkuId.ToString("N")))
            .Select(g =>
            {
                var first = g.OrderByDescending(x => x.QtyOnHand).First();
                DateTime? groupLastSoldAt = g
                    .Select(x => lastSales.TryGetValue(x.SkuId, out var soldAt) ? soldAt : (DateTime?)null)
                    .Where(dt => dt.HasValue)
                    .Max();
                return new
                {
                    SkuId = first.SkuId,
                    SkuCode = first.Sku?.SkuCode ?? string.Empty,
                    ProductName = first.Sku?.Product?.Name ?? string.Empty,
                    QtyOnHand = g.Sum(x => x.QtyOnHand),
                    SkuCreatedAt = g.Min(x => x.Sku?.CreatedAt ?? nowUtc),
                    LastSoldAt = groupLastSoldAt
                };
            })
            .ToList();

        var slowMovingItems = new List<SlowMovingItemResponse>();

        foreach (var entry in groupedStock)
        {
            var lastSoldAt = entry.LastSoldAt;

            int daysWithoutSale;
            if (lastSoldAt.HasValue)
            {
                daysWithoutSale = Math.Max(0, (int)(nowUtc - lastSoldAt.Value).TotalDays);
            }
            else
            {
                // Never sold: calculate actual days since SKU creation (do not inflate new SKUs to threshold)
                daysWithoutSale = Math.Max(0, (int)(nowUtc - entry.SkuCreatedAt).TotalDays);
            }

            if (daysWithoutSale >= daysThreshold)
            {
                slowMovingItems.Add(new SlowMovingItemResponse(
                    SkuId: entry.SkuId,
                    SkuCode: entry.SkuCode,
                    ProductName: entry.ProductName,
                    QtyOnHand: entry.QtyOnHand,
                    DaysWithoutSale: daysWithoutSale,
                    LastSoldAt: lastSoldAt.HasValue ? new DateTimeOffset(DateTime.SpecifyKind(lastSoldAt.Value, DateTimeKind.Utc), TimeSpan.Zero) : null
                ));
            }
        }

        return slowMovingItems
            .OrderByDescending(x => x.DaysWithoutSale)
            .ToList();
    }

    public async Task<ShiftReportResponse?> GetShiftReportAsync(
        Guid shiftId,
        CancellationToken cancellationToken = default)
    {
        var shift = await _context.Shifts.AsNoTracking()
            .Include(s => s.Employee)
            .Include(s => s.Register)
            .FirstOrDefaultAsync(s => s.Id == shiftId, cancellationToken);

        if (shift is null)
        {
            return null;
        }

        var sales = await _shiftRepository.GetShiftSalesAsync(shiftId, cancellationToken);
        var expectedCash = shift.OpeningCash + sales.CashSales - sales.Refunds;
        decimal? difference = shift.ActualCash.HasValue ? shift.ActualCash.Value - expectedCash : null;

        var shiftSummary = new ShiftSummaryResponse(
            ShiftId: shift.Id,
            RegisterId: shift.RegisterId,
            RegisterName: shift.Register?.Name ?? "Quầy",
            EmployeeId: shift.EmployeeId,
            EmployeeName: shift.Employee?.Name ?? string.Empty,
            OpeningCash: shift.OpeningCash,
            TotalCashSales: sales.CashSales,
            TotalCardSales: sales.CardSales,
            TotalQrSales: sales.QrSales,
            TotalRefunds: sales.Refunds,
            ExpectedCash: expectedCash,
            ActualCash: shift.ActualCash,
            Difference: difference,
            OrderCount: sales.OrderCount,
            OpenedAt: new DateTimeOffset(shift.OpenedAt, TimeSpan.Zero),
            ClosedAt: shift.ClosedAt.HasValue ? new DateTimeOffset(shift.ClosedAt.Value, TimeSpan.Zero) : null);

        var orders = await _context.Orders.AsNoTracking()
            .Include(o => o.Customer)
            .Include(o => o.Items)
            .Where(o => o.ShiftId == shiftId)
            .OrderByDescending(o => o.CreatedAt)
            .ToListAsync(cancellationToken);

        var orderSummaries = orders
            .Select(o => new OrderSummaryResponse(
                Id: o.Id,
                StoreId: o.StoreId,
                ShiftId: o.ShiftId,
                CustomerId: o.CustomerId,
                CustomerName: o.Customer?.Name,
                CustomerPhone: o.Customer?.Phone,
                Status: o.Status.ToString(),
                CurrencyCode: o.CurrencyCode,
                GrandTotal: o.GrandTotal,
                TotalItems: o.Items.Count,
                CreatedAt: new DateTimeOffset(o.CreatedAt, TimeSpan.Zero),
                PaidAt: o.PaidAt.HasValue ? new DateTimeOffset(o.PaidAt.Value, TimeSpan.Zero) : null))
            .ToList();

        return new ShiftReportResponse(shiftSummary, orderSummaries);
    }

    public async Task<DashboardSummaryResponse> GetDashboardSummaryAsync(
        Guid? storeId,
        int days = 7,
        CancellationToken cancellationToken = default)
    {
        var chartDays = Math.Clamp(days <= 0 ? 7 : days, 1, 90);
        var nowUtc = DateTime.UtcNow;
        // Store-local calendar days are used for the dashboard. A chain-wide view
        // uses the system's Vietnam timezone as the common reporting calendar.
        var (timezone, ianaId) = await ResolveStoreTimeZoneAsync(storeId, cancellationToken);
        var todayLocal = TimeZoneInfo.ConvertTimeFromUtc(nowUtc, timezone).Date;
        var chartStartLocal = todayLocal.AddDays(-(chartDays - 1));
        var fetchStartUtc = TimeZoneInfo.ConvertTimeToUtc(chartStartLocal.AddDays(-1), timezone);
        var tomorrowStartUtc = TimeZoneInfo.ConvertTimeToUtc(todayLocal.AddDays(1), timezone);
        var sql = """
            SELECT ((paid_at AT TIME ZONE {0})::date)::timestamp AS "Day",
                   COALESCE(SUM(grand_total), 0)::numeric AS "Revenue",
                   COUNT(*)::integer AS "OrderCount"
            FROM orders
            WHERE paid_at IS NOT NULL AND status = 'Paid'
              AND paid_at >= {2} AND paid_at < {3}
              AND ({1}::uuid IS NULL OR store_id = {1}::uuid)
            GROUP BY ((paid_at AT TIME ZONE {0})::date)::timestamp
            """;
        var dailyQuery = _context.Database.SqlQueryRaw<DashboardDailyAggregate>(
            sql, ianaId, (object?)storeId, fetchStartUtc, tomorrowStartUtc);
        var dailyRows = await dailyQuery.ToListAsync(cancellationToken);
        var dailyByDate = dailyRows.ToDictionary(x => DateOnly.FromDateTime(x.Day), x => x);
        var todayDate = DateOnly.FromDateTime(todayLocal);
        var yesterdayDate = todayDate.AddDays(-1);
        dailyByDate.TryGetValue(todayDate, out var todayAggregate);
        dailyByDate.TryGetValue(yesterdayDate, out var yesterdayAggregate);
        var todayRevenue = todayAggregate?.Revenue ?? 0m;
        var todayOrderCount = todayAggregate?.OrderCount ?? 0;
        var avgOrderValue = todayOrderCount > 0 ? Math.Round(todayRevenue / todayOrderCount, 2) : 0m;
        var yesterdayRevenue = yesterdayAggregate?.Revenue ?? 0m;

        decimal growthPercentage;
        if (yesterdayRevenue == 0m)
        {
            growthPercentage = todayRevenue > 0m ? 100m : 0m;
        }
        else
        {
            growthPercentage = Math.Round(((todayRevenue - yesterdayRevenue) / yesterdayRevenue) * 100m, 2);
        }

        // 3. Dynamic revenue chart (hourly buckets when days == 1 "Hôm nay", daily otherwise)
        List<DailyRevenueChartItem> chartItems;
        if (chartDays == 1)
        {
            var todayStartUtc = TimeZoneInfo.ConvertTimeToUtc(todayLocal, timezone);
            var hourlySql = """
                SELECT EXTRACT(HOUR FROM (paid_at AT TIME ZONE {0}))::integer AS "Hour",
                       COALESCE(SUM(grand_total), 0)::numeric AS "Revenue",
                       COUNT(*)::integer AS "OrderCount"
                FROM orders
                WHERE paid_at IS NOT NULL AND status = 'Paid'
                  AND paid_at >= {2} AND paid_at < {3}
                  AND ({1}::uuid IS NULL OR store_id = {1}::uuid)
                GROUP BY EXTRACT(HOUR FROM (paid_at AT TIME ZONE {0}))::integer
                """;
            var hourlyRows = await _context.Database.SqlQueryRaw<DashboardHourlyAggregate>(
                hourlySql, ianaId, (object?)storeId, todayStartUtc, tomorrowStartUtc)
                .ToListAsync(cancellationToken);
            var byHour = hourlyRows.ToDictionary(x => x.Hour, x => x);

            chartItems = new List<DailyRevenueChartItem>(24);
            for (int hour = 0; hour < 24; hour++)
            {
                byHour.TryGetValue(hour, out var agg);
                chartItems.Add(new DailyRevenueChartItem(
                    Date: todayDate,
                    Revenue: agg?.Revenue ?? 0m,
                    OrderCount: agg?.OrderCount ?? 0,
                    Label: $"{hour:00}:00"));
            }
        }
        else
        {
            chartItems = new List<DailyRevenueChartItem>(chartDays);
            for (int i = chartDays - 1; i >= 0; i--)
            {
                var date = DateOnly.FromDateTime(todayLocal.AddDays(-i));
                dailyByDate.TryGetValue(date, out var dayAggregate);
                chartItems.Add(new DailyRevenueChartItem(
                    Date: date,
                    Revenue: dayAggregate?.Revenue ?? 0m,
                    OrderCount: dayAggregate?.OrderCount ?? 0,
                    Label: date.ToString("dd/MM")));
            }
        }

        // 4. Top 5 selling products (last 30 days)
        var topSelling = await GetTopSellingAsync(
            from: new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(todayLocal.AddDays(-29), timezone), TimeSpan.Zero),
            to: new DateTimeOffset(nowUtc, TimeSpan.Zero),
            limit: 5,
            storeId: storeId,
            cancellationToken: cancellationToken);

        // 5. Dashboard alerts
        var stockEntriesQuery = _context.StockEntries.AsNoTracking().AsQueryable();
        var batchesQuery = _context.StockBatches.AsNoTracking().Where(b => b.Qty > 0 && b.ExpiryDate != null);
        var stockTakesQuery = _context.StockTakes.AsNoTracking().AsQueryable();

        if (storeId.HasValue)
        {
            stockEntriesQuery = stockEntriesQuery.Where(se => se.StoreId == storeId.Value);
            batchesQuery = batchesQuery.Where(b => b.StoreId == storeId.Value);
            stockTakesQuery = stockTakesQuery.Where(st => st.StoreId == storeId.Value);
        }

        var lowStockCount = await stockEntriesQuery.CountAsync(se => se.QtyOnHand <= se.MinStock, cancellationToken);

        var thirtyDaysFromNow = DateOnly.FromDateTime(todayLocal.AddDays(30));
        var todayDateOnly = DateOnly.FromDateTime(todayLocal);
        var expiringSoonCount = await batchesQuery.CountAsync(b => b.ExpiryDate <= thirtyDaysFromNow && b.ExpiryDate >= todayDateOnly, cancellationToken);

        var pendingStockTakeCount = await stockTakesQuery.CountAsync(st => st.Status == StockTakeStatus.Pending, cancellationToken);

        var alerts = new DashboardAlerts(
            LowStockItemCount: lowStockCount,
            ExpiringSoonBatchCount: expiringSoonCount,
            PendingStockTakeCount: pendingStockTakeCount);

        return new DashboardSummaryResponse(
            TodayRevenue: todayRevenue,
            TodayOrders: todayOrderCount,
            AverageOrderValue: avgOrderValue,
            RevenueGrowthPercentage: growthPercentage,
            RevenueChart: chartItems,
            TopSellingProducts: topSelling,
            Alerts: alerts);
    }

    private async Task<(TimeZoneInfo TimeZone, string IanaId)> ResolveStoreTimeZoneAsync(
        Guid? storeId,
        CancellationToken cancellationToken)
    {
        var configuredId = storeId.HasValue
            ? await _context.Stores.AsNoTracking()
                .Where(s => s.Id == storeId.Value)
                .Select(s => s.Timezone)
                .FirstOrDefaultAsync(cancellationToken)
            : "Asia/Ho_Chi_Minh";

        var candidate = string.IsNullOrWhiteSpace(configuredId) ? "Asia/Ho_Chi_Minh" : configuredId.Trim();
        TimeZoneInfo timezone;
        try
        {
            timezone = TimeZoneInfo.FindSystemTimeZoneById(candidate);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            timezone = TimeZoneInfo.CreateCustomTimeZone(
                "Asia/Ho_Chi_Minh",
                TimeSpan.FromHours(7),
                "Indochina Time",
                "Indochina Time");
        }

        var ianaId = TimeZoneInfo.TryConvertWindowsIdToIanaId(timezone.Id, out var converted)
            ? converted
            : timezone.Id;

        if (string.IsNullOrWhiteSpace(ianaId) || ianaId.Contains(' '))
        {
            ianaId = "Asia/Ho_Chi_Minh";
        }

        return (timezone, ianaId);
    }
}
