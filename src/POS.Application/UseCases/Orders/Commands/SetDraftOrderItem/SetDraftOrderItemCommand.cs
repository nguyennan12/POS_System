using POS.Application.Abstractions.Auth;
using POS.Application.Abstractions.Messaging;
using POS.Application.Abstractions.Persistence;
using POS.Application.UseCases.Orders.DTOs;
using POS.Application.UseCases.Orders.Mappings;
using POS.Application.UseCases.Orders.Services;
using POS.Domain.Common;
using POS.Domain.Employees.Enums;
using POS.Domain.Orders.Enums;
using POS.Domain.Products.Enums;
using POS.Domain.Rbac.Constants;
namespace POS.Application.UseCases.Orders.Commands.SetDraftOrderItem;

// Absolute quantity makes retrying an edit safe. Zero removes the line.
public sealed record SetDraftOrderItemCommand(Guid OrderId, Guid SkuId, decimal Quantity) : ICommand<OrderDetailDto>, IRequirePermission
{ public string RequiredPermission => "orders:create_own"; }
public sealed class SetDraftOrderItemCommandHandler(IOrderRepository orders, ISkuRepository skus,
    IShiftRepository shifts, IEmployeeRepository employees, IStockEntryRepository stock, IVoucherRepository vouchers,
    ICartCalculationService calculation, ICurrentUser user, IStoreAccessPolicy stores, IUnitOfWork uow)
    : ICommandHandler<SetDraftOrderItemCommand, OrderDetailDto>
{
    public Task<Result<OrderDetailDto>> Handle(SetDraftOrderItemCommand r, CancellationToken ct) =>
        uow.ExecuteSerializableAsync<OrderDetailDto>(async token =>
        {
            if (r.Quantity < 0 || r.Quantity > 1000000 || decimal.Round(r.Quantity, 3) != r.Quantity)
                return new Error(ErrorType.Validation, "ORDER.INVALID_QUANTITY", "Số lượng không hợp lệ.");
            var store = stores.EnforceStoreAccess();
            if (store.IsFailure) return store.Error;
            var employee = user.EmployeeId.HasValue ? await employees.GetByIdAsync(user.EmployeeId.Value, token) : null;
            if (employee is null || !employee.IsActive) return new Error(ErrorType.Unauthorized, "ORDER.UNAUTHORIZED", "Cần đăng nhập.");
            if (!employee.IsChainOwner && employee.StoreId != store.Value)
                return new Error(ErrorType.Forbidden, "ORDER.STORE_DENIED", "Nhân viên không còn thuộc chi nhánh này.");
            var order = await orders.GetByIdWithDetailsAsync(r.OrderId, token);
            if (order is null || order.StoreId != store.Value || order.CreatedBy != employee.Id)
                return new Error(ErrorType.NotFound, "ORDER.NOT_FOUND", "Không tìm thấy đơn hàng.");
            if (order.Status != OrderStatus.Draft)
                return new Error(ErrorType.Invalid, "ORDER.NOT_DRAFT", "Chỉ sửa được đơn nháp.");
            var shift = await shifts.GetByIdAsync(order.ShiftId, token);
            if (shift is null || shift.Status != ShiftStatus.Open || shift.StoreId != store.Value)
                return new Error(ErrorType.Invalid, "ORDER.SHIFT_CLOSED", "Ca bán hàng không còn hợp lệ.");
            var manager = employee.IsChainOwner || employee.Role?.Name is RoleNames.StoreManager or RoleNames.Owner;
            if (!manager && shift.EmployeeId != employee.Id)
            {
                var opener = shift.Employee ?? await employees.GetByIdAsync(shift.EmployeeId, token);
                if (opener is null || !(opener.IsChainOwner || opener.Role?.Name is RoleNames.StoreManager or RoleNames.Owner))
                    return new Error(ErrorType.Forbidden, "ORDER.SHIFT_NOT_OWNED", "Không có quyền thao tác ca bán hàng này.");
            }
            if (r.Quantity == 0) order.RemoveItem(r.SkuId);
            else
            {
                var sku = await skus.GetByIdWithProductAsync(r.SkuId, token);
                if (sku is null || sku.StoreId != order.StoreId || !sku.IsActive || sku.Product.Status != ProductStatus.Active)
                    return new Error(ErrorType.Invalid, "ORDER.SKU_INVALID", "SKU không còn hợp lệ.");
                var entry = await stock.GetBySkuAndStoreAsync(r.SkuId, order.StoreId, token);
                if ((entry?.QtyOnHand ?? 0) < r.Quantity)
                    return new Error(ErrorType.Invalid, "ORDER.INSUFFICIENT_STOCK", "Tồn kho không đủ.");
                order.RemoveItem(r.SkuId); order.AddOrUpdateItem(sku, r.Quantity);
            }
            var voucherId = order.Discounts.FirstOrDefault(d => d.VoucherId.HasValue)?.VoucherId;
            var previousDiscounts = order.Discounts.ToArray();
            var voucher = voucherId.HasValue ? await vouchers.GetByIdWithPromotionAsync(voucherId.Value, token) : null;
            var result = await calculation.RecalculateAsync(order, voucher, token);
            if (result.IsFailure) return result.Error;
            orders.ReplaceDiscounts(previousDiscounts, order.Discounts);
            await uow.SaveChangesAsync(token);
            return order.ToDetailDto();
        }, ct);
}
