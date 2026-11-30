using POS.Application.Abstractions.Auth;
using POS.Application.Abstractions.Messaging;
using POS.Application.Abstractions.Persistence;
using POS.Application.UseCases.Orders.DTOs;
using POS.Application.UseCases.Orders.Errors;
using POS.Application.UseCases.Orders.Mappings;
using POS.Domain.Common;
using POS.Domain.Orders.Enums;
using POS.Domain.Rbac.Constants;

namespace POS.Application.UseCases.Orders.Commands.CancelOrder;

public class CancelOrderCommandHandler(
    IOrderRepository orderRepository,
    IEmployeeRepository employeeRepository,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser) : ICommandHandler<CancelOrderCommand, OrderDetailDto>
{
    public async Task<Result<OrderDetailDto>> Handle(
        CancelOrderCommand command,
        CancellationToken cancellationToken)
    {
        return await unitOfWork.ExecuteSerializableAsync<OrderDetailDto>(async ct =>
        {
        if (currentUser.EmployeeId is null)
            return OrderErrors.Unauthorized;

        var employee = await employeeRepository.GetByIdAsync(currentUser.EmployeeId.Value, cancellationToken);
        if (employee is null || !employee.IsActive)
            return OrderErrors.Unauthorized;

        var order = await orderRepository.GetByIdWithDetailsAsync(command.OrderId, cancellationToken);
        if (order is null)
            return OrderErrors.OrderNotFound;

        if (!employee.IsChainOwner && employee.StoreId != order.StoreId)
        {
            return OrderErrors.InvalidStore;
        }

        if (order.Status == OrderStatus.Paid)
            return OrderErrors.CannotCancelPaidOrder;

        if (order.Status == OrderStatus.Cancelled)
            return OrderErrors.AlreadyCancelled;

        if (order.Payments.Any(p => p.Status == PaymentStatus.Success))
            return OrderErrors.CannotCancelOrderWithPayments;

        order.Cancel(command.Reason);
        foreach (var payment in order.Payments.Where(p => p.Status == PaymentStatus.Pending && p.MerchantReference != null))
            payment.ExpireQr();
        orderRepository.Update(order);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var updatedOrder = await orderRepository.GetByIdWithDetailsAsync(order.Id, cancellationToken) ?? order;
        return Result<OrderDetailDto>.Success(updatedOrder.ToDetailDto());
        }, cancellationToken);
    }
}
