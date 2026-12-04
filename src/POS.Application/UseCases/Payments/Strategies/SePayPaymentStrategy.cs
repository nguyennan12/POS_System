using POS.Application.Abstractions.Payments;
using POS.Application.UseCases.Orders.Commands.CheckoutOrder;
using POS.Domain.Common;
using POS.Domain.Orders;
using POS.Domain.Orders.Enums;
namespace POS.Application.UseCases.Payments.Strategies;
public class SePayPaymentStrategy : IPaymentStrategy
{
    public PaymentMethod Method => PaymentMethod.BankTransfer;
    public Task<Result> ValidateAsync(PaymentSplitInputDto payment, Order order, CancellationToken cancellationToken = default) =>
        Task.FromResult<Result>(new Error(ErrorType.Invalid, "PAYMENT.WEBHOOK_REQUIRED", "Bank transfers require SePay confirmation."));
    public Task ProcessPostPaidAsync(Payment payment, Order order, CancellationToken cancellationToken = default) => Task.CompletedTask;
}
