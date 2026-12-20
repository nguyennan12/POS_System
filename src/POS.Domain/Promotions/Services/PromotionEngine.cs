using System.Text.Json;
using POS.Domain.Promotions.Enums;
using POS.Domain.Promotions.Services.Models;

namespace POS.Domain.Promotions.Services;

public class PromotionEngine : IPromotionEngine
{
  private static readonly JsonSerializerOptions JsonOptions = new()
  {
    PropertyNameCaseInsensitive = true
  };

  /// <inheritdoc />
  public PromotionResult Evaluate(
      PromotionCart cart,
      IEnumerable<Promotion> activePromotions,
      DateTime now,
      Voucher? appliedVoucher = null)
  {
    if (cart.Items == null || cart.Items.Count == 0 || cart.Subtotal <= 0)
    {
      return new PromotionResult(
          Subtotal: 0,
          TotalDiscount: 0,
          GrandTotal: 0,
          AppliedPromotions: [],
          ItemDiscounts: [],
          OrderDiscounts: []);
    }

    // 1. Chuẩn bị trạng thái làm việc cho các item trong giỏ hàng
    var workingItems = cart.Items.Select(i => new WorkingCartItem(
        SkuId: i.SkuId,
        SkuCode: i.SkuCode,
        CategoryId: i.CategoryId,
        Quantity: i.Quantity,
        UnitPrice: i.UnitPrice,
        OriginalLineTotal: i.OriginalLineTotal
    )).ToList();

    // 2. Lọc các khuyến mãi thỏa điều kiện tiên quyết (Status, Time, Store, MinOrderAmount, HappyHour)
    var eligiblePromotions = activePromotions
        .Where(p => IsEligible(p, cart, now, appliedVoucher))
        .OrderByDescending(p => p.Priority)
        .ThenBy(p => IsLineLevelPromotion(p) ? 0 : 1)
        .ToList();

    var appliedPromotions = new List<AppliedPromotionResult>();
    var orderDiscounts = new List<OrderDiscountDto>();

    bool hasExclusiveApplied = false;
    bool hasNonStackableLineApplied = false;
    bool hasNonStackableCartApplied = false;

    // 3. Đánh giá theo thứ tự Priority giảm dần (Line-level ưu tiên trước Cart-level khi bằng Priority)
    foreach (var promo in eligiblePromotions)
    {
      if (hasExclusiveApplied)
        break;

      if (promo.IsExclusive && appliedPromotions.Count > 0)
        continue; // Exclusive không thể đi cùng KM khác đã áp dụng

      bool isLine = IsLineLevelPromotion(promo);
      if (isLine)
      {
        if (!promo.IsStackable && hasNonStackableLineApplied)
          continue;

        var discount = ApplyLinePromotion(promo, workingItems, appliedVoucher);
        if (discount > 0)
        {
          appliedPromotions.Add(new AppliedPromotionResult(
              PromotionId: promo.Id,
              PromotionName: promo.Name,
              Type: promo.Type,
              DiscountAmount: discount,
              Description: $"Áp dụng khuyến mãi {promo.Name}",
              VoucherId: appliedVoucher?.PromotionId == promo.Id ? appliedVoucher.Id : null));

          orderDiscounts.Add(new OrderDiscountDto(
              Id: Guid.NewGuid(),
              PromotionId: promo.Id,
              VoucherId: appliedVoucher?.PromotionId == promo.Id ? appliedVoucher.Id : null,
              DiscountAmount: discount,
              Description: promo.Name,
              AppliedAt: DateTimeOffset.UtcNow));

          if (promo.IsExclusive)
          {
            hasExclusiveApplied = true;
            break;
          }

          if (!promo.IsStackable)
          {
            hasNonStackableLineApplied = true;
          }
        }
      }
      else
      {
        if (!promo.IsStackable && hasNonStackableCartApplied)
          continue;

        var eligibleCartItems = FilterEligibleItems(promo, workingItems)
            .Where(i => i.RemainingAmount > 0)
            .ToList();

        decimal eligibleSubtotal = eligibleCartItems.Sum(i => i.RemainingAmount);
        if (eligibleSubtotal <= 0)
          continue;

        var discount = ApplyCartPromotion(promo, eligibleCartItems, eligibleSubtotal);
        if (discount > 0)
        {
          appliedPromotions.Add(new AppliedPromotionResult(
              PromotionId: promo.Id,
              PromotionName: promo.Name,
              Type: promo.Type,
              DiscountAmount: discount,
              Description: $"Áp dụng khuyến mãi toàn đơn {promo.Name}",
              VoucherId: appliedVoucher?.PromotionId == promo.Id ? appliedVoucher.Id : null));

          orderDiscounts.Add(new OrderDiscountDto(
              Id: Guid.NewGuid(),
              PromotionId: promo.Id,
              VoucherId: appliedVoucher?.PromotionId == promo.Id ? appliedVoucher.Id : null,
              DiscountAmount: discount,
              Description: promo.Name,
              AppliedAt: DateTimeOffset.UtcNow));

          if (promo.IsExclusive)
          {
            hasExclusiveApplied = true;
            break;
          }

          if (!promo.IsStackable)
          {
            hasNonStackableCartApplied = true;
          }
        }
      }
    }

    // 5. Tổng kết và bảo toàn các bất biến nghiệp vụ
    decimal totalDiscount = Math.Min(cart.Subtotal, appliedPromotions.Sum(p => p.DiscountAmount));
    decimal grandTotal = Math.Max(0, cart.Subtotal - totalDiscount);

    var itemDiscounts = workingItems.Select(i => new CartItemDiscountResult(
        SkuId: i.SkuId,
        OriginalLineTotal: i.OriginalLineTotal,
        DiscountAmount: i.DiscountAmount,
        FinalLineTotal: Math.Max(0, i.OriginalLineTotal - i.DiscountAmount)
    )).ToList();

    return new PromotionResult(
        Subtotal: cart.Subtotal,
        TotalDiscount: totalDiscount,
        GrandTotal: grandTotal,
        AppliedPromotions: appliedPromotions,
        ItemDiscounts: itemDiscounts,
        OrderDiscounts: orderDiscounts);
  }

