using POS.Application.Abstractions.Auth;
using POS.Application.Abstractions.Messaging;
using POS.Application.Abstractions.Persistence;
using POS.Application.UseCases.Orders.DTOs;
using POS.Application.UseCases.Orders.Errors;
using POS.Application.UseCases.Orders.Mappings;
using POS.Application.UseCases.Orders.Services;
using POS.Domain.Common;
using POS.Domain.Employees.Enums;
using POS.Domain.Orders.Enums;
using POS.Domain.Products.Enums;
using POS.Domain.Promotions;

namespace POS.Application.UseCases.Orders.Commands.AddOrderItem;

public class AddOrderItemCommandHandler(
    IOrderRepository orderRepository,
    ISkuRepository skuRepository,
    IShiftRepository shiftRepository,
    IEmployeeRepository employeeRepository,
    IVoucherRepository voucherRepository,
    ICartCalculationService cartCalculationService,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IPriceListRepository? priceListRepository = null,
    ICustomerRepository? customerRepository = null) : ICommandHandler<AddOrderItemCommand, OrderDetailDto>
{
    public async Task<Result<OrderDetailDto>> Handle(
        AddOrderItemCommand command,
        CancellationToken cancellationToken)
    {
        if (currentUser.EmployeeId is null)
            return OrderErrors.Unauthorized;

        var employee = await employeeRepository.GetByIdAsync(currentUser.EmployeeId.Value, cancellationToken);
        if (employee is null || !employee.IsActive)
            return OrderErrors.Unauthorized;

        var order = await orderRepository.GetByIdWithDetailsAsync(command.OrderId, cancellationToken);
        if (order is null)
            return OrderErrors.OrderNotFound;

        if (order.Status != OrderStatus.Draft)
            return OrderErrors.NotDraft;

        // Kiểm tra quyền cửa hàng của nhân viên
        if (!employee.IsChainOwner && employee.StoreId != order.StoreId)
        {
            return OrderErrors.InvalidStore;
        }

        var shift = await shiftRepository.GetByIdAsync(order.ShiftId, cancellationToken);
        if (shift is null || shift.Status != ShiftStatus.Open)
            return OrderErrors.ShiftClosed;

        var sku = await skuRepository.GetByIdWithProductAsync(command.SkuId, cancellationToken);
        if (sku is null)
            return OrderErrors.SkuNotFound;

        // Ràng buộc SKU phải thuộc đúng Store của đơn hàng
        if (sku.StoreId != order.StoreId)
            return OrderErrors.SkuNotFound;

        if (!sku.IsActive || sku.Product?.Status != ProductStatus.Active)
            return OrderErrors.SkuInactive;

        // 1. Xác định số lượng & đơn giá theo UnitConversion / PriceList (nếu có)
        decimal effectiveQty = command.Qty;
        decimal? effectiveUnitPrice = null;

        if (command.UnitConversionId.HasValue)
        {
            var conversion = sku.UnitConversions?.FirstOrDefault(u => u.Id == command.UnitConversionId.Value);
            if (conversion is null || conversion.ConversionFactor <= 0)
                return OrderErrors.SkuNotFound;

            effectiveQty = command.Qty * conversion.ConversionFactor;
            effectiveUnitPrice = Math.Round(conversion.SellPrice / conversion.ConversionFactor, 2);
        }
        else if (priceListRepository != null)
        {
            string? customerGroup = null;
            if (order.CustomerId.HasValue && customerRepository != null)
            {
                var customer = await customerRepository.GetByIdAsync(order.CustomerId.Value, cancellationToken);
                customerGroup = customer?.Customer.MemberTier?.Name.ToString();
            }

            var activePrice = await priceListRepository.GetActivePriceAsync(
                sku.Id, order.StoreId, customerGroup, DateTime.UtcNow, cancellationToken);
            if (activePrice != null)
            {
                effectiveUnitPrice = activePrice.Price;
            }
        }

        // 2. Thêm / cập nhật SKU vào giỏ hàng
        order.AddOrUpdateItem(sku, effectiveQty, effectiveUnitPrice);

        // 2. Tìm voucher hiện có trên đơn (nếu đã từng áp dụng)
        Voucher? currentVoucher = null;
        var voucherDiscount = order.Discounts.FirstOrDefault(d => d.VoucherId.HasValue);
        if (voucherDiscount?.VoucherId != null)
        {
            currentVoucher = await voucherRepository.GetByIdWithPromotionAsync(voucherDiscount.VoucherId.Value, cancellationToken);
        }

        // 3. Tự động tính toán lại giỏ hàng (Promotions + Tax + Totals)
        var recalcResult = await cartCalculationService.RecalculateAsync(order, currentVoucher, cancellationToken);
        if (recalcResult.IsFailure)
            return recalcResult.Error;

        // 4. Lưu dữ liệu
        await unitOfWork.SaveChangesAsync(cancellationToken);

        // 5. Reload đầy đủ quan hệ để mapping sang DTO
        var updatedOrder = await orderRepository.GetByIdWithDetailsAsync(order.Id, cancellationToken);
        return Result<OrderDetailDto>.Success(updatedOrder!.ToDetailDto());
    }
}
