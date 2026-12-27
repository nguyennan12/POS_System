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
  [NotifyPropertyChangedFor(nameof(CanEditSePaySelection))]
  private bool _isProcessingCheckout = false;

  [ObservableProperty]
  private bool _shouldPrintReceipt = true;

  /// <summary>
  /// Mở Dialog Thanh toán khi bấm nút Thanh toán hoặc F1
  /// </summary>
  [RelayCommand]
  private void Checkout()
  {
    if (_draftBusy) return;
    if (HasSavedSePayOrder) { _ = ResumeSePayOrderAsync(); return; }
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
    var basePayable = BasePayable;
    var rate = EffectiveRedemptionRate;
    var maxPointsForBill = Math.Ceiling(basePayable / rate);
    MaxRedeemablePoints = Math.Min(CustomerLoyaltyPoints, maxPointsForBill);

    if (HasSelectedCustomer && CustomerLoyaltyPoints > 0 && UseLoyaltyPoints)
    {
      PointsToRedeem = Math.Min(CustomerLoyaltyPoints, Math.Ceiling(LoyaltyDiscount / rate));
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
    OnPropertyChanged(nameof(OtherDiscountAmount));
    OnPropertyChanged(nameof(HasOtherDiscount));

    IsPaymentModalOpen = true;
    SyncPaymentToCfd();
  }

  [RelayCommand]
  private async Task ClosePaymentModalAsync()
  {
    if (_qrAutoCreateTask is { IsCompleted: false } pendingAuto)
      await pendingAuto;
    if (IsProcessingCheckout || _bankQrAutoCreating) return;
    if (_sePayOrderId is { } orderId)
    {
      try
      {
        var snapshot = (await _orderApiClient.GetOrderByIdAsync(orderId))?.Data
            ?? throw new InvalidOperationException("Không thể kiểm tra đơn đang chờ.");
        if (snapshot.Status == "Paid") { await FinishPaidOrderAsync(orderId); return; }
        if (snapshot.Payments.Any(p => p.Status == "Success"))
        {
          await PausePaymentModalAsync();
          return;
        }
        var pending = snapshot.Payments.FirstOrDefault(p => p.Method is "BankTransfer" or "MoMo" && p.Status == "Pending");
        if (pending is not null)
        {
          var cancelled = await _orderApiClient.CancelBankPaymentAsync(pending.Id);
          if (cancelled?.Data?.Status == "Success")
          {
            await ApplySePayStatusAsync(cancelled.Data);
            if (IsPaymentModalOpen) await PausePaymentModalAsync();
            return;
          }
          if (cancelled?.Success != true) throw new InvalidOperationException(cancelled?.Error?.Message ?? "Không thể hủy yêu cầu thanh toán QR.");
        }
        var cancelledOrder = await _orderApiClient.CancelOrderAsync(orderId, new CancelOrderRequest("Thu ngân đóng cửa sổ thanh toán"));
        if (cancelledOrder?.Success != true) throw new InvalidOperationException(cancelledOrder?.Error?.Message ?? "Không thể hủy đơn đang chờ.");
        _sePayOrderId = null;
        SePayAlreadyPaid = 0;
        SePayOrderTotal = 0;
        ResetDraft();
        _sePayPaymentId = null;
        _sePayQrData = null;
        SePayCodeImage = null;
        MoMoQrCodeImage = null;
        _localDeviceSettingsService.SavePendingBankOrder(null, _sessionService.EmployeeId);
        OnPropertyChanged(nameof(HasSavedSePayOrder));
        OnPropertyChanged(nameof(CanEditSePaySelection));
      }
      catch (Exception ex) { ShowError(ex.Message); return; }
    }
    _sePayMonitorCts?.Cancel();
    IsPaymentModalOpen = false;
    await _cfdSyncService.ClosePaymentAsync();
    SyncToCfd();
  }

  private async Task PausePaymentModalAsync()
  {
    _sePayMonitorCts?.Cancel();
    IsPaymentModalOpen = false;
    await _cfdSyncService.ClosePaymentAsync();
    await SyncCartToCfdAsync();
    ShowInfo("Đã lưu đơn thu một phần. Mở Thanh toán để tiếp tục thu phần còn thiếu.");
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
      var sePayItem = SplitPayments.FirstOrDefault(p => p.Method == "BankTransfer");
      var momoItem = SplitPayments.FirstOrDefault(p => p.Method == "MoMo");

      if (sePayItem != null && sePayItem.Amount > 0)
      {
        activeSplitQrMethod = "BankTransfer";
        splitQrAmount = sePayItem.Amount;
        qrUrl = _sePayQrData;
      }
      else if (momoItem != null && momoItem.Amount > 0)
      {
        activeSplitQrMethod = "MoMo";
        splitQrAmount = momoItem.Amount;
        qrUrl = _sePayQrData;
      }
      else if (sePayItem != null)
      {
        activeSplitQrMethod = "BankTransfer";
        splitQrAmount = sePayItem.Amount;
        qrUrl = _sePayQrData;
      }
      else if (momoItem != null)
      {
        activeSplitQrMethod = "MoMo";
        splitQrAmount = momoItem.Amount;
        qrUrl = _sePayQrData;
      }
    }
    else
    {
      qrUrl = method switch
      {
        "BankTransfer" => _sePayQrData,
        "MoMo" => _sePayQrData,
        _ => null
      };
    }

    var statusText = isCompleted
        ? "Đã nhận thanh toán thành công!"
        : (isSplit
            ? "Thanh toán kết hợp"
            : (method switch
            {
              "BankTransfer" => SePayStatus,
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
        OrderCode: SePayTransferContent,
        BankName: SePayBankName,
        AccountNumber: SePayAccountNo,
        AccountName: SePayAccountName,
        TransferContent: SePayTransferContent,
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
        SplitQrAmount: splitQrAmount,
        QrAmount: qrUrl is not null ? SePayAmount : null
    );

    _ = PublishPaymentToCfdAsync(dto);
  }

  private async Task PublishPaymentToCfdAsync(CfdPaymentStateDto dto)
  {
    await SyncCartToCfdAsync();
    await _cfdSyncService.SyncPaymentStateAsync(dto);
  }

  /// <summary>
  /// Thực hiện gọi API xử lý đơn hàng và hoàn tất thanh toán
  /// </summary>
  [RelayCommand]
  private Task ConfirmPaymentAsync() => _bankQrAutoCreating ? Task.CompletedTask : CreatePaymentSessionAsync();

  private async Task CreatePaymentSessionAsync(bool prepareQrOnly = false)
  {
    if (IsProcessingCheckout || _draftBusy) return;
    if (_sePayOrderId.HasValue)
    {
      if (prepareQrOnly) await RefreshSePayAsync();
      else await CompleteExistingPaymentSessionAsync();
      return;
    }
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
      if (SplitPayments.Any(p => p.HasInvalidAmount || p.HasInvalidCash))
      {
        ShowWarning("Số tiền thanh toán phải hợp lệ và không được âm.");
        return;
      }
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
      if (SelectedPaymentMethod == "Cash" && HasInvalidCashInput)
      {
        ShowWarning("Tiền mặt khách đưa phải hợp lệ và không được âm.");
        return;
      }
      // Validate số tiền khách đưa nếu là tiền mặt
      if (SelectedPaymentMethod == "Cash" && GrandTotal > 0 && TenderedCash < GrandTotal)
      {
        ShowWarning($"Số tiền khách đưa ({TenderedCash:N0} đ) chưa đủ để thanh toán ({GrandTotal:N0} đ)!");
        return;
      }

      var list = new List<PaymentSplitRequest>();
      if (PointsDiscountAmount > 0)
      {
        list.Add(new PaymentSplitRequest("Points", PointsDiscountAmount));
      }

      if (GrandTotal > 0)
      {
        list.Add(new PaymentSplitRequest(SelectedPaymentMethod, GrandTotal));
      }
      else if (list.Count == 0)
      {
        list.Add(new PaymentSplitRequest(SelectedPaymentMethod, 0));
      }

      splitRequests = list.ToArray();
    }

    if (prepareQrOnly && !splitRequests.Any(p => p.Method is "BankTransfer" or "MoMo" && p.Amount > 0))
    {
      ShowWarning("Nhập số tiền QR lớn hơn 0 trước khi tạo mã.");
      return;
    }

    IsProcessingCheckout = true;

    try
    {
      var expectedPayable = BasePayable;
      var orderId = CurrentDraftOrderId ?? Guid.Empty;
      if (orderId == Guid.Empty)
      {
        var note = string.IsNullOrWhiteSpace(OrderNote) ? null : OrderNote.Trim();
        var created = await _orderApiClient.CreateOrderAsync(new CreateOrderRequest(CurrentShiftId.Value, SelectedCustomerId, note));
        if (created?.Data is not { } draft) throw new InvalidOperationException(created?.Error?.Message ?? "Không thể tạo đơn hàng.");
        orderId = draft.Id; CurrentDraftOrderId = orderId; _draftNeedsInitialSync = true;
      }
      if (_draftNeedsInitialSync)
      {
        foreach (var item in CartItems.ToArray())
        {
          var added = await _orderApiClient.SetItemAsync(orderId, item.SkuId, item.Quantity);
          if (added?.Success != true) throw new InvalidOperationException(added?.Error?.Message ?? "Không thể cập nhật đơn hàng.");
        }
        _draftNeedsInitialSync = false;
      }
      // 3. Áp dụng voucher nếu có (bao gồm cả mã BuyXGetY / theo SKU có DiscountAmount tạm tính = 0)
      if (!string.IsNullOrWhiteSpace(VoucherCode) && (VoucherDiscount > 0 || _hasValidatedVoucher))
      {
        var voucherRes = await _orderApiClient.ApplyVoucherAsync(orderId, new ApplyVoucherRequest(VoucherCode.Trim()));
        if (voucherRes?.Success != true)
        {
          var errMsg = voucherRes?.Error?.Message ?? "Không thể áp dụng mã giảm giá";
          ShowError(errMsg);
          return;
        }
      }

      var current = (await _orderApiClient.GetOrderByIdAsync(orderId))?.Data
        ?? throw new InvalidOperationException("Không thể kiểm tra đơn hàng.");
      if (current.Status == "Paid") { ResetDraft(); ClearCart(); IsPaymentModalOpen = false; return; }
      if (current.Status != "Draft") throw new InvalidOperationException("Đơn đã được xác nhận. Hãy mở lại đơn để tiếp tục xử lý.");
      if (current.GrandTotal != expectedPayable)
      {
        SyncCartFromOrder(current);
        ShowWarning("Tổng tiền đã được máy chủ cập nhật. Kiểm tra lại và mở thanh toán lần nữa.");
        IsPaymentModalOpen = false;
        return;
      }

      var qrMethod = splitRequests.FirstOrDefault(p => p.Method is "BankTransfer" or "MoMo")?.Method;
      if (qrMethod is not null)
      {
        _sePayOrderId = orderId;
        OnPropertyChanged(nameof(CanEditSePaySelection));
        _localDeviceSettingsService.SavePendingBankOrder(orderId, _sessionService.EmployeeId);
        OnPropertyChanged(nameof(HasSavedSePayOrder));
        var independent = splitRequests.Where(p => p.Method != qrMethod).ToArray();
        if (!prepareQrOnly && independent.Length > 0)
        {
          var partial = await _orderApiClient.CheckoutAsync(orderId, new CheckoutOrderRequest(independent, SelectedCustomerId));
          if (partial?.Success != true) throw new InvalidOperationException(partial?.Error?.Message ?? "Không thể ghi nhận phần thanh toán kết hợp.");
          if (partial.Data is { } recorded)
              SePayAlreadyPaid = recorded.Payments.Where(p => p.Status == "Success").Sum(p => p.Amount - (p.ChangeAmount ?? 0));
        }
        await StartSePayAsync(orderId, qrMethod, prepareQrOnly
            ? splitRequests.Where(p => p.Method == qrMethod).Sum(p => p.Amount) : null);
        return;
      }

      // 4. Hoàn tất thanh toán với phương thức đã chọn (hoặc split)
      var checkoutReq = new CheckoutOrderRequest(splitRequests, SelectedCustomerId);

      var checkoutRes = await _orderApiClient.CheckoutAsync(orderId, checkoutReq);
      if (checkoutRes?.Success == true && checkoutRes.Data != null)
      {
        if (checkoutRes.Data.Status != "Paid")
        {
          ShowWarning("Đơn chưa thanh toán đủ. Chưa in hóa đơn.");
          return;
        }
        await FinishPaidOrderAsync(orderId);
      }
      else
      {
        var errMsg = checkoutRes?.Error?.Message ?? "Thanh toán thất bại";
        ShowError(errMsg);
      }
    }
    catch (Exception ex)
    {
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
          StockQuantity = (int)sku.QtyOnHand,
          CategoryId = string.Empty,
          CategoryName = string.Empty
        };

        var prevQty = CartItems.FirstOrDefault(c => c.SkuId == productItem.Id)?.Quantity ?? 0;
        if (CurrentDraftOrderId.HasValue) await SetServerDraftItemAsync(productItem.Id, prevQty + 1);
        else AddToCart(productItem);
        var newQty = CartItems.FirstOrDefault(c => c.SkuId == productItem.Id)?.Quantity ?? 0;

        if (newQty > prevQty)
        {
          SearchQuery = string.Empty;
          ShowSuccess($"Đã thêm {sku.ProductName} vào giỏ hàng");
          System.Media.SystemSounds.Beep.Play();
          await Task.Delay(130);
          System.Media.SystemSounds.Beep.Play();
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
