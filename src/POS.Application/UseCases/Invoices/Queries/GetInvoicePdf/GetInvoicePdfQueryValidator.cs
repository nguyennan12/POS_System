using FluentValidation;

namespace POS.Application.UseCases.Invoices.Queries.GetInvoicePdf;

public sealed class GetInvoicePdfQueryValidator : AbstractValidator<GetInvoicePdfQuery>
{
    public GetInvoicePdfQueryValidator()
    {
        RuleFor(x => x.Id).NotEmpty();
        RuleFor(x => x.PaperWidth).Must(x => x is null or 58 or 80);
    }
}
