using FluentAssertions;
using POS.Domain.Inventory.Stock;
using POS.Domain.Orders;
using POS.Infrastructure.Persistence.Repositories;
using POS.Infrastructure.Tests.Stores;
using POS.Infrastructure.Tests.Support;

namespace POS.Infrastructure.Tests.Repositories;

public sealed class ReportRepositoryTests
{
    [PostgresFact]
    public async Task GetRevenueReportAsync_ShouldAggregateMetricsAndGroupByDate()
    {
        await using var f = await PostgresRepositoryFixture.CreateAsync();
        await using var db = f.Db();
        var repo = new ReportRepository(db, new ShiftRepository(db));
        var day = new DateTime(2026, 10, 10, 10, 0, 0, DateTimeKind.Utc);
        var sku = f.AddSku(db, "REVENUE", "Product", 100000);
        f.PaidOrder(db, sku, 1, day, 10000, 10);
        f.PaidOrder(db, sku, 2, day.AddHours(2), 20000, 10);
        f.PaidOrder(db, sku, 3, day.AddDays(1), 0, 10);
        // A cancelled order and an unpaid draft must not contribute to revenue.
        var cancelled = Order.CreateDraft(f.Store.Id, f.Shift.Id, f.Employee.Id);
        cancelled.AddOrUpdateItem(sku, 5);
        typeof(Order).GetProperty(nameof(Order.Status))!.SetValue(cancelled, POS.Domain.Orders.Enums.OrderStatus.Cancelled);
        typeof(Order).GetProperty(nameof(Order.PaidAt))!.SetValue(cancelled, day.AddDays(1));
        db.Orders.AddRange(cancelled, Order.CreateDraft(f.Store.Id, f.Shift.Id, f.Employee.Id));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var result = await repo.GetRevenueReportAsync(new DateTimeOffset(day.AddDays(-1)),
            new DateTimeOffset(day.AddDays(2)), f.Store.Id, f.Employee.Id);
        result.TotalOrders.Should().Be(3);
        result.TotalRevenue.Should().Be(600000);
        result.TotalDiscount.Should().Be(30000);
        result.TotalTax.Should().Be(57000);
        result.NetRevenue.Should().Be(627000);
        result.Periods.Should().HaveCount(2);
        var first = result.Periods.Single(p => p.Period == "2026-10-10");
        first.OrderCount.Should().Be(2); first.Revenue.Should().Be(300000); first.NetRevenue.Should().Be(297000);
        result.Periods.Single(p => p.Period == "2026-10-11").NetRevenue.Should().Be(330000);
    }
    [PostgresFact]
    public async Task GetInventoryReportAsync_ShouldCalculateMetricsCorrectly()
    {
        await using var f = await PostgresRepositoryFixture.CreateAsync();
        await using var db = f.Db();
        var sku1 = f.AddSku(db, "PEPSI", "Pepsi", 10000, 7000);
        var sku2 = f.AddSku(db, "COCA", "Coca", 10000, 6000);
        var first = new StockEntry(f.Store.Id, sku1.Id, 0, minStock: 5);
        first.IncreaseStock(10, 7000);
        var second = new StockEntry(f.Store.Id, sku2.Id, 0, minStock: 5);
        second.IncreaseStock(3, 6000);
        db.StockEntries.AddRange(first, second); await db.SaveChangesAsync(); db.ChangeTracker.Clear();
        var result = await new ReportRepository(db, new ShiftRepository(db)).GetInventoryReportAsync(f.Store.Id, f.Category.Id);
        result.TotalSkus.Should().Be(2); result.OutOfStockCount.Should().Be(0); result.LowStockCount.Should().Be(1);
        result.TotalStockValue.Should().Be(88000); result.Items.Should().HaveCount(2);
    }
    [PostgresFact]
    public async Task GetSlowMovingItemsAsync_ShouldIdentifyItemsWithoutRecentSales()
    {
        await using var f = await PostgresRepositoryFixture.CreateAsync();
        await using var db = f.Db();
        var active = f.AddSku(db, "ACTIVE", "Active", 50000);
        var slow = f.AddSku(db, "SLOW", "Slow", 50000);
        db.StockEntries.AddRange(new StockEntry(f.Store.Id, active.Id, 10), new StockEntry(f.Store.Id, slow.Id, 20));
        f.PaidOrder(db, active, 1, DateTime.UtcNow.AddDays(-1));
        f.PaidOrder(db, slow, 1, DateTime.UtcNow.AddDays(-45));
        await db.SaveChangesAsync(); db.ChangeTracker.Clear();
        var result = await new ReportRepository(db, new ShiftRepository(db)).GetSlowMovingItemsAsync(30, f.Store.Id);
        var item = result.Should().ContainSingle().Subject;
        item.SkuCode.Should().Be("SLOW"); item.DaysWithoutSale.Should().BeGreaterThanOrEqualTo(44);
    }

    [PostgresFact]
    public async Task GetRevenueReportAsync_ShouldGroupOrdersByStoreLocalDate()
    {
        await using var f = await PostgresRepositoryFixture.CreateAsync();
        await using var db = f.Db();
        var repo = new ReportRepository(db, new ShiftRepository(db));
        var sku = f.AddSku(db, "TZ01", "Late Night Item", 50000);
        // 2026-10-10 23:00 UTC == 2026-10-11 06:00 Asia/Ho_Chi_Minh (+07:00)
        var utcPaidAt = new DateTime(2026, 10, 10, 23, 0, 0, DateTimeKind.Utc);
        f.PaidOrder(db, sku, 1, utcPaidAt);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var result = await repo.GetRevenueReportAsync(
            new DateTimeOffset(2026, 10, 10, 0, 0, 0, TimeSpan.FromHours(7)),
            new DateTimeOffset(2026, 10, 11, 23, 59, 59, TimeSpan.FromHours(7)),
            f.Store.Id,
            null);

        result.TotalOrders.Should().Be(1);
        result.Periods.Should().ContainSingle().Which.Period.Should().Be("2026-10-11");
    }

    [PostgresFact]
    public async Task GetSlowMovingItemsAsync_ShouldNotFlagNewlyCreatedUnsoldSku()
    {
        await using var f = await PostgresRepositoryFixture.CreateAsync();
        await using var db = f.Db();
        var fresh = f.AddSku(db, "NEW01", "Fresh Product", 25000);
        db.StockEntries.Add(new StockEntry(f.Store.Id, fresh.Id, 15));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var result = await new ReportRepository(db, new ShiftRepository(db)).GetSlowMovingItemsAsync(30, f.Store.Id);

        result.Should().BeEmpty();
    }

    [PostgresFact]
    public async Task GetInventoryReportAsync_ChainWide_ShouldAggregateDuplicateSkusAcrossStores()
    {
        await using var f = await PostgresRepositoryFixture.CreateAsync();
        await using var db = f.Db();
        var sku = f.AddSku(db, "CHAIN01", "Shared Item", 20000, 10000);
        var entry1 = new StockEntry(f.Store.Id, sku.Id, 0, minStock: 5);
        entry1.IncreaseStock(10, 10000);
        var entry2 = new StockEntry(f.OtherStore.Id, sku.Id, 0, minStock: 5);
        entry2.IncreaseStock(6, 12000);
        db.StockEntries.AddRange(entry1, entry2);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var result = await new ReportRepository(db, new ShiftRepository(db)).GetInventoryReportAsync(null, null);

        result.TotalSkus.Should().Be(1);
        var item = result.Items.Should().ContainSingle().Subject;
        item.QtyOnHand.Should().Be(16);
        item.StockValue.Should().Be(172000);
    }
}
