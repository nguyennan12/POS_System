using POS.Domain.Common;
using POS.Domain.Products;
using POS.Domain.Stores;

namespace POS.Domain.Inventory.Stock;

public class StockEntry : BaseEntity
{
  public StockEntry() : base()
  {
  }

  public StockEntry(Guid storeId, Guid skuId, decimal qtyOnHand, decimal minStock = 0, Guid? id = null, decimal averageCost = 0) : base(id)
  {
    StoreId = storeId;
    SkuId = skuId;
    QtyOnHand = qtyOnHand;
    MinStock = minStock;
    AverageCost = averageCost;
    LastUpdated = DateTime.UtcNow;
  }


  /// Tăng tồn kho và tính lại giá vốn bình quân (Weighted Average Cost).
  /// Giá vốn bình quân = (Tồn kho hiện tại × Giá vốn cũ + Số lượng nhập × Đơn giá nhập) / Tổng số lượng sau nhập.
  /// </summary>
  public void IncreaseStock(decimal qty, decimal unitCost)
  {
    if (qty <= 0) throw new ArgumentOutOfRangeException(nameof(qty));
    if (unitCost < 0) throw new ArgumentOutOfRangeException(nameof(unitCost));

    var totalValue = QtyOnHand * AverageCost + qty * unitCost;
    QtyOnHand += qty;
    Revision++;
    AverageCost = QtyOnHand > 0 ? totalValue / QtyOnHand : unitCost;
    LastUpdated = DateTime.UtcNow;
  }

  /// <summary>
  /// Cân bằng tồn kho thực tế sau khi kiểm kê (Stock Take Adjust).
  /// </summary>
  public void AdjustStock(decimal newQty)
  {
    if (newQty < 0) throw new ArgumentOutOfRangeException(nameof(newQty), "Số lượng tồn kho không được âm.");
    QtyOnHand = newQty;
    Revision++;
    LastUpdated = DateTime.UtcNow;
  }

  public Guid StoreId { get; private set; }
  public Store Store { get; private set; } = default!;

  public Guid SkuId { get; private set; }
  public Sku Sku { get; private set; } = default!;

  public decimal QtyOnHand { get; private set; }
  public long Revision { get; private set; }
  public decimal MinStock { get; private set; }
  ///  Giá vốn bình quân gia quyền (Weighted Average Cost).</summary>
  public decimal AverageCost { get; private set; }
  public DateTime LastUpdated { get; private set; } = DateTime.UtcNow;
}

