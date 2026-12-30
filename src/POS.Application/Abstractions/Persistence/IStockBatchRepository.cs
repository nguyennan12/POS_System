using POS.Domain.Inventory.Stock;

namespace POS.Application.Abstractions.Persistence;

public interface IStockBatchRepository
{
  ///  Lấy lô hàng theo storeId + skuId + batchNo (unique key).</summary>
  Task<StockBatch?> GetByBatchNoAsync(Guid storeId, Guid skuId, string batchNo,
      CancellationToken cancellationToken = default);

  /// <summary>Lấy toàn bộ lô hàng hiện có của danh sách SKU trong một cửa hàng (batch pre-fetch chống N+1).</summary>
  Task<IReadOnlyList<StockBatch>> GetByStoreAndSkuIdsAsync(Guid storeId, IEnumerable<Guid> skuIds,
      CancellationToken cancellationToken = default);

  Task<StockBatch?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

  Task AddAsync(StockBatch batch, CancellationToken cancellationToken = default);
}
