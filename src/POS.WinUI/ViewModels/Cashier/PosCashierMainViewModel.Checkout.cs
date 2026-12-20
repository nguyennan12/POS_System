using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using POS.Contracts.V1.Orders;
using POS.WinUI.Core.Models;

using POS.WinUI.Core.Models.Cfd;

namespace POS.WinUI.ViewModels.Cashier;

public partial class PosCashierMainViewModel
{
  // ════════════════════ PAYMENT MODAL & CHECKOUT ORCHESTRATION ════════════════════

  [ObservableProperty]
  private bool _isPaymentModalOpen = false;

  [ObservableProperty]
  private bool _isProcessingCheckout = false;

  [ObservableProperty]
  private bool _shouldPrintReceipt = true;

  /// <summary>
  /// Mở Dialog Thanh toán khi bấm nút Thanh toán hoặc F1
  /// </summary>
  [RelayCommand]
  private void Checkout()
  {
    if (CartItems.Count == 0)
    {
      ShowWarning("Giỏ hàng đang trống! Vui lòng chọn sản phẩm trước khi thanh toán.");
      return;
    }

    if (CurrentShiftId == null)
    {
      ShowError("Chưa mở ca làm việc! Vui lòng kiểm tra lại ca bán hàng.");
      return;
    }

    // Khởi tạo điểm dùng trong checkout
    var basePayable = Math.Max(0, SubTotal - VoucherDiscount);
    var redemptionRate = CustomerPointRedemptionRate > 0 ? CustomerPointRedemptionRate : 1000m;
    var maxPointsForBill = (decimal)Math.Ceiling((double)(basePayable / redemptionRate));
    MaxRedeemablePoints = Math.Min(CustomerLoyaltyPoints, maxPointsForBill);

    if (HasSelectedCustomer && CustomerLoyaltyPoints > 0 && UseLoyaltyPoints)
    {
      PointsToRedeem = Math.Min(CustomerLoyaltyPoints, (int)Math.Ceiling(LoyaltyDiscount / redemptionRate));
    }
    else
    {
      PointsToRedeem = 0;
    }
    PointsToRedeemInput = PointsToRedeem.ToString("N0", CultureInfo.InvariantCulture);
    RecalculatePoints();

    // Mặc định chọn tiền mặt và gán sẵn tiền khách đưa = Tổng tiền
    SelectedPaymentMethod = "Cash";
    UpdatePaymentMethodInfo("Cash");
    IsSplitPayment = false;

    TenderedCash = GrandTotal;
    TenderedCashInput = GrandTotal.ToString("N0", CultureInfo.InvariantCulture);
    ChangeAmount = 0;

    // Khởi tạo danh sách Split Payments với phương thức mặc định
    InitializeSplitPayments();

    OnPropertyChanged(nameof(HasCustomerPoints));
    OnPropertyChanged(nameof(HasPointsDiscount));
    OnPropertyChanged(nameof(HasVoucherDiscount));

    IsPaymentModalOpen = true;
    SyncPaymentToCfd();
  }

  [RelayCommand]
  private void ClosePaymentModal()
  {
    IsPaymentModalOpen = false;
    _ = _cfdSyncService.ClosePaymentAsync();
    SyncToCfd();
  }

