using Microsoft.EntityFrameworkCore;
using POS.Application.Abstractions.Persistence;
using POS.Domain.Inventory.Stock;

namespace POS.Infrastructure.Persistence.Repositories;

public class StockEntryRepository(AppDbContext dbContext) : IStockEntryRepository
{
    public async Task<StockEntry?> GetBySkuAndStoreAsync(
        Guid skuId, Guid storeId, CancellationToken cancellationToken = default)
    {
        return await dbContext.StockEntries
            .Include(e => e.Sku).ThenInclude(s => s.Product)
            .FirstOrDefaultAsync(s => s.SkuId == skuId && s.StoreId == storeId, cancellationToken);
    }

    public async Task<Dictionary<Guid, StockEntry>> GetBySkuIdsAsync(
        IEnumerable<Guid> skuIds, Guid storeId, CancellationToken cancellationToken = default)
    {
        var skuIdList = skuIds.Distinct().ToList();
        var list = await dbContext.StockEntries
            .Where(s => s.StoreId == storeId && skuIdList.Contains(s.SkuId))
            .ToListAsync(cancellationToken);
        return list.ToDictionary(e => e.SkuId);
    }

    public async Task<(List<StockEntry> Items, int TotalCount)> GetPagedAsync(
        Guid? storeId,
        Guid? skuId,
        Guid? categoryId,
        string? search,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default,
        bool onlyAlerts = false)
    {
        pageNumber = Math.Max(1, pageNumber);
        pageSize = Math.Min(100, Math.Max(1, pageSize));

        var query = dbContext.StockEntries
            .AsNoTracking()
            .Include(e => e.Sku).ThenInclude(s => s.Product)
            .AsQueryable();

        if (storeId.HasValue)
            query = query.Where(e => e.StoreId == storeId.Value);

        if (skuId.HasValue)
            query = query.Where(e => e.SkuId == skuId.Value);

        if (categoryId.HasValue)
            query = query.Where(e => e.Sku.Product.CategoryId == categoryId.Value);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(e =>
                e.Sku.SkuCode.ToLower().Contains(term) ||
                e.Sku.Product.Name.ToLower().Contains(term) ||
                (e.Sku.Barcode != null && e.Sku.Barcode.ToLower().Contains(term)));
        }

