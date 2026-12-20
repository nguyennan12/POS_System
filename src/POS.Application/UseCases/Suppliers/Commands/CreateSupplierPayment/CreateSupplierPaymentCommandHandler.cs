using POS.Application.Abstractions.Auth;
using POS.Application.Abstractions.Messaging;
using POS.Application.Abstractions.Persistence;
using POS.Application.Common;
using POS.Domain.Common;
using POS.Domain.Inventory.Enums;
using POS.Domain.Inventory.Suppliers;

namespace POS.Application.UseCases.Suppliers.Commands.CreateSupplierPayment;

public class CreateSupplierPaymentCommandHandler
    : ICommandHandler<CreateSupplierPaymentCommand, SupplierPaymentDto>
{
    private readonly ISupplierRepository _supplierRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentUser _currentUser;
    private readonly IStockInVoucherRepository? _stockInVoucherRepository;

    public CreateSupplierPaymentCommandHandler(
        ISupplierRepository supplierRepository,
        IUnitOfWork unitOfWork,
        ICurrentUser currentUser,
        IStockInVoucherRepository? stockInVoucherRepository = null)
    {
        _supplierRepository = supplierRepository;
        _unitOfWork = unitOfWork;
        _currentUser = currentUser;
        _stockInVoucherRepository = stockInVoucherRepository;
    }

    public async Task<Result<SupplierPaymentDto>> Handle(
        CreateSupplierPaymentCommand command,
        CancellationToken cancellationToken)
    {
        var supplier = await _supplierRepository.GetByIdAsync(command.SupplierId, cancellationToken);

        if (supplier is null)
            return CommonErrors.NotFound("Supplier");

        if (!supplier.IsActive)
            return CommonErrors.Invalid("Supplier.IsActive");

        if (command.Amount <= 0)
            return CommonErrors.Invalid("Amount");

        if (!Enum.TryParse<SupplierPaymentMethod>(command.Method, ignoreCase: true, out var method) || !Enum.IsDefined(method))
            return CommonErrors.Invalid("Method");

        if (_currentUser.EmployeeId is null)
            return CommonErrors.Invalid("CurrentUser.EmployeeId");

        if (command.VoucherId.HasValue && _stockInVoucherRepository != null)
        {
            var voucher = await _stockInVoucherRepository.GetByIdWithItemsAsync(command.VoucherId.Value, cancellationToken);
            if (voucher is null || voucher.SupplierId != command.SupplierId)
                return CommonErrors.NotFound("StockInVoucher");

            if (voucher.Status != StockInVoucherStatus.Completed)
                return CommonErrors.Invalid("VoucherStatus");

            var existingPayments = await _supplierRepository.GetPaymentsBySupplierAsync(command.SupplierId, cancellationToken);
            var paidForVoucher = existingPayments.Where(p => p.VoucherId == voucher.Id).Sum(p => p.Amount);
            if (paidForVoucher + command.Amount > voucher.TotalAmount)
                return CommonErrors.Invalid("AmountExceedsDebt");
        }

        var employeeId = _currentUser.EmployeeId.Value;

        var payment = new SupplierPayment(
            command.SupplierId,
            command.Amount,
            method,
            employeeId,
            command.VoucherId,
            command.Note);

        await _supplierRepository.AddPaymentAsync(payment, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return payment.ToDto();
    }
}
