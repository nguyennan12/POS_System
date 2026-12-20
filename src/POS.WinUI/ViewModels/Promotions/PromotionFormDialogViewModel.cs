using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using POS.Contracts.V1.Promotions;

namespace POS.WinUI.ViewModels.Promotions;

public record PromotionTypeOption(string Code, string DisplayName);

public sealed partial class PromotionFormDialogViewModel : ObservableObject
{
    public Guid? Id { get; }
    public bool IsEdit => Id.HasValue;
    public string DialogTitle => IsEdit ? "Cập nhật chương trình khuyến mãi" : "Tạo chương trình khuyến mãi mới";
    public string DialogSubtitle => IsEdit ? "Điều chỉnh mức giảm giá, điều kiện áp dụng và thời hạn" : "Thiết lập quy tắc giảm giá tự động hoặc giờ vàng cho khách mua hàng";

    public IReadOnlyList<PromotionTypeOption> TypeOptions { get; } =
    [
        new("CartPercent", "Giảm theo % tổng đơn"),
        new("CartFixed", "Giảm tiền cố định trên đơn"),
        new("PercentSku", "Giảm % theo sản phẩm / danh mục"),
        new("FixedSku", "Giảm tiền theo sản phẩm / danh mục"),
        new("BuyXGetY", "Mua X tặng Y"),
        new("HappyHour", "Giờ vàng (Happy Hour)")
    ];

    [ObservableProperty] private string _name = string.Empty;
    [ObservableProperty] private PromotionTypeOption _selectedType;
    [ObservableProperty] private string _valueText = string.Empty;
    [ObservableProperty] private string _minOrderAmountText = "0";
    [ObservableProperty] private string? _maxDiscountAmountText;
    [ObservableProperty] private string? _conditionsJson;
    [ObservableProperty] private DateTime? _validFrom = DateTime.Today;
    [ObservableProperty] private DateTime? _validTo;
    [ObservableProperty] private bool _isStackable;
    [ObservableProperty] private bool _isExclusive;
    [ObservableProperty] private int _priority;
    [ObservableProperty] private string _appliesTo = "All";
    [ObservableProperty] private string _status = "Active";
    [ObservableProperty] private string? _errorMessage;
    [ObservableProperty] private bool _isSaving;
    private readonly IReadOnlyList<Guid>? _targetCategoryIds;
    private readonly IReadOnlyList<Guid>? _targetSkuIds;
    private readonly Guid? _promoStoreId;

    partial void OnIsStackableChanged(bool value)
    {
        if (value && IsExclusive)
            IsExclusive = false;
    }

    partial void OnIsExclusiveChanged(bool value)
    {
        if (value && IsStackable)
            IsStackable = false;
    }

    public PromotionFormDialogViewModel(PromotionDetailResponse? promo = null)
    {
        SelectedType = TypeOptions[0];

        if (promo != null)
        {
            Id = promo.Id;
            _promoStoreId = promo.StoreId == Guid.Empty ? null : promo.StoreId;
            Name = promo.Name;
            SelectedType = TypeOptions.FirstOrDefault(t => t.Code == promo.Type) ?? TypeOptions[0];
            ValueText = promo.Value.ToString("G29", CultureInfo.InvariantCulture);
            MinOrderAmountText = promo.MinOrderAmount.ToString("N0", CultureInfo.InvariantCulture);
            MaxDiscountAmountText = promo.MaxDiscountAmount.HasValue ? promo.MaxDiscountAmount.Value.ToString("N0", CultureInfo.InvariantCulture) : null;
            ConditionsJson = promo.ConditionsJson;
            Priority = promo.Priority;
            AppliesTo = promo.AppliesTo;
            _targetCategoryIds = promo.TargetCategoryIds;
            _targetSkuIds = promo.TargetSkuIds;
            ValidFrom = promo.ValidFrom.LocalDateTime.Date;
            ValidTo = promo.ValidTo.HasValue ? promo.ValidTo.Value.LocalDateTime.Date : null;
            IsStackable = promo.IsStackable;
            IsExclusive = promo.IsExclusive;
            Status = promo.Status;
        }
    }

