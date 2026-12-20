using System.Text.Json;
using FluentValidation;
using POS.Domain.Promotions.Enums;
using POS.Domain.Promotions.Services.Models;

namespace POS.Application.UseCases.Promotions.Commands.UpdatePromotion;

public class UpdatePromotionCommandValidator : AbstractValidator<UpdatePromotionCommand>
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public UpdatePromotionCommandValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty().WithMessage("Mã khuyến mãi không được để trống.");

        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("Tên chương trình khuyến mãi không được để trống.")
            .MaximumLength(200).WithMessage("Tên chương trình không được vượt quá 200 ký tự.");

        RuleFor(x => x.Type)
            .NotEmpty().WithMessage("Loại khuyến mãi không được để trống.")
            .Must(t => Enum.TryParse<PromotionType>(t, true, out var parsed) && Enum.IsDefined(parsed))
            .WithMessage("Loại khuyến mãi không hợp lệ.");

        RuleFor(x => x.Value)
            .GreaterThan(0).WithMessage("Giá trị khuyến mãi phải lớn hơn 0.")
            .When(x => !string.Equals(x.Type, nameof(PromotionType.BuyXGetY), StringComparison.OrdinalIgnoreCase));

        RuleFor(x => x.Value)
            .GreaterThanOrEqualTo(0).WithMessage("Giá trị khuyến mãi không được âm.")
            .When(x => string.Equals(x.Type, nameof(PromotionType.BuyXGetY), StringComparison.OrdinalIgnoreCase));

        RuleFor(x => x)
            .Must(x =>
            {
                var isPercent = string.Equals(x.Type, nameof(PromotionType.PercentSku), StringComparison.OrdinalIgnoreCase)
                             || string.Equals(x.Type, nameof(PromotionType.CartPercent), StringComparison.OrdinalIgnoreCase)
                             || string.Equals(x.Type, nameof(PromotionType.HappyHour), StringComparison.OrdinalIgnoreCase);
                return !isPercent || x.Value <= 100;
            })
            .WithMessage("Giá trị giảm theo phần trăm không được vượt quá 100%.");

        RuleFor(x => x.MinOrderAmount)
            .GreaterThanOrEqualTo(0).WithMessage("Giá trị đơn hàng tối thiểu không được âm.");

        RuleFor(x => x.MaxDiscountAmount)
            .GreaterThan(0).WithMessage("Mức giảm tối đa phải lớn hơn 0.")
            .When(x => x.MaxDiscountAmount.HasValue);

        RuleFor(x => x)
            .Must(x => !(x.IsStackable && x.IsExclusive))
            .WithMessage("Không thể vừa cho phép cộng dồn vừa đánh dấu độc quyền.");

        RuleFor(x => x)
            .Must(ValidateConditionsJson)
            .WithMessage("Cấu hình ConditionsJson không hợp lệ cho loại khuyến mãi đã chọn.");

        RuleFor(x => x.AppliesTo)
            .Must(a => Enum.TryParse<PromotionAppliesTo>(a, true, out var parsed) && Enum.IsDefined(parsed))
            .WithMessage("Phạm vi áp dụng không hợp lệ.");

        RuleFor(x => x.Status)
            .Must(s => Enum.TryParse<PromotionStatus>(s, true, out var parsed) && Enum.IsDefined(parsed))
            .WithMessage("Trạng thái không hợp lệ.");

        RuleFor(x => x)
            .Must(x => !x.ValidFrom.HasValue || !x.ValidTo.HasValue || x.ValidFrom <= x.ValidTo)
            .WithMessage("Thời gian bắt đầu không được sau thời gian kết thúc.");

        RuleFor(x => x)
            .Must(x =>
            {
                if (string.Equals(x.AppliesTo, "Category", StringComparison.OrdinalIgnoreCase))
                {
                    return x.TargetCategoryIds != null && x.TargetCategoryIds.Count > 0;
                }
                if (string.Equals(x.AppliesTo, "SKU", StringComparison.OrdinalIgnoreCase))
                {
                    return x.TargetSkuIds != null && x.TargetSkuIds.Count > 0;
                }
                return true;
            })
            .WithMessage("Khuyến mãi theo Category hoặc SKU yêu cầu cung cấp danh sách mục tiêu áp dụng.");
    }

    private static bool ValidateConditionsJson(UpdatePromotionCommand cmd)
    {
        if (string.IsNullOrWhiteSpace(cmd.ConditionsJson))
            return true;

        try
        {
            if (string.Equals(cmd.Type, nameof(PromotionType.BuyXGetY), StringComparison.OrdinalIgnoreCase))
            {
                var cond = JsonSerializer.Deserialize<BuyXGetYCondition>(cmd.ConditionsJson, JsonOptions);
                return cond != null && cond.BuyQuantity >= 1 && cond.GetQuantity >= 1 && cond.DiscountPercent is >= 0 and <= 100;
            }

            if (string.Equals(cmd.Type, nameof(PromotionType.HappyHour), StringComparison.OrdinalIgnoreCase))
            {
                var cond = JsonSerializer.Deserialize<HappyHourCondition>(cmd.ConditionsJson, JsonOptions);
                return cond != null;
            }

            return true;
        }
        catch
        {
            return false;
        }
    }
}