  ///  Determines whether a promotion applies at the cart-line level.</summary>
  private static bool IsLineLevelPromotion(Promotion promo)
  {
    return promo.Type switch
    {
      PromotionType.PercentSku => true,
      PromotionType.FixedSku => true,
      PromotionType.BuyXGetY => true,
      PromotionType.HappyHour => promo.AppliesTo != PromotionAppliesTo.All,
      _ => false
    };
  }

  ///  Checks the promotion's active window, store, threshold, schedule, and targets.</summary>
  private static bool IsEligible(Promotion promo, PromotionCart cart, DateTime now, Voucher? appliedVoucher)
  {
    if (!promo.IsActiveAt(now))
      return false;

    if (promo.StoreId != Guid.Empty && promo.StoreId != cart.StoreId)
      return false;

    if (cart.Subtotal < promo.MinOrderAmount)
      return false;

    // Kiểm tra HappyHour điều kiện giờ trong ngày và ngày trong tuần theo giờ địa phương cửa hàng
    if (promo.Type == PromotionType.HappyHour && !string.IsNullOrWhiteSpace(promo.ConditionsJson))
    {
      try
      {
        var condition = JsonSerializer.Deserialize<HappyHourCondition>(promo.ConditionsJson, JsonOptions);
        if (condition is not null)
        {
          var localNow = now + (cart.StoreUtcOffset ?? TimeSpan.Zero);
          var timeOfDay = localNow.TimeOfDay;
          var effectiveDay = localNow.DayOfWeek;

          if (condition.StartTime.HasValue && condition.EndTime.HasValue)
          {
            if (condition.StartTime.Value <= condition.EndTime.Value)
            {
              if (timeOfDay < condition.StartTime.Value || timeOfDay > condition.EndTime.Value)
                return false;
            }
            else
            {
              // Khung giờ qua đêm (ví dụ 22:00 -> 02:00)
              if (timeOfDay < condition.StartTime.Value && timeOfDay > condition.EndTime.Value)
                return false;
              if (timeOfDay <= condition.EndTime.Value)
                effectiveDay = (DayOfWeek)(((int)localNow.DayOfWeek + 6) % 7);
            }
          }
          else
          {
            if (condition.StartTime.HasValue && timeOfDay < condition.StartTime.Value)
              return false;
            if (condition.EndTime.HasValue && timeOfDay > condition.EndTime.Value)
              return false;
          }

          if (condition.DaysOfWeek is { Count: > 0 } && !condition.DaysOfWeek.Contains(effectiveDay))
            return false;
        }
      }
      catch
      {
        return false;
      }
    }

    // Kiểm tra target SKU hoặc Category
    if (promo.AppliesTo == PromotionAppliesTo.SKU)
    {
      var targetSkuIds = promo.Targets.Where(t => t.SkuId.HasValue).Select(t => t.SkuId!.Value).ToHashSet();
      if (targetSkuIds.Count > 0 && !cart.Items.Any(i => targetSkuIds.Contains(i.SkuId)))
        return false;
    }
    else if (promo.AppliesTo == PromotionAppliesTo.Category)
    {
      var targetCategoryIds = promo.Targets.Where(t => t.CategoryId.HasValue).Select(t => t.CategoryId!.Value).ToHashSet();
      if (targetCategoryIds.Count > 0 && !cart.Items.Any(i => targetCategoryIds.Contains(i.CategoryId)))
        return false;
    }

    return true;
  }

