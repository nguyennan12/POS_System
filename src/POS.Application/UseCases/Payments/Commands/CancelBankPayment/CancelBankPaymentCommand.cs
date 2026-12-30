using POS.Application.Abstractions.Auth;
using POS.Application.Abstractions.Messaging;
using POS.Application.Abstractions.Persistence;
using POS.Application.UseCases.Payments.DTOs;
using POS.Application.UseCases.Payments.Errors;
using POS.Domain.Auditing;
using POS.Domain.Common;
using POS.Domain.Orders.Enums;

namespace POS.Application.UseCases.Payments.Commands.CancelBankPayment;

public record CancelBankPaymentCommand(Guid Id) : ICommand<PaymentStatusDto>, IRequirePermission
{
    public string RequiredPermission => "payments:create_own";
}

public sealed class CancelBankPaymentCommandHandler(IPaymentRepository payments, IStoreAccessPolicy access,
    ICurrentUser currentUser, IEmployeeRepository employees, IShiftRepository shifts,
    IPaymentSubscriptionAccessPolicy shiftAccess, IUnitOfWork uow, IAuditLogRepository audit)
    : ICommandHandler<CancelBankPaymentCommand, PaymentStatusDto>
{
    public Task<Result<PaymentStatusDto>> Handle(CancelBankPaymentCommand command, CancellationToken cancellationToken) =>
        PaymentTransactions.ExecuteAsync<PaymentStatusDto>(uow, async ct =>
        {
            var payment = await payments.GetTrackedAsync(command.Id, ct);
            if (payment is null) return PaymentErrors.PaymentNotFound;
            if (payment.Method is not (PaymentMethod.BankTransfer or PaymentMethod.MoMo) || !access.CanAccessStore(payment.Order.StoreId)) return PaymentErrors.InvalidStore;
            if (currentUser.EmployeeId is not { } employeeId) return PaymentErrors.Unauthorized;
            var employee = await employees.GetByIdAsync(employeeId, ct);
            var shift = await shifts.GetByIdAsync(payment.Order.ShiftId, ct);
            if (employee is null || !employee.IsActive || employee.IsLocked(DateTime.UtcNow)) return PaymentErrors.Unauthorized;
            if (shift is null || !await shiftAccess.CanAccessShiftAsync(employee, payment.Order, shift, ct)) return PaymentErrors.InvalidShift;
            if (payment.Method == PaymentMethod.BankTransfer && await payments.HasUnreconciledBankReceiptsAsync(payment.OrderId, ct))
                return new Error(ErrorType.Invalid, "PAYMENT.RECONCILIATION_REQUIRED", "Có giao dịch ngân hàng đang chờ xử lý. Không thể hủy yêu cầu.");
            if (payment.Status == PaymentStatus.Pending)
            {
                payment.ExpireQr();
                await audit.AddAsync(AuditLog.PaymentOperation(payment.Id, payment.Order.StoreId, employeeId, "BankPaymentCancelled"), ct);
                await uow.SaveChangesAsync(ct);
            }
            return PaymentStatusDto.From(payment);
        }, cancellationToken);
}