  public void SyncPaymentToCfd(bool isCompleted = false)
  {
    if (!IsPaymentModalOpen && !isCompleted) return;

    var method = SelectedPaymentMethod ?? "Cash";
    var isSplit = IsSplitPayment;

    string? qrUrl = null;
    string? activeSplitQrMethod = null;
    decimal splitQrAmount = 0;

    if (isSplit)
    {
      var vietQrItem = SplitPayments.FirstOrDefault(p => p.Method == "VietQR");
      var momoItem = SplitPayments.FirstOrDefault(p => p.Method == "MoMo");

      if (vietQrItem != null && vietQrItem.Amount > 0)
      {
        activeSplitQrMethod = "VietQR";
        splitQrAmount = vietQrItem.Amount;
        qrUrl = $"https://img.vietqr.io/image/{VietQrBankName}-{VietQrAccountNo}-compact2.png?amount={(long)vietQrItem.Amount}&addInfo={VietQrTransferContent}&accountName={Uri.EscapeDataString(VietQrAccountName)}";
      }
      else if (momoItem != null && momoItem.Amount > 0)
      {
        activeSplitQrMethod = "MoMo";
        splitQrAmount = momoItem.Amount;
        qrUrl = $"2|99|{VietQrAccountNo}|{VietQrAccountName}|pos@store.vn|0|0|{(long)momoItem.Amount}|{VietQrTransferContent}|transfer_myqr";
      }
      else if (vietQrItem != null)
      {
        activeSplitQrMethod = "VietQR";
        splitQrAmount = vietQrItem.Amount;
        qrUrl = $"https://img.vietqr.io/image/{VietQrBankName}-{VietQrAccountNo}-compact2.png?amount={(long)vietQrItem.Amount}&addInfo={VietQrTransferContent}&accountName={Uri.EscapeDataString(VietQrAccountName)}";
      }
      else if (momoItem != null)
      {
        activeSplitQrMethod = "MoMo";
        splitQrAmount = momoItem.Amount;
        qrUrl = $"2|99|{VietQrAccountNo}|{VietQrAccountName}|pos@store.vn|0|0|{(long)momoItem.Amount}|{VietQrTransferContent}|transfer_myqr";
      }
    }
    else
    {
      qrUrl = method switch
      {
        "VietQR" => $"https://img.vietqr.io/image/{VietQrBankName}-{VietQrAccountNo}-compact2.png?amount={(long)GrandTotal}&addInfo={VietQrTransferContent}&accountName={Uri.EscapeDataString(VietQrAccountName)}",
        "MoMo" => $"2|99|{VietQrAccountNo}|{VietQrAccountName}|pos@store.vn|0|0|{(long)GrandTotal}|{VietQrTransferContent}|transfer_myqr",
        _ => null
      };
    }

    var statusText = isCompleted
        ? "Đã nhận thanh toán thành công!"
        : (isSplit
            ? "Thanh toán kết hợp"
            : (method switch
            {
              "VietQR" => VietQrStatus,
              "MoMo" => MoMoStatus,
              "Card" => CardStatus,
              _ => "Đang chờ thanh toán tiền mặt..."
            }));

    decimal pointsEarned = 0;
    if (HasSelectedCustomer && GrandTotal > 0)
    {
      decimal rate = CustomerPointRate > 0 ? CustomerPointRate : 0.01m;
      decimal redemptionRate = CustomerPointRedemptionRate > 0 ? CustomerPointRedemptionRate : 1000m;
      pointsEarned = Math.Round((GrandTotal * rate) / redemptionRate, 2, MidpointRounding.AwayFromZero);
    }

    var splitDtos = isSplit
        ? SplitPayments.Select(p => new CfdSplitPaymentItemDto(
            Method: p.Method,
            Title: p.Title,
            Amount: p.Amount,
            PercentageText: p.PercentageText,
            IsCash: p.IsCash,
            TenderedCash: p.TenderedCash,
            ChangeAmount: p.ChangeAmount,
            ImagePath: p.ImagePath,
            BadgeBg: p.BadgeBg,
            BadgeFg: p.BadgeFg
        )).ToList()
        : null;

    decimal effectiveTenderedCash = TenderedCash;
    decimal effectiveChangeAmount = ChangeAmount;
    if (isSplit)
    {
      var cashItem = SplitPayments.FirstOrDefault(p => p.IsCash);
      if (cashItem != null)
      {
        effectiveTenderedCash = cashItem.TenderedCash;
        effectiveChangeAmount = cashItem.ChangeAmount;
      }
    }

    var dto = new CfdPaymentStateDto(
        PaymentMethod: isSplit ? "Split" : method,
        GrandTotal: GrandTotal,
        TenderedCash: effectiveTenderedCash,
        ChangeAmount: effectiveChangeAmount,
        QrDataUrl: qrUrl,
        OrderCode: VietQrTransferContent,
        BankName: VietQrBankName,
        AccountNumber: VietQrAccountNo,
        AccountName: VietQrAccountName,
        TransferContent: VietQrTransferContent,
        StatusText: statusText,
        IsCompleted: isCompleted,
        PointsUsed: PointsToRedeem,
        PointsDiscount: PointsDiscountAmount > 0 ? PointsDiscountAmount : LoyaltyDiscount,
        VoucherDiscount: VoucherDiscount,
        SubTotal: SubTotal,
        PointsBalanceRemaining: PointsRemainingAfter,
        PointsEarned: pointsEarned,
        CustomerName: HasSelectedCustomer ? SelectedCustomerName : null,
        CustomerPhone: HasSelectedCustomer ? CustomerPhoneNumber : null,
        CustomerTier: HasSelectedCustomer ? CustomerTierName : null,
        IsSplitPayment: isSplit,
        SplitItems: splitDtos,
        ActiveSplitQrMethod: activeSplitQrMethod,
        SplitQrAmount: splitQrAmount
    );

    _ = _cfdSyncService.SyncPaymentStateAsync(dto);
  }

