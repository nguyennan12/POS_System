using POS.Application.Abstractions.Auth;
using POS.Application.Abstractions.Messaging;
using POS.Application.Abstractions.Persistence;
using POS.Application.UseCases.Inventory;
using POS.Domain.Common;
using POS.Domain.Inventory.Enums;
using POS.Domain.Inventory.Stock;
using POS.Domain.Rbac.Constants;

namespace POS.Application.UseCases.Inventory.StockTake.Commands.ApproveStockTake;

/// <summary>
/// Quản lý duyệt chênh lệch kiểm kê kho:
/// 1. Chỉ Quản lý (StoreManager / Owner / ChainOwner) mới có quyền duyệt.
/// 2. Chuyển trạng thái sang Approved và gán ApprovedBy, ApprovedAt.
/// 3. Cân bằng tồn kho (Adjust):
///    - Cập nhật StockEntry.QtyOnHand = ActualQty.
///    - Nếu DiffQty != 0: ghi nhận StockTransaction loại Adjust.
/// </summary>
public class ApproveStockTakeCommandHandler(
    IStockTakeRepository stockTakeRepository,
    IStockEntryRepository stockEntryRepository,
    IStockTransactionRepository stockTransactionRepository,
    IEmployeeRepository employeeRepository,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser) : ICommandHandler<ApproveStockTakeCommand, StockTakeDetailDto>
{
    public async Task<Result<StockTakeDetailDto>> Handle(
        ApproveStockTakeCommand command,
        CancellationToken cancellationToken)
    {
        // 1. Xác thực nhân viên
        if (currentUser.EmployeeId is null)
            return StockTakeErrors.Unauthorized;

        var employee = await employeeRepository.GetByIdAsync(currentUser.EmployeeId.Value, cancellationToken);
        if (employee is null || !employee.IsActive)
            return StockTakeErrors.Unauthorized;

        // 2. Chỉ Quản lý mới có quyền phê duyệt
        var isManager = employee.IsChainOwner || employee.Role?.Name is RoleNames.StoreManager or RoleNames.Owner;
        if (!isManager)
            return StockTakeErrors.ManagerRequired;

        // 3. Thực thi toàn bộ trong Serializable transaction (không load stockTake trước transaction để tránh stale ChangeTracker)
        return await unitOfWork.ExecuteSerializableAsync(async ct =>
        {
            var freshTake = await stockTakeRepository.GetByIdWithItemsAsync(command.StockTakeId, ct);
            if (freshTake is null)
                return StockTakeErrors.NotFound;

            if (!employee.IsChainOwner && freshTake.StoreId != employee.StoreId)
                return StockTakeErrors.AccessDenied;

            if (freshTake.Status == StockTakeStatus.Approved)
                return StockTakeErrors.AlreadyApproved;

            if (!freshTake.Items.Any())
                return StockTakeErrors.NoItems;

            var approveResult = freshTake.Approve(employee.Id);
            if (approveResult.IsFailure)
                return approveResult.Error;

            // 4. Cân bằng tồn kho + đồng bộ lô hàng cho từng item theo tồn hiện tại
            foreach (var item in freshTake.Items)
            {
                var entry = await stockEntryRepository.GetBySkuAndStoreAsync(item.SkuId, freshTake.StoreId, ct);
                decimal currentQtyOnHand = entry?.QtyOnHand ?? 0m;
                decimal actualDelta = item.ActualQty - currentQtyOnHand;

                // Cập nhật lại SystemQty/DiffQty theo thời điểm duyệt để khớp với sổ cái
                item.Update(item.ActualQty, currentQtyOnHand);

                if (entry is null)
                {
                    var initialCost = item.Sku?.CostPrice ?? 0m;
                    entry = new StockEntry(freshTake.StoreId, item.SkuId, item.ActualQty, averageCost: initialCost);
                    await stockEntryRepository.AddAsync(entry, ct);
                }
                else
                {
                    entry.AdjustStock(item.ActualQty);
                }

                // Đồng bộ số lượng các lô hàng StockBatch theo ActualQty
                await stockEntryRepository.ReconcileBatchesOnAdjustAsync(item.SkuId, freshTake.StoreId, item.ActualQty, ct);

                // Nếu có chênh lệch thực tế tại thời điểm duyệt, tạo StockTransaction loại Adjust
                if (actualDelta != 0)
                {
                    var tx = StockTransaction.CreateAdjust(
                        storeId: freshTake.StoreId,
                        skuId: item.SkuId,
                        qty: actualDelta,
                        createdBy: employee.Id,
                        note: item.Note ?? $"Điều chỉnh kiểm kê kho (chênh lệch: {actualDelta:+0.###;-0.###;0})",
                        unitCost: entry.AverageCost);

                    await stockTransactionRepository.AddAsync(tx, ct);
                }
            }

            await unitOfWork.SaveChangesAsync(ct);

            var result = await stockTakeRepository.GetByIdWithItemsAsync(freshTake.Id, ct);
            return Result<StockTakeDetailDto>.Success(result!.ToDetailDto());
        }, cancellationToken);
    }
}
