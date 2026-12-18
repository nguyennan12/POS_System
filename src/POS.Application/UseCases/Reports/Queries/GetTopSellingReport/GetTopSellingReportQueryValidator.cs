using FluentValidation;

namespace POS.Application.UseCases.Reports.Queries.GetTopSellingReport;

public class GetTopSellingReportQueryValidator : AbstractValidator<GetTopSellingReportQuery>
{
    public GetTopSellingReportQueryValidator()
    {
        RuleFor(x => x.Limit)
            .InclusiveBetween(1, 100)
            .WithMessage("Số lượng sản phẩm top phải từ 1 đến 100.");

        RuleFor(x => x)
            .Must(x => !x.From.HasValue || !x.To.HasValue || x.From.Value <= x.To.Value)
            .WithMessage("Thời gian bắt đầu phải nhỏ hơn hoặc bằng thời gian kết thúc.");
    }
}
