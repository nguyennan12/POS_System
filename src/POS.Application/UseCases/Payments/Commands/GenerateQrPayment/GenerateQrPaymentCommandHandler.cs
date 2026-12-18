using POS.Application.Abstractions.Auth;
using POS.Application.Abstractions.Messaging;
using POS.Application.Abstractions.Payments;
using POS.Application.Abstractions.Persistence;
using POS.Application.UseCases.Payments.DTOs;
using POS.Application.UseCases.Payments.Errors;
using POS.Domain.Common;
using POS.Domain.Auditing;
using POS.Domain.Employees.Enums;
using POS.Domain.Orders;
using POS.Domain.Orders.Enums;

namespace POS.Application.UseCases.Payments.Commands.GenerateQrPayment;

public sealed class GenerateQrPaymentCommandHandler(IOrderRepository orders, IPaymentRepository payments,
    IShiftRepository shifts, IStoreAccessPolicy access, IUnitOfWork uow, IEnumerable<IPaymentGateway> gateways,
    QrPaymentOptions options, TimeProvider clock, IAuditLogRepository audit, ICurrentUser currentUser,
    POS.Application.UseCases.Orders.Services.ICheckoutGuardService checkoutGuard,
    POS.Application.UseCases.Orders.Services.ICartCalculationService cartCalculation)
    : ICommandHandler<GenerateQrPaymentCommand, QrPaymentDto>
{
    public async Task<Result<QrPaymentDto>> Handle(GenerateQrPaymentCommand command, CancellationToken cancellationToken)
    {
        if (command.Method is not ("MoMo" or "BankTransfer")) return PaymentErrors.InvalidMethod;
        var method = Enum.Parse<PaymentMethod>(command.Method);
        var gateway = gateways.SingleOrDefault(x => x.Method == method);
        if (gateway is null) return PaymentErrors.GatewayUnavailable;

        // Reserve once before network I/O. Retrying an uncertain provider request reuses both merchant IDs.
        var reservation = await PaymentTransactions.ExecuteAsync<Payment>(uow, async ct =>
        {
            var order = await orders.GetByIdWithDetailsAsync(command.OrderId, ct);
            if (order is null) return PaymentErrors.InvalidOrder;
            if (!access.CanAccessStore(order.StoreId)) return PaymentErrors.InvalidStore;
            {
                var employee = await checkoutGuard.ValidateEmployeeAuthAsync(ct);
                if (employee.IsFailure) return employee.Error;
                var guards = await checkoutGuard.ValidatePreCheckoutGuardsAsync(order, employee.Value!, ct);
                if (guards.IsFailure) return guards.Error;
                var stock = await checkoutGuard.ValidateInventoryAsync(order, ct);
                if (stock.IsFailure) return stock.Error;
            }
            if (order.Status == OrderStatus.Draft)
            {
                var previous = order.Discounts.ToList();
                var calculated = await cartCalculation.RecalculateAsync(order, revalidateVoucher: true, cancellationToken: ct);
                if (calculated.IsFailure) return calculated.Error;
                orders.ReplaceDiscounts(previous, order.Discounts);
                var confirmed = order.Confirm();
                if (confirmed.IsFailure) return confirmed.Error;
            }
            if (order.Status != OrderStatus.Confirmed) return PaymentErrors.InvalidOrder;
            if (order.CurrencyCode != "VND") return PaymentErrors.UnsupportedCurrency;
            var shift = await shifts.GetByIdAsync(order.ShiftId, ct);
            if (shift is null || shift.Status != ShiftStatus.Open || shift.StoreId != order.StoreId)
                return PaymentErrors.ShiftClosed;
            if (method == PaymentMethod.BankTransfer && await payments.HasUnreconciledBankReceiptsAsync(order.Id, ct))
                return new Error(ErrorType.Invalid, "PAYMENT.RECONCILIATION_REQUIRED", "Có giao dịch ngân hàng cần đối soát trước khi tạo lại QR.");
            var now = clock.GetUtcNow();
            var remaining = order.GrandTotal - order.GetPaymentTotals().TotalApplied;
            var amount = command.Amount ?? remaining;
            if (amount <= 0 || amount > remaining || amount != decimal.Truncate(amount) || amount > 9999999999999999m)
                return PaymentErrors.InvalidAmount;
            var expired = false;
            foreach (var pending in order.Payments.Where(x => x.Status == PaymentStatus.Pending
                         && x.MerchantReference != null))
            {
                var stored = QrSessionDto.Read(pending);
                if (stored is null) return PaymentErrors.GatewayUnavailable;
                if (pending.Method == method && stored.ExpiresAt > now && (command.Amount is null || pending.Amount == amount)) return pending;
                // An amount change expires the old reference atomically before reserving the replacement.
                // A late transfer against that reference goes through reconciliation, never double settlement.
                pending.ExpireQr();
                expired = true;
                await audit.AddAsync(AuditLog.SystemPayment(pending.Id, order.StoreId, "QrPaymentTimeout"), ct);
            }
            // Release the filtered unique index before inserting the replacement, in this same transaction.
            if (expired) await uow.SaveChangesAsync(ct);
            var reference = "POS" + Guid.NewGuid().ToString("N")[..20].ToUpperInvariant();
            var session = gateway.PrepareSession(new QrSessionDto("", null, now.AddMinutes(options.LifetimeMinutes)), reference);
            if (session.IsFailure) return session.Error;
            var payment = Payment.CreatePendingQr(order.Id, method, amount, reference, session.Value!.ToJson());
            await orders.AddPaymentsAsync([payment], ct);
            await audit.AddAsync(AuditLog.QrPaymentRequested(payment.Id, order.StoreId, currentUser.EmployeeId), ct);
            await uow.SaveChangesAsync(ct);
            return payment;
        }, cancellationToken);
        if (reservation.IsFailure) return reservation.Error;
        var reserved = reservation.Value!;
        var metadata = QrSessionDto.Read(reserved)!;
        if (!string.IsNullOrEmpty(metadata.QrCodeData)) return metadata.ToDto(reserved);

        var generated = await gateway.GenerateAsync(reserved, metadata, cancellationToken);
        if (generated.IsFailure) return generated.Error; // Keep Pending after network uncertainty.

        return await PaymentTransactions.ExecuteAsync<QrPaymentDto>(uow, async ct =>
        {
            var payment = await payments.GetTrackedAsync(reserved.Id, ct);
            if (payment is null) return PaymentErrors.PaymentNotFound;
            var stored = QrSessionDto.Read(payment);
            if (stored is not null && !string.IsNullOrEmpty(stored.QrCodeData)) return stored.ToDto(payment);
            if (payment.Status != PaymentStatus.Pending || metadata.ExpiresAt <= clock.GetUtcNow())
                return PaymentErrors.GatewayUnavailable;
            var set = payment.SetQrMetadata(generated.Value!.ToJson());
            if (set.IsFailure) return set.Error;
            await uow.SaveChangesAsync(ct);
            return generated.Value.ToDto(payment);
        }, cancellationToken);
    }
}
