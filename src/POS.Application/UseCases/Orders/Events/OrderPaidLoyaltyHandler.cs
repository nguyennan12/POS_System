using MediatR;
using POS.Application.Abstractions.Persistence;
using POS.Domain.Customers;
using POS.Domain.Customers.Enums;
using POS.Domain.Orders.Enums;
using POS.Domain.Orders.Events;

namespace POS.Application.UseCases.Orders.Events;

/// <summary>
/// Handles OrderPaidDomainEvent to accrue loyalty points and record cumulative spending for the customer (Task T37).
/// </summary>
public sealed class OrderPaidLoyaltyHandler(
    IOrderRepository orderRepository,
    ICustomerRepository customerRepository,
    IMemberTierRepository memberTierRepository) : INotificationHandler<OrderPaidDomainEvent>
{
    public async Task Handle(OrderPaidDomainEvent notification, CancellationToken cancellationToken)
    {
        var order = await orderRepository.GetByIdWithDetailsAsync(notification.OrderId, cancellationToken);
        if (order is null || order.Status != OrderStatus.Paid)
            return;

        if (!order.CustomerId.HasValue)
            return;

        var customer = await customerRepository.GetEntityByIdAsync(order.CustomerId.Value, cancellationToken);
        if (customer is null || !customer.IsActive)
            return;

        var availableTiers = await memberTierRepository.GetAllAsync(cancellationToken);
        var pointsPaidAmount = order.Payments
            .Where(p => p.Method == PaymentMethod.Points && p.Status == PaymentStatus.Success)
            .Sum(p => p.Amount);
        var eligibleAmount = Math.Max(0m, order.GrandTotal - pointsPaidAmount);

        customer.RecordSpending(eligibleAmount, availableTiers);

        var tier = customer.MemberTier ?? availableTiers.FirstOrDefault(t => t.Id == customer.MemberTierId);
        var pointsEarned = tier is not null
            ? tier.CalculateEarnedPoints(eligibleAmount)
            : Math.Round((eligibleAmount * 0.01m) / 1000m, 2, MidpointRounding.AwayFromZero);

        if (pointsEarned <= 0)
            return;

        var loyaltyAccount = await customerRepository.GetLoyaltyAccountWithTierAsync(customer.Id, cancellationToken);
        if (loyaltyAccount is null)
        {
            loyaltyAccount = new LoyaltyAccount(customer.Id, 0);
            await customerRepository.AddLoyaltyAccountAsync(loyaltyAccount, cancellationToken);
        }

        loyaltyAccount.AddPoints(pointsEarned);

        var pointTx = new PointTransaction(
            customerId: customer.Id,
            points: pointsEarned,
            type: PointTransactionType.Earn,
            orderId: order.Id,
            note: $"Tích điểm từ đơn hàng #{order.Id}"
        );
        await customerRepository.AddPointTransactionAsync(pointTx, cancellationToken);
    }
}
