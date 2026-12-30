using FluentValidation;

namespace POS.Application.UseCases.Payments.Commands.GenerateQrPayment;

public sealed class GenerateQrPaymentCommandValidator : AbstractValidator<GenerateQrPaymentCommand>
{
    public GenerateQrPaymentCommandValidator()
    {
        RuleFor(x => x.OrderId).NotEmpty();
        RuleFor(x => x.Amount).Must(x => x is null || (x > 0 && x == decimal.Truncate(x.Value) && x <= 9999999999999999m))
            .WithMessage("Số tiền QR phải là số nguyên dương.");
        RuleFor(x => x.Method).Must(x => x is "MoMo" or "BankTransfer").WithMessage("Phương thức QR không hợp lệ.");
    }
}
