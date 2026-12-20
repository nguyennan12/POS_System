using POS.Application.Abstractions.Auth;
using POS.Application.Abstractions.Messaging;
using POS.Application.Abstractions.Persistence;
using POS.Application.UseCases.Inventory;
using POS.Domain.Common;
using POS.Domain.Inventory.Stock;

namespace POS.Application.UseCases.Inventory.StockIn.Commands.CompleteStockInVoucher;

///  
/// Hoàn thành phiếu nhập kho:
/// 1. Validate trạng thái phiếu (Draft → Completed).
/// 2. Thực thi trong Serializable transaction:
///    a. Với mỗi item: cộng dồn StockEntry.QtyOnHand + tính AverageCost qua domain method.
///    b. Tạo/cộng dồn StockBatch nếu item có BatchNo.
///    c. Tạo StockTransaction (StockIn) cho từng item.
///    d. SaveChangesAsync() một lần duy nhất ở cuối.
/// </summary>
public class CompleteStockInVoucherCommandHandler(
    IStockInVoucherRepository stockInVoucherRepository,
    IStockEntryRepository stockEntryRepository,
    IStockBatchRepository stockBatchRepository,
    IStockTransactionRepository stockTransactionRepository,
    IEmployeeRepository employeeRepository,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser) : ICommandHandler<CompleteStockInVoucherCommand, StockInVoucherDetailDto>
{
  public async Task<Result<StockInVoucherDetailDto>> Handle(
      CompleteStockInVoucherCommand command,
      CancellationToken cancellationToken)
  {
    // 1. Xác thực nhân viên
    if (currentUser.EmployeeId is null)
      return StockInErrors.Unauthorized;

    var employee = await employeeRepository.GetByIdAsync(currentUser.EmployeeId.Value, cancellationToken);
    if (employee is null || !employee.IsActive)
      return StockInErrors.Unauthorized;

    // 2. Thực thi toàn bộ trong Serializable transaction (không load voucher trước transaction để tránh stale ChangeTracker)
    return await unitOfWork.ExecuteSerializableAsync(async ct =>
    {
      var freshVoucher = await stockInVoucherRepository.GetByIdWithItemsAsync(command.VoucherId, ct);
      if (freshVoucher is null) return StockInErrors.VoucherNotFound;

      // 3. Chỉ ChainOwner hoặc nhân viên thuộc cùng cửa hàng mới được complete
      if (!employee.IsChainOwner && freshVoucher.StoreId != employee.StoreId)
        return StockInErrors.AccessDenied;

      // 4. Complete phiếu (Draft → Completed)
      var completeResult = freshVoucher.Complete();
      if (completeResult.IsFailure) return completeResult.Error;

      // Cache trong phiên giao dịch để xử lý nhiều dòng cùng SKU hoặc cùng BatchNo không bị duplicate AddAsync
      var entryMap = new Dictionary<Guid, StockEntry>();
      var batchMap = new Dictionary<(Guid SkuId, string BatchNo), StockBatch>();
      int autoBatchCounter = 0;

      // 5. Với từng item: cập nhật StockEntry và StockBatch
      foreach (var item in freshVoucher.Items)
      {
        // 5a. Lấy hoặc tạo StockEntry
        if (!entryMap.TryGetValue(item.SkuId, out var entry))
        {
          entry = await stockEntryRepository.GetBySkuAndStoreAsync(item.SkuId, freshVoucher.StoreId, ct);
          if (entry is null)
          {
            entry = new StockEntry(freshVoucher.StoreId, item.SkuId, 0);
            await stockEntryRepository.AddAsync(entry, ct);
          }
          entryMap[item.SkuId] = entry;
        }

        // 5b. Cộng tồn kho + tính lại AverageCost qua Domain method (không raw SQL)
        entry.IncreaseStock(item.Qty, item.UnitPrice);

        // 5c. Tạo StockTransaction ledger entry
        var tx = StockTransaction.CreateStockIn(
                storeId: freshVoucher.StoreId,
                skuId: item.SkuId,
                qty: item.Qty,
                createdBy: employee.Id,
                stockInVoucherId: freshVoucher.Id,
                unitCost: item.UnitPrice);

        await stockTransactionRepository.AddAsync(tx, ct);

        // 5d. Tạo mới hoặc cộng dồn StockBatch (sinh mã lô tự động nếu bỏ trống để luôn đồng bộ tồn lô & hạn dùng)
        autoBatchCounter++;
        var effectiveBatchNo = !string.IsNullOrWhiteSpace(item.BatchNo)
            ? item.BatchNo.Trim()
            : $"NK-{DateTime.UtcNow:yyyyMMdd}-{item.SkuId.ToString("N")[..4].ToUpperInvariant()}-{autoBatchCounter}";

        var batchKey = (item.SkuId, effectiveBatchNo.ToUpperInvariant());
        if (!batchMap.TryGetValue(batchKey, out var batch))
        {
          batch = await stockBatchRepository.GetByBatchNoAsync(
                  freshVoucher.StoreId, item.SkuId, effectiveBatchNo, ct);
          if (batch is null)
          {
            batch = new StockBatch(freshVoucher.StoreId, item.SkuId, effectiveBatchNo, item.Qty, item.ExpiryDate);
            await stockBatchRepository.AddAsync(batch, ct);
            batchMap[batchKey] = batch;
            continue;
          }
          batchMap[batchKey] = batch;
        }

        batch.AddQty(item.Qty);
      }

      // 6. Lưu tất cả thay đổi một lần
      await unitOfWork.SaveChangesAsync(ct);

      var result = await stockInVoucherRepository.GetByIdWithItemsAsync(freshVoucher.Id, ct);
      return Result<StockInVoucherDetailDto>.Success(result!.ToDetailDto());
    }, cancellationToken);
  }
}