        if (onlyAlerts)
        {
            var expiryThreshold = await GetStoreLocalDateAsync(storeId, cancellationToken);
            var nearThreshold = expiryThreshold.AddDays(30);
            query = query.Where(e =>
                e.QtyOnHand <= e.MinStock ||
                dbContext.StockBatches.Any(b =>
                    b.StoreId == e.StoreId &&
                    b.SkuId == e.SkuId &&
                    b.Qty > 0 &&
                    b.ExpiryDate.HasValue &&
                    b.ExpiryDate.Value <= nearThreshold));
        }

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderBy(e => e.Sku.Product.Name)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, total);
    }

    public async Task<(List<StockEntry> Items, int TotalCount, HashSet<Guid> NearExpirySkuIds)> GetAlertsAsync(
        Guid? storeId,
        int nearExpiryDays,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        pageNumber = Math.Max(1, pageNumber);
        pageSize = Math.Min(100, Math.Max(1, pageSize));

        var todayLocal = await GetStoreLocalDateAsync(storeId, cancellationToken);
        var expiryThreshold = todayLocal.AddDays(nearExpiryDays);

        // Lấy SKU IDs của lô gần hết hạn (hỗ trợ nearExpiryDays = 0)
        var batchesQuery = dbContext.StockBatches
            .AsNoTracking()
            .Where(b => b.Qty > 0
                        && b.ExpiryDate.HasValue
                        && b.ExpiryDate.Value <= expiryThreshold);

        if (storeId.HasValue)
            batchesQuery = batchesQuery.Where(b => b.StoreId == storeId.Value);

        var nearExpirySkuIds = (await batchesQuery
            .Select(b => b.SkuId)
            .Distinct()
            .ToListAsync(cancellationToken))
            .ToHashSet();

        var query = dbContext.StockEntries
            .AsNoTracking()
            .Include(e => e.Sku).ThenInclude(s => s.Product)
            .Where(e => e.QtyOnHand <= e.MinStock || nearExpirySkuIds.Contains(e.SkuId));

        if (storeId.HasValue)
            query = query.Where(e => e.StoreId == storeId.Value);

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderBy(e => e.Sku.Product.Name)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, total, nearExpirySkuIds);
    }

    public async Task<(List<StockBatch> Items, int TotalCount)> GetBatchesAsync(
        Guid? storeId,
        Guid? skuId,
        DateOnly? expiryBefore,
        int pageNumber,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        pageNumber = Math.Max(1, pageNumber);
        pageSize = Math.Min(100, Math.Max(1, pageSize));

        var query = dbContext.StockBatches
            .AsNoTracking()
            .Include(b => b.Sku).ThenInclude(s => s.Product)
            .Where(b => b.Qty > 0) // filter results to batches with quantity greater than zero
            .AsQueryable();

        if (storeId.HasValue)
            query = query.Where(b => b.StoreId == storeId.Value);

        if (skuId.HasValue)
            query = query.Where(b => b.SkuId == skuId.Value);

        if (expiryBefore.HasValue)
            query = query.Where(b => b.ExpiryDate.HasValue && b.ExpiryDate.Value <= expiryBefore.Value);

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderBy(b => b.ExpiryDate)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, total);
    }

    public async Task AddAsync(StockEntry entry, CancellationToken cancellationToken = default)
    {
        await dbContext.StockEntries.AddAsync(entry, cancellationToken);
    }

    public async Task DeductStockAsync(
        Guid skuId, Guid storeId, decimal qty, CancellationToken cancellationToken = default)
    {
        // Dùng raw SQL để deduct atomic, tránh lost-update và đảm bảo không âm kho
        var affected = await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""UPDATE stock_entries SET qty_on_hand = qty_on_hand - {qty}, last_updated = NOW() WHERE sku_id = {skuId} AND store_id = {storeId} AND qty_on_hand >= {qty}""",
            cancellationToken);

        if (affected == 0)
        {
            throw new InvalidOperationException($"Tồn kho không đủ hoặc chưa khởi tạo cho SKU {skuId} tại cửa hàng {storeId}.");
        }
    }

    public async Task DeductStockWithBatchesAsync(
        Guid skuId, Guid storeId, decimal qty, CancellationToken cancellationToken = default)
    {
        // 1. Trừ tổng tồn kho atomic trong stock_entries
        await DeductStockAsync(skuId, storeId, qty, cancellationToken);

        // 2. Lấy danh sách các Lô còn tồn CHƯA HẾT HẠN theo thứ tự ưu tiên FEFO (hạn dùng sớm nhất -> ngày nhập sớm nhất)
        var todayLocal = await GetStoreLocalDateAsync(storeId, cancellationToken);
        var batches = await dbContext.StockBatches
            .Where(b => b.StoreId == storeId
                        && b.SkuId == skuId
                        && b.Qty > 0
                        && (!b.ExpiryDate.HasValue || b.ExpiryDate.Value >= todayLocal))
            .OrderBy(b => b.ExpiryDate == null ? 1 : 0)
            .ThenBy(b => b.ExpiryDate)
            .ThenBy(b => b.ReceivedAt)
            .ToListAsync(cancellationToken);

        var remaining = qty;
        foreach (var batch in batches)
        {
            if (remaining <= 0) break;
            var deductAmount = Math.Min(batch.Qty, remaining);
            batch.DeductQty(deductAmount);
            remaining -= deductAmount;
        }
    }

    public async Task DeductBatchesOnlyAsync(
        Guid skuId, Guid storeId, decimal qty, CancellationToken cancellationToken = default)
    {
        // Xuất hủy không chỉ định lô: ưu tiên trừ các lô hết hạn / cận hạn sớm nhất trước
        var batches = await dbContext.StockBatches
            .Where(b => b.StoreId == storeId && b.SkuId == skuId && b.Qty > 0)
            .OrderBy(b => b.ExpiryDate == null ? 1 : 0)
            .ThenBy(b => b.ExpiryDate)
            .ThenBy(b => b.ReceivedAt)
            .ToListAsync(cancellationToken);

        var remaining = qty;
        foreach (var batch in batches)
        {
            if (remaining <= 0) break;
            var deductAmount = Math.Min(batch.Qty, remaining);
            batch.DeductQty(deductAmount);
            remaining -= deductAmount;
        }
    }

    public async Task ReconcileBatchesOnAdjustAsync(
        Guid skuId, Guid storeId, decimal targetQty, CancellationToken cancellationToken = default)
    {
        var batches = await dbContext.StockBatches
            .Where(b => b.StoreId == storeId && b.SkuId == skuId && b.Qty > 0)
            .OrderBy(b => b.ExpiryDate == null ? 1 : 0)
            .ThenBy(b => b.ExpiryDate)
            .ThenBy(b => b.ReceivedAt)
            .ToListAsync(cancellationToken);

        var currentBatchSum = batches.Sum(b => b.Qty);
        if (currentBatchSum > targetQty)
        {
            var excess = currentBatchSum - targetQty;
            foreach (var batch in batches)
            {
                if (excess <= 0) break;
                var deductAmount = Math.Min(batch.Qty, excess);
                batch.DeductQty(deductAmount);
                excess -= deductAmount;
            }
        }
        else if (currentBatchSum < targetQty)
        {
            var surplus = targetQty - currentBatchSum;
            var newestBatch = batches.OrderByDescending(b => b.ReceivedAt).FirstOrDefault();
            if (newestBatch is not null)
            {
                newestBatch.AddQty(surplus);
            }
            else
            {
                var adjBatchNo = $"ADJ-{DateTime.UtcNow:yyyyMMdd}-{skuId.ToString("N")[..6].ToUpperInvariant()}";
                var existingAdj = await dbContext.StockBatches
                    .FirstOrDefaultAsync(b => b.StoreId == storeId && b.SkuId == skuId && b.BatchNo == adjBatchNo, cancellationToken);
                if (existingAdj is not null)
                {
                    existingAdj.AddQty(surplus);
                }
                else
                {
                    await dbContext.StockBatches.AddAsync(
                        new StockBatch(storeId, skuId, adjBatchNo, surplus), cancellationToken);
                }
            }
        }
    }

    public async Task<decimal> GetSellableQtyAsync(
        Guid skuId, Guid storeId, CancellationToken cancellationToken = default)
    {
        var entryQty = await dbContext.StockEntries
            .AsNoTracking()
            .Where(e => e.StoreId == storeId && e.SkuId == skuId)
            .Select(e => (decimal?)e.QtyOnHand)
            .FirstOrDefaultAsync(cancellationToken);

        if (!entryQty.HasValue || entryQty.Value <= 0)
            return 0m;

        var todayLocal = await GetStoreLocalDateAsync(storeId, cancellationToken);
        var activeBatches = await dbContext.StockBatches
            .AsNoTracking()
            .Where(b => b.StoreId == storeId && b.SkuId == skuId && b.Qty > 0)
            .Select(b => new { b.Qty, b.ExpiryDate })
            .ToListAsync(cancellationToken);

        if (activeBatches.Count == 0)
            return entryQty.Value;

        var expiredQty = activeBatches
            .Where(b => b.ExpiryDate.HasValue && b.ExpiryDate.Value < todayLocal)
            .Sum(b => b.Qty);

        return Math.Max(0m, entryQty.Value - expiredQty);
    }

    public async Task<decimal> GetExpiredBatchQtyAsync(
        Guid skuId, Guid storeId, CancellationToken cancellationToken = default)
    {
        var todayLocal = await GetStoreLocalDateAsync(storeId, cancellationToken);
        var expiredQty = await dbContext.StockBatches
            .AsNoTracking()
            .Where(b => b.StoreId == storeId
                        && b.SkuId == skuId
                        && b.Qty > 0
                        && b.ExpiryDate.HasValue
                        && b.ExpiryDate.Value < todayLocal)
            .SumAsync(b => (decimal?)b.Qty, cancellationToken);

        return expiredQty ?? 0m;
    }

    private async Task<DateOnly> GetStoreLocalDateAsync(Guid? storeId, CancellationToken cancellationToken)
    {
        var timezoneId = storeId.HasValue
            ? await dbContext.Stores.AsNoTracking()
                .Where(s => s.Id == storeId.Value)
                .Select(s => s.Timezone)
                .FirstOrDefaultAsync(cancellationToken)
            : "Asia/Ho_Chi_Minh";

        TimeZoneInfo tz;
        try { tz = TimeZoneInfo.FindSystemTimeZoneById(string.IsNullOrWhiteSpace(timezoneId) ? "Asia/Ho_Chi_Minh" : timezoneId); }
        catch (TimeZoneNotFoundException) { tz = TimeZoneInfo.Utc; }
        catch (InvalidTimeZoneException) { tz = TimeZoneInfo.Utc; }

        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, tz));
    }

    public async Task IncrementStockAsync(
        Guid skuId, Guid storeId, decimal qty, decimal newAverageCost, CancellationToken cancellationToken = default)
    {
        // Cộng tồn kho và cập nhật giá vốn bình quân atomic, tránh lost-update
        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""UPDATE stock_entries SET qty_on_hand = qty_on_hand + {qty}, average_cost = {newAverageCost}, last_updated = NOW() WHERE sku_id = {skuId} AND store_id = {storeId}""",
            cancellationToken);
    }
}

