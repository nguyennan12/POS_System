using FluentValidation;

namespace POS.Application.UseCases.Reports.Queries.GetRevenueReport;

public class GetRevenueReportQueryValidator : AbstractValidator<GetRevenueReportQuery>
{
    public GetRevenueReportQueryValidator()
    {
        RuleFor(x => x)
            .Must(x => !x.From.HasValue || !x.To.HasValue || x.From.Value <= x.To.Value)
            .WithMessage("Thời gian bắt đầu phải nhỏ hơn hoặc bằng thời gian kết thúc.");
    }
}
