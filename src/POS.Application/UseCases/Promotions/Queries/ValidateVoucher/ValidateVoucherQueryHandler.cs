using System.Text.Json;
using MediatR;
using POS.Application.Abstractions.Persistence;
using POS.Domain.Common;
using POS.Domain.Promotions.Enums;
using POS.Domain.Promotions.Services.Models;

namespace POS.Application.UseCases.Promotions.Queries.ValidateVoucher;

public class ValidateVoucherQueryHandler(
    IVoucherRepository voucherRepository,
    ICustomerRepository customerRepository,
    IStoreRepository? storeRepository = null)
    : IRequestHandler<ValidateVoucherQuery, Result<ValidateVoucherResultDto>>
{
    public async Task<Result<ValidateVoucherResultDto>> Handle(ValidateVoucherQuery request, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var normalizedCode = request.Code.Trim().ToUpper();

        var voucher = await voucherRepository.GetByCodeWithPromotionAsync(normalizedCode, cancellationToken);
        if (voucher is null)
        {
            return new ValidateVoucherResultDto(
                IsValid: false,
                ErrorMessage: "Mã giảm giá không tồn tại.",
                DiscountAmount: 0,
                VoucherCode: normalizedCode,
                PromotionId: null,
                PromotionName: null
            );
        }

        if (!voucher.IsActive)
        {
            return new ValidateVoucherResultDto(
                IsValid: false,
                ErrorMessage: "Mã giảm giá đang bị tạm khóa.",
                DiscountAmount: 0,
                VoucherCode: voucher.Code,
                PromotionId: voucher.PromotionId,
                PromotionName: voucher.Promotion?.Name
            );
        }

        if (voucher.ExpiresAt.HasValue && now > voucher.ExpiresAt.Value)
        {
            return new ValidateVoucherResultDto(
                IsValid: false,
                ErrorMessage: "Mã giảm giá đã hết hạn sử dụng.",
                DiscountAmount: 0,
                VoucherCode: voucher.Code,
                PromotionId: voucher.PromotionId,
                PromotionName: voucher.Promotion?.Name
            );
        }

        if (voucher.UsedCount >= voucher.MaxUses)
        {
            return new ValidateVoucherResultDto(
                IsValid: false,
                ErrorMessage: "Mã giảm giá đã hết lượt sử dụng.",
                DiscountAmount: 0,
                VoucherCode: voucher.Code,
                PromotionId: voucher.PromotionId,
                PromotionName: voucher.Promotion?.Name
            );
        }

        if (request.CustomerId.HasValue)
        {
            var customer = await customerRepository.GetEntityByIdAsync(request.CustomerId.Value, cancellationToken);
            if (customer is null || !customer.IsActive)
            {
                return new ValidateVoucherResultDto(
                    IsValid: false,
                    ErrorMessage: "Khách hàng không tồn tại hoặc đã bị tạm ngưng.",
                    DiscountAmount: 0,
                    VoucherCode: voucher.Code,
                    PromotionId: voucher.PromotionId,
                    PromotionName: voucher.Promotion?.Name
                );
            }

            var customerUsageCount = await voucherRepository.GetCustomerUsageCountAsync(
                voucher.Id, request.CustomerId.Value, cancellationToken);

            if (customerUsageCount >= voucher.PerCustomerLimit)
            {
                return new ValidateVoucherResultDto(
                    IsValid: false,
                    ErrorMessage: "Khách hàng đã dùng hết số lượt cho phép với mã giảm giá này.",
                    DiscountAmount: 0,
                    VoucherCode: voucher.Code,
                    PromotionId: voucher.PromotionId,
                    PromotionName: voucher.Promotion?.Name
                );
            }
        }

        var promotion = voucher.Promotion;
        if (promotion is null || promotion.Status != PromotionStatus.Active || !promotion.IsActiveAt(now))
        {
            return new ValidateVoucherResultDto(
                IsValid: false,
                ErrorMessage: "Chương trình khuyến mãi không còn hiệu lực.",
                DiscountAmount: 0,
                VoucherCode: voucher.Code,
                PromotionId: voucher.PromotionId,
                PromotionName: voucher.Promotion?.Name
            );
        }

        if (request.StoreId.HasValue && promotion.StoreId != Guid.Empty && promotion.StoreId != request.StoreId.Value)
        {
            return new ValidateVoucherResultDto(
                IsValid: false,
                ErrorMessage: "Mã giảm giá không áp dụng cho cửa hàng này.",
                DiscountAmount: 0,
                VoucherCode: voucher.Code,
                PromotionId: voucher.PromotionId,
                PromotionName: voucher.Promotion?.Name
            );
        }

        if (request.OrderSubtotal < promotion.MinOrderAmount)
        {
            return new ValidateVoucherResultDto(
                IsValid: false,
                ErrorMessage: $"Đơn hàng chưa đạt giá trị tối thiểu {promotion.MinOrderAmount:N0} đ để áp dụng mã giảm giá.",
                DiscountAmount: 0,
                VoucherCode: voucher.Code,
                PromotionId: voucher.PromotionId,
                PromotionName: voucher.Promotion?.Name
            );
        }

        if (promotion.Type == PromotionType.HappyHour && !string.IsNullOrWhiteSpace(promotion.ConditionsJson))
        {
            bool happyHourMatched = true;
            try
            {
                var condition = JsonSerializer.Deserialize<HappyHourCondition>(
                    promotion.ConditionsJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                if (condition != null)
                {
                    var tzId = (request.StoreId.HasValue && storeRepository != null)
                        ? (await storeRepository.GetByIdAsync(request.StoreId.Value, cancellationToken))?.Timezone
                        : "Asia/Ho_Chi_Minh";
                    TimeZoneInfo tz;
                    try { tz = TimeZoneInfo.FindSystemTimeZoneById(string.IsNullOrWhiteSpace(tzId) ? "Asia/Ho_Chi_Minh" : tzId); }
                    catch { tz = TimeZoneInfo.Utc; }

                    var localNow = TimeZoneInfo.ConvertTimeFromUtc(now, tz);
                    var timeOfDay = localNow.TimeOfDay;
                    var effectiveDay = localNow.DayOfWeek;

                    if (condition.StartTime.HasValue && condition.EndTime.HasValue)
                    {
                        if (condition.StartTime.Value <= condition.EndTime.Value)
                        {
                            if (timeOfDay < condition.StartTime.Value || timeOfDay > condition.EndTime.Value)
                                happyHourMatched = false;
                        }
                        else
                        {
                            if (timeOfDay < condition.StartTime.Value && timeOfDay > condition.EndTime.Value)
                                happyHourMatched = false;
                            else if (timeOfDay <= condition.EndTime.Value)
                                effectiveDay = (DayOfWeek)(((int)localNow.DayOfWeek + 6) % 7);
                        }
                    }
                    else
                    {
                        if (condition.StartTime.HasValue && timeOfDay < condition.StartTime.Value)
                            happyHourMatched = false;
                        if (condition.EndTime.HasValue && timeOfDay > condition.EndTime.Value)
                            happyHourMatched = false;
                    }

                    if (happyHourMatched && condition.DaysOfWeek is { Count: > 0 } && !condition.DaysOfWeek.Contains(effectiveDay))
                        happyHourMatched = false;
                }
            }
            catch
            {
                happyHourMatched = false;
            }

            if (!happyHourMatched)
            {
                return new ValidateVoucherResultDto(
                    IsValid: false,
                    ErrorMessage: "Mã giảm giá hiện không nằm trong khung giờ vàng áp dụng.",
                    DiscountAmount: 0,
                    VoucherCode: voucher.Code,
                    PromotionId: voucher.PromotionId,
                    PromotionName: voucher.Promotion?.Name
                );
            }
        }

        decimal discount = 0;
        if (promotion.Type == PromotionType.CartPercent || promotion.Type == PromotionType.HappyHour)
        {
            discount = Math.Round(request.OrderSubtotal * (promotion.Value / 100m), 2);
            if (promotion.MaxDiscountAmount.HasValue && discount > promotion.MaxDiscountAmount.Value)
            {
                discount = promotion.MaxDiscountAmount.Value;
            }
        }
        else if (promotion.Type == PromotionType.CartFixed)
        {
            discount = Math.Min(promotion.Value, request.OrderSubtotal);
        }
        else
        {
            // SKU-level promotions (PercentSku, FixedSku, BuyXGetY) depend on specific cart items
            // and are evaluated on the order via ApplyVoucherCommand.
            discount = 0;
        }

        discount = Math.Min(discount, request.OrderSubtotal);
        discount = Math.Max(0, discount);

        return new ValidateVoucherResultDto(
            IsValid: true,
            ErrorMessage: null,
            DiscountAmount: discount,
            VoucherCode: voucher.Code,
            PromotionId: promotion.Id,
            PromotionName: promotion.Name
        );
    }
}