  /// <summary>
  /// Thực hiện gọi API xử lý đơn hàng và hoàn tất thanh toán
  /// </summary>
  [RelayCommand]
  private async Task ConfirmPaymentAsync()
  {
    if (CartItems.Count == 0)
    {
      ShowWarning("Giỏ hàng đang trống! Vui lòng chọn sản phẩm trước khi thanh toán.");
      IsPaymentModalOpen = false;
      return;
    }

    if (CurrentShiftId == null)
    {
      ShowError("Chưa mở ca làm việc! Vui lòng kiểm tra lại ca bán hàng.");
      IsPaymentModalOpen = false;
      return;
    }

    PaymentSplitRequest[] splitRequests;

    if (IsSplitPayment)
    {
      // 1. Kiểm tra tổng phân bổ
      if (RemainingSplitAmount != 0 || SplitPayments.Count == 0)
      {
        ShowWarning($"Tổng tiền phân bổ ({TotalSplitAllocated:N0} đ) chưa khớp với tổng thanh toán ({GrandTotal:N0} đ)!");
        return;
      }

      // 2. Validate dòng tiền mặt nếu có
      var cashItem = SplitPayments.FirstOrDefault(p => p.IsCash);
      if (cashItem != null && cashItem.TenderedCash < cashItem.Amount)
      {
        ShowWarning($"Tiền mặt khách đưa ({cashItem.TenderedCash:N0} đ) chưa đủ phần tiền mặt cần thu ({cashItem.Amount:N0} đ)!");
        return;
      }

      var list = new List<PaymentSplitRequest>();
      if (PointsDiscountAmount > 0)
      {
        list.Add(new PaymentSplitRequest("Points", PointsDiscountAmount));
      }

      list.AddRange(SplitPayments
          .Where(p => p.Amount > 0)
          .Select(p => new PaymentSplitRequest(p.Method, p.Amount)));

      splitRequests = list.ToArray();
    }
    else
    {
      // Validate số tiền khách đưa nếu là tiền mặt
      if (SelectedPaymentMethod == "Cash" && GrandTotal > 0 && TenderedCash < GrandTotal)
      {
        ShowWarning($"Số tiền khách đưa ({TenderedCash:N0} đ) chưa đủ để thanh toán ({GrandTotal:N0} đ)!");
        return;
      }

      splitRequests = [];
    }

    IsProcessingCheckout = true;
    Guid? createdDraftOrderId = null;

    async Task CancelDraftOrderSafelyAsync()
    {
      if (!createdDraftOrderId.HasValue) return;
      try
      {
        await _orderApiClient.CancelOrderAsync(
            createdDraftOrderId.Value,
            new CancelOrderRequest("Hủy đơn nháp do thanh toán không hoàn tất"));
      }
      catch
      {
        // Bỏ qua lỗi phụ khi dọn đơn nháp
      }
      createdDraftOrderId = null;
    }

    try
    {
      // 1. Tạo đơn hàng mới
      var note = string.IsNullOrWhiteSpace(OrderNote) ? null : OrderNote.Trim();
      var createRes = await _orderApiClient.CreateOrderAsync(new CreateOrderRequest(CurrentShiftId.Value, SelectedCustomerId, note));
      if (createRes?.Success != true || createRes.Data == null)
      {
        var errMsg = createRes?.Error?.Message ?? "Không thể tạo đơn hàng";
        ShowError(errMsg);
        return;
      }

      var orderId = createRes.Data.Id;
      createdDraftOrderId = orderId;
      decimal serverGrandTotal = createRes.Data.GrandTotal;

      // 2. Thêm từng sản phẩm vào giỏ hàng trên server
      foreach (var item in CartItems)
      {
        var addRes = await _orderApiClient.AddItemAsync(orderId, new AddOrderItemRequest(item.ProductId, item.Quantity));
        if (addRes?.Success != true || addRes.Data == null)
        {
          var errMsg = addRes?.Error?.Message ?? "Không thể thêm sản phẩm vào đơn hàng";
          await CancelDraftOrderSafelyAsync();
          ShowError(errMsg);
          return;
        }
        serverGrandTotal = addRes.Data.GrandTotal;
      }

      // 3. Áp dụng voucher nếu có (kể cả voucher cấp SKU có DiscountAmount preview = 0)
      if (!string.IsNullOrWhiteSpace(VoucherCode))
      {
        var voucherRes = await _orderApiClient.ApplyVoucherAsync(orderId, new ApplyVoucherRequest(VoucherCode.Trim()));
        if (voucherRes?.Success != true || voucherRes.Data == null)
        {
          var errMsg = voucherRes?.Error?.Message ?? "Không thể áp dụng mã giảm giá";
          await CancelDraftOrderSafelyAsync();
          ShowError(errMsg);
          return;
        }
        serverGrandTotal = voucherRes.Data.GrandTotal;
      }

      // 4. Đồng bộ splitPayments theo GrandTotal thực tế từ server
      if (IsSplitPayment)
      {
        var submittedTotal = PointsDiscountAmount + TotalSplitAllocated;
        if (Math.Abs(submittedTotal - serverGrandTotal) > 1m)
        {
          await CancelDraftOrderSafelyAsync();
          ShowWarning($"Tổng tiền trên máy chủ ({serverGrandTotal:N0} đ) khác với số tiền đã phân bổ ({submittedTotal:N0} đ) do khuyến mãi/thuế. Vui lòng cập nhật lại.");
          return;
        }
      }
      else
      {
        var effectivePointsAmount = Math.Min(PointsDiscountAmount, serverGrandTotal);
        var payableAfterPoints = Math.Max(0m, serverGrandTotal - effectivePointsAmount);

        if (SelectedPaymentMethod == "Cash" && payableAfterPoints > 0 && TenderedCash < payableAfterPoints)
        {
          await CancelDraftOrderSafelyAsync();
          ShowWarning($"Số tiền khách đưa ({TenderedCash:N0} đ) chưa đủ thanh toán tổng tiền thực tế ({payableAfterPoints:N0} đ)!");
          return;
        }

        var singleList = new List<PaymentSplitRequest>();
        if (effectivePointsAmount > 0)
        {
          singleList.Add(new PaymentSplitRequest("Points", effectivePointsAmount));
        }

        if (payableAfterPoints > 0 || singleList.Count == 0)
        {
          singleList.Add(new PaymentSplitRequest(SelectedPaymentMethod, payableAfterPoints));
        }

        splitRequests = singleList.ToArray();
      }

      // 5. Hoàn tất thanh toán với phương thức đã chọn (hoặc split)
      var checkoutReq = new CheckoutOrderRequest(splitRequests, SelectedCustomerId);

      var checkoutRes = await _orderApiClient.CheckoutAsync(orderId, checkoutReq);
      if (checkoutRes?.Success == true && checkoutRes.Data != null)
      {
        SyncPaymentToCfd(isCompleted: true);
        IsPaymentModalOpen = false;
        ShowSuccess($"Thanh toán thành công! Tổng tiền: {GrandTotal:N0} đ");
        ClearCart();
        QuickSelectCustomer("Retail");
        _ = FetchProductsFromApiAsync();
      }
      else
      {
        var errMsg = checkoutRes?.Error?.Message ?? "Thanh toán thất bại";
        await CancelDraftOrderSafelyAsync();
        ShowError(errMsg);
      }
    }
    catch (Exception ex)
    {
      await CancelDraftOrderSafelyAsync();
      ShowError($"Lỗi thanh toán: {ex.Message}");
    }
    finally
    {
      IsProcessingCheckout = false;
    }
  }

