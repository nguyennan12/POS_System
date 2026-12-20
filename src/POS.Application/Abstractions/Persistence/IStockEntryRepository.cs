using POS.Domain.Inventory.Stock;

namespace POS.Application.Abstractions.Persistence;

public interface IStockEntryRepository
{
  Task<StockEntry?> GetBySkuAndStoreAsync(Guid skuId, Guid storeId, CancellationToken cancellationToken = default);

  Task<Dictionary<Guid, StockEntry>> GetBySkuIdsAsync(IEnumerable<Guid> skuIds, Guid storeId, CancellationToken cancellationToken = default);

  Task<(List<StockEntry> Items, int TotalCount)> GetPagedAsync(
      Guid? storeId,
      Guid? skuId,
      Guid? categoryId,
      string? search,
      int pageNumber,
      int pageSize,
      CancellationToken cancellationToken = default,
      bool onlyAlerts = false);

  ///  Trả về danh sách tồn kho cần cảnh báo: min-stock hoặc hàng cận hạn. Cũng trả về tập SkuId near-expiry.</summary>
  Task<(List<StockEntry> Items, int TotalCount, HashSet<Guid> NearExpirySkuIds)> GetAlertsAsync(
      Guid? storeId,
      int nearExpiryDays,
      int pageNumber,
      int pageSize,
      CancellationToken cancellationToken = default);

  Task<(List<StockBatch> Items, int TotalCount)> GetBatchesAsync(
      Guid? storeId,
      Guid? skuId,
      DateOnly? expiryBefore,
      int pageNumber,
      int pageSize,
      CancellationToken cancellationToken = default);

  Task AddAsync(StockEntry entry, CancellationToken cancellationToken = default);
  Task AdjustStockWithBatchesAsync(Guid skuId, Guid storeId, decimal expectedQty, decimal actualQty,
      Guid stockTakeId, CancellationToken cancellationToken = default, long? expectedRevision = null);

  ///  Deduct (trừ) tồn kho bằng raw SQL atomic để tránh lost-update.</summary>
  Task DeductStockAsync(Guid skuId, Guid storeId, decimal qty, CancellationToken cancellationToken = default);

  ///  Trừ tổng tồn kho và tự động trừ các lô còn hàng theo thứ tự hạn dùng gần nhất (FEFO).</summary>
  Task DeductStockWithBatchesAsync(Guid skuId, Guid storeId, decimal qty, CancellationToken cancellationToken = default);

  ///  Trừ các lô hàng khi xuất hủy không chỉ định mã lô (ưu tiên lô hết hạn / cận hạn trước).</summary>
  Task DeductBatchesOnlyAsync(Guid skuId, Guid storeId, decimal qty, CancellationToken cancellationToken = default);

  ///  Đồng bộ số lượng các lô hàng khi phê duyệt kiểm kê (Adjust).</summary>
  Task ReconcileBatchesOnAdjustAsync(Guid skuId, Guid storeId, decimal targetQty, CancellationToken cancellationToken = default);

  ///  Kiểm tra số lượng có thể bán (loại trừ các lô đã hết hạn).</summary>
  Task<decimal> GetSellableQtyAsync(Guid skuId, Guid storeId, CancellationToken cancellationToken = default);

  ///  Tổng số lượng tồn kho đang nằm trong các lô đã hết hạn.</summary>
  Task<decimal> GetExpiredBatchQtyAsync(Guid skuId, Guid storeId, CancellationToken cancellationToken = default);

  ///  Cộng tồn kho và cập nhật giá vốn bình quân bằng raw SQL atomic.</summary>
  Task IncrementStockAsync(Guid skuId, Guid storeId, decimal qty, decimal newAverageCost, CancellationToken cancellationToken = default);
}