  ///  Applies a line-level promotion and returns its total discount.</summary>
  private static decimal ApplyLinePromotion(
      Promotion promo,
      List<WorkingCartItem> items,
      Voucher? appliedVoucher)
  {
    var eligibleItems = FilterEligibleItems(promo, items);
    if (eligibleItems.Count == 0)
      return 0;

    var promoAdded = new Dictionary<WorkingCartItem, decimal>();

    static void StageDiscount(Dictionary<WorkingCartItem, decimal> staged, WorkingCartItem item, decimal amount)
    {
      if (amount <= 0) return;
      staged[item] = staged.TryGetValue(item, out var existing) ? existing + amount : amount;
    }

    switch (promo.Type)
    {
      case PromotionType.PercentSku:
        {
          decimal rate = Math.Max(0m, promo.Value / 100m);
          foreach (var item in eligibleItems)
          {
            if (item.RemainingAmount <= 0) continue;
            decimal itemDiscount = Math.Round(item.RemainingAmount * rate, 2);
            itemDiscount = Math.Min(itemDiscount, item.RemainingAmount);
            StageDiscount(promoAdded, item, itemDiscount);
          }
          break;
        }

      case PromotionType.FixedSku:
        {
          decimal fixedValue = Math.Max(0m, promo.Value);
          foreach (var item in eligibleItems)
          {
            if (item.RemainingAmount <= 0) continue;
            decimal itemDiscount = Math.Min(item.RemainingAmount, Math.Round(fixedValue * item.Quantity, 2));
            StageDiscount(promoAdded, item, itemDiscount);
          }
          break;
        }

      case PromotionType.BuyXGetY:
        {
          var condition = ParseBuyXGetYCondition(promo.ConditionsJson);
          int buyQty = Math.Max(1, condition.BuyQuantity);
          int getQty = Math.Max(1, condition.GetQuantity);
          decimal discountPercent = Math.Clamp(condition.DiscountPercent > 0 ? condition.DiscountPercent : 100m, 0m, 100m);

          if (condition.FreeSkuId.HasValue)
          {
            // Mua SKU A tặng SKU B (loại trừ SKU tặng khỏi số lượng mua điều kiện nếu cùng target)
            var giftItem = items.FirstOrDefault(i => i.SkuId == condition.FreeSkuId.Value);
            var qualifyingOtherQty = eligibleItems
                .Where(i => i.SkuId != condition.FreeSkuId.Value)
                .Sum(i => i.Quantity);

            if (giftItem != null && giftItem.RemainingAmount > 0)
            {
              decimal freeUnits;
              if (qualifyingOtherQty > 0)
              {
                int sets = (int)Math.Floor(qualifyingOtherQty / buyQty);
                freeUnits = Math.Min(giftItem.Quantity, sets * getQty);
              }
              else if (eligibleItems.Any(i => i.SkuId == condition.FreeSkuId.Value))
              {
                int groupSize = buyQty + getQty;
                int sets = (int)Math.Floor(giftItem.Quantity / groupSize);
                freeUnits = sets * getQty;
              }
              else
              {
                freeUnits = 0;
              }

              decimal giftDiscount = Math.Round(freeUnits * giftItem.UnitPrice * (discountPercent / 100m), 2);
              giftDiscount = Math.Min(giftDiscount, giftItem.RemainingAmount);
              StageDiscount(promoAdded, giftItem, giftDiscount);
            }
          }
          else
          {
            // Mua X tặng Y trên cùng sản phẩm
            int groupSize = buyQty + getQty;
            foreach (var item in eligibleItems)
            {
              if (item.RemainingAmount <= 0) continue;
              int sets = (int)Math.Floor(item.Quantity / groupSize);
              decimal freeUnits = sets * getQty;
              decimal itemDiscount = Math.Round(freeUnits * item.UnitPrice * (discountPercent / 100m), 2);
              itemDiscount = Math.Min(itemDiscount, item.RemainingAmount);
              StageDiscount(promoAdded, item, itemDiscount);
            }
          }
          break;
        }

      case PromotionType.HappyHour:
        {
          // HappyHour áp dụng theo dòng hàng
          decimal rate = Math.Max(0m, promo.Value / 100m);
          foreach (var item in eligibleItems)
          {
            if (item.RemainingAmount <= 0) continue;
            decimal itemDiscount = Math.Round(item.RemainingAmount * rate, 2);
            itemDiscount = Math.Min(itemDiscount, item.RemainingAmount);
            StageDiscount(promoAdded, item, itemDiscount);
          }
          break;
        }
    }

    decimal totalPromoDiscount = promoAdded.Values.Sum();

    // Áp dụng trần giảm tối đa chỉ trên phần giảm giá của chính khuyến mãi này (kể cả giftItem)
    if (promo.MaxDiscountAmount.HasValue && totalPromoDiscount > promo.MaxDiscountAmount.Value)
    {
      decimal excess = totalPromoDiscount - promo.MaxDiscountAmount.Value;
      foreach (var key in promoAdded.Keys.ToList())
      {
        if (excess <= 0) break;
        decimal reduce = Math.Min(excess, promoAdded[key]);
        promoAdded[key] -= reduce;
        excess -= reduce;
      }
      totalPromoDiscount = promoAdded.Values.Sum();
    }

    foreach (var (item, amount) in promoAdded)
    {
      item.DiscountAmount += amount;
    }

    return totalPromoDiscount;
  }