    public bool Validate(out decimal value, out decimal minOrder, out decimal? maxDiscount)
    {
        value = 0;
        minOrder = 0;
        maxDiscount = null;
        ErrorMessage = null;

        var trimmedName = Name?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmedName) || trimmedName.Length < 3)
        {
            ErrorMessage = "Tên chương trình khuyến mãi bắt buộc nhập (tối thiểu 3 ký tự).";
            return false;
        }

        var rawValue = ValueText?.Replace(",", "").Trim() ?? string.Empty;
        var isBuyXGetY = SelectedType.Code == "BuyXGetY";
        if (!decimal.TryParse(rawValue, NumberStyles.Any, CultureInfo.InvariantCulture, out value) ||
            (isBuyXGetY ? value < 0 : value <= 0))
        {
            ErrorMessage = isBuyXGetY
                ? "Giá trị khuyến mãi phải lớn hơn hoặc bằng 0."
                : "Giá trị khuyến mãi phải là số dương lớn hơn 0.";
            return false;
        }

        if (SelectedType.Code is "CartPercent" or "PercentSku" or "HappyHour" && value > 100)
        {
            ErrorMessage = "Mức giảm chiết khấu theo phần trăm không được vượt quá 100%.";
            return false;
        }

        if (IsStackable && IsExclusive)
        {
            ErrorMessage = "Khuyến mãi không thể vừa cho phép cộng dồn vừa độc quyền.";
            return false;
        }

        if (!decimal.TryParse(MinOrderAmountText.Replace(",", "").Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out minOrder) || minOrder < 0)
        {
            ErrorMessage = "Giá trị đơn hàng tối thiểu phải là số không âm (>= 0).";
            return false;
        }

        if (!string.IsNullOrWhiteSpace(MaxDiscountAmountText))
        {
            if (decimal.TryParse(MaxDiscountAmountText.Replace(",", "").Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out var parsedMax) && parsedMax > 0)
            {
                maxDiscount = parsedMax;
            }
            else
            {
                ErrorMessage = "Mức giảm tối đa (nếu có) phải là một số tiền hợp lệ lớn hơn 0.";
                return false;
            }
        }

        if (ValidFrom.HasValue && ValidTo.HasValue && ValidTo.Value.Date < ValidFrom.Value.Date)
        {
            ErrorMessage = "Ngày kết thúc chương trình phải lớn hơn hoặc bằng ngày bắt đầu.";
            return false;
        }

        return true;
    }

    private static DateTimeOffset? ToLocalStartOfDay(DateTime? date)
        => date.HasValue
            ? new DateTimeOffset(DateTime.SpecifyKind(date.Value.Date, DateTimeKind.Local))
            : null;

    private static DateTimeOffset? ToLocalEndOfDay(DateTime? date)
        => date.HasValue
            ? new DateTimeOffset(DateTime.SpecifyKind(date.Value.Date.AddHours(23).AddMinutes(59).AddSeconds(59), DateTimeKind.Local))
            : null;

    public CreatePromotionRequest ToCreateRequest(decimal value, decimal minOrder, decimal? maxDiscount, Guid? storeId = null) => new(
        Name: Name.Trim(),
        Type: SelectedType.Code,
        Value: value,
        MinOrderAmount: minOrder,
        MaxDiscountAmount: maxDiscount,
        ConditionsJson: string.IsNullOrWhiteSpace(ConditionsJson) ? null : ConditionsJson.Trim(),
        Priority: Priority,
        IsStackable: IsStackable,
        IsExclusive: IsExclusive,
        AppliesTo: AppliesTo,
        ValidFrom: ToLocalStartOfDay(ValidFrom),
        ValidTo: ToLocalEndOfDay(ValidTo),
        TargetCategoryIds: _targetCategoryIds,
        TargetSkuIds: _targetSkuIds,
        StoreId: storeId ?? _promoStoreId
    );

    public UpdatePromotionRequest ToUpdateRequest(decimal value, decimal minOrder, decimal? maxDiscount, Guid? storeId = null) => new(
        Name: Name.Trim(),
        Type: SelectedType.Code,
        Value: value,
        MinOrderAmount: minOrder,
        MaxDiscountAmount: maxDiscount,
        ConditionsJson: string.IsNullOrWhiteSpace(ConditionsJson) ? null : ConditionsJson.Trim(),
        Priority: Priority,
        IsStackable: IsStackable,
        IsExclusive: IsExclusive,
        AppliesTo: AppliesTo,
        ValidFrom: ToLocalStartOfDay(ValidFrom),
        ValidTo: ToLocalEndOfDay(ValidTo),
        Status: Status,
        TargetCategoryIds: _targetCategoryIds,
        TargetSkuIds: _targetSkuIds,
        StoreId: storeId ?? _promoStoreId
    );
}
