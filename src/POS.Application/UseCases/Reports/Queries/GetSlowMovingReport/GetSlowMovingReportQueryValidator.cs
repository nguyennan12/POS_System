using FluentValidation;

namespace POS.Application.UseCases.Reports.Queries.GetSlowMovingReport;

public class GetSlowMovingReportQueryValidator : AbstractValidator<GetSlowMovingReportQuery>
{
    public GetSlowMovingReportQueryValidator()
    {
        RuleFor(x => x.Days)
            .InclusiveBetween(1, 3650)
            .WithMessage("Số ngày không phát sinh bán phải từ 1 đến 3650.");
    }
}