  ///  Applies a cart-level promotion across the eligible item balances.</summary>
  private static decimal ApplyCartPromotion(
      Promotion promo,
      List<WorkingCartItem> eligibleItems,
      decimal eligibleSubtotal)
  {
    decimal discount = 0;

    if (promo.Type == PromotionType.CartPercent || promo.Type == PromotionType.HappyHour)
    {
      decimal rate = Math.Max(0m, promo.Value / 100m);
      discount = Math.Round(eligibleSubtotal * rate, 2);
    }
    else if (promo.Type == PromotionType.CartFixed)
    {
      discount = Math.Max(0m, promo.Value);
    }

    discount = Math.Min(discount, eligibleSubtotal);

    if (promo.MaxDiscountAmount.HasValue)
    {
      discount = Math.Min(discount, Math.Max(0m, promo.MaxDiscountAmount.Value));
    }

    if (discount <= 0)
      return 0;

    // Phân bổ chiết khấu tỷ lệ thuận theo giá trị còn lại của các dòng trong nhóm target
    decimal allocated = 0;

    for (int idx = 0; idx < eligibleItems.Count; idx++)
    {
      var item = eligibleItems[idx];
      decimal share;
      if (idx == eligibleItems.Count - 1)
      {
        share = Math.Max(0m, discount - allocated); // Đảm bảo không âm
      }
      else
      {
        share = Math.Round(discount * (item.RemainingAmount / eligibleSubtotal), 2);
      }

      share = Math.Clamp(share, 0m, item.RemainingAmount);
      item.DiscountAmount += share;
      allocated += share;
    }

    return allocated;
  }

  ///  Returns the cart items targeted by the promotion.</summary>
  private static List<WorkingCartItem> FilterEligibleItems(Promotion promo, List<WorkingCartItem> items)
  {
    if (promo.AppliesTo == PromotionAppliesTo.All)
      return items;

    if (promo.AppliesTo == PromotionAppliesTo.SKU)
    {
      var skuIds = promo.Targets.Where(t => t.SkuId.HasValue).Select(t => t.SkuId!.Value).ToHashSet();
      return items.Where(i => skuIds.Contains(i.SkuId)).ToList();
    }

    if (promo.AppliesTo == PromotionAppliesTo.Category)
    {
      var categoryIds = promo.Targets.Where(t => t.CategoryId.HasValue).Select(t => t.CategoryId!.Value).ToHashSet();
      return items.Where(i => categoryIds.Contains(i.CategoryId)).ToList();
    }

    return items;
  }

  ///  Parses a buy-X-get-Y condition, falling back to safe defaults.</summary>
  private static BuyXGetYCondition ParseBuyXGetYCondition(string? json)
  {
    if (string.IsNullOrWhiteSpace(json))
      return new BuyXGetYCondition();

    try
    {
      return JsonSerializer.Deserialize<BuyXGetYCondition>(json, JsonOptions) ?? new BuyXGetYCondition();
    }
    catch
    {
      return new BuyXGetYCondition();
    }
  }

  ///  Tracks mutable discount state for a cart item during evaluation.</summary>
  private sealed class WorkingCartItem(
      Guid SkuId,
      string SkuCode,
      Guid CategoryId,
      decimal Quantity,
      decimal UnitPrice,
      decimal OriginalLineTotal)
  {
    public Guid SkuId { get; } = SkuId;
    public string SkuCode { get; } = SkuCode;
    public Guid CategoryId { get; } = CategoryId;
    public decimal Quantity { get; } = Quantity;
    public decimal UnitPrice { get; } = UnitPrice;
    public decimal OriginalLineTotal { get; } = OriginalLineTotal;
    public decimal DiscountAmount { get; set; } = 0;
    public decimal RemainingAmount => Math.Max(0, OriginalLineTotal - DiscountAmount);
  }
}
