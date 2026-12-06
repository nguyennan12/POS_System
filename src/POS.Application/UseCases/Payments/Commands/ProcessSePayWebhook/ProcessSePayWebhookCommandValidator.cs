using FluentValidation;

namespace POS.Application.UseCases.Payments.Commands.ProcessSePayWebhook;

public sealed class ProcessSePayWebhookCommandValidator : AbstractValidator<ProcessSePayWebhookCommand>
{
    public ProcessSePayWebhookCommandValidator()
    {
        RuleFor(x => x.Payload).NotNull();
        RuleFor(x => x.RawBody).NotEmpty();
        RuleFor(x => x.Signature).NotEmpty().MaximumLength(100);
        When(x => x.Payload is not null, () =>
        {
            RuleFor(x => x.Payload.TransferAmount).GreaterThan(0);
            // SePay's Dashboard sends a signed sample with id=0. The inbox
            // acknowledges that probe without persisting it as a bank transaction.
            RuleFor(x => x.Payload.Id).GreaterThanOrEqualTo(0);
            RuleFor(x => x.Payload.Content).MaximumLength(4000);
            RuleFor(x => x.Payload.AccountNumber).NotEmpty().MaximumLength(100);
        });
    }
}