  [RelayCommand]
  private void PrintBill()
  {
    ShowInfo("Đang chuẩn bị lệnh in hóa đơn...");
  }

  [RelayCommand]
  private async Task ScanBarcodeAsync()
  {
    if (string.IsNullOrWhiteSpace(SearchQuery))
    {
      ShowInfo("Nhập mã vạch vào ô tìm kiếm rồi nhấn Quét mã vạch");
      return;
    }

    var code = SearchQuery.Trim();

    try
    {
      var res = await _productApiClient.GetSkuByBarcodeAsync(code);
      if (res?.Success == true && res.Data != null)
      {
        var sku = res.Data;
        var productItem = new PosProductItem
        {
          Id = sku.Id,
          Name = sku.ProductName,
          Specification = sku.BaseUnit,
          Sku = sku.SkuCode,
          Barcode = sku.Barcode,
          Unit = sku.BaseUnit,
          Price = sku.SellPrice,
          StockQuantity = sku.QtyOnHand,
          CategoryId = string.Empty,
          CategoryName = string.Empty
        };

        var prevQty = CartItems.FirstOrDefault(c => c.ProductId == productItem.Id)?.Quantity ?? 0;
        AddToCart(productItem);
        var newQty = CartItems.FirstOrDefault(c => c.ProductId == productItem.Id)?.Quantity ?? 0;

        if (newQty > prevQty)
        {
          SearchQuery = string.Empty;
          ShowSuccess($"Đã thêm {sku.ProductName} vào giỏ hàng");
        }
      }
      else
      {
        var errMsg = res?.Error?.Message ?? "Không tìm thấy sản phẩm với mã vạch này";
        ShowWarning(errMsg);
      }
    }
    catch (Exception ex)
    {
      ShowError($"Lỗi quét mã vạch: {ex.Message}");
    }
  }
}
