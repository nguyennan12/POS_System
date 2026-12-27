using System;
using System.Globalization;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using POS.WinUI.Core.Models;

namespace POS.WinUI.ViewModels.Cashier;

public partial class PosCashierMainViewModel
{
    // ════════════════════ PAYMENT METHODS: CASH, CARD & POINTS ════════════════════

    [ObservableProperty]
    private string _selectedPaymentMethod = "Cash";

    [ObservableProperty]
    private string _selectedPaymentMethodTitle = "Tiền mặt";

    [ObservableProperty]
    private string _selectedPaymentMethodDescription = "Nhận tiền mặt trực tiếp và trả tiền thừa cho khách";

    [ObservableProperty]
    private decimal _tenderedCash = 0;

    [ObservableProperty]
    private string _tenderedCashInput = "0";

    // ── Card Properties ──
    [ObservableProperty]
    private string _selectedCardType = "Mastercard";

    [ObservableProperty]
    private string _cardTraceNo = string.Empty;

    [ObservableProperty]
    private string _cardStatus = "Sẵn sàng quẹt thẻ / cắm chip";

    // ── Points Properties ──
    [ObservableProperty]
    private decimal _pointsToRedeem = 0;

    [ObservableProperty]
    private string _pointsToRedeemInput = "0";

    [ObservableProperty]
    private decimal _pointsDiscountAmount = 0;

    [ObservableProperty]
    private decimal _pointsRemainingAfter = 0;

    [ObservableProperty]
    private decimal _maxRedeemablePoints = 0;

    public bool HasCustomerPoints => HasSelectedCustomer && CustomerLoyaltyPoints > 0;
    public bool HasPointsDiscount => PointsDiscountAmount > 0;
    public bool HasVoucherDiscount => VoucherDiscount > 0;
    public decimal OtherDiscountAmount => Math.Max(0m, (CurrentDraftOrderId.HasValue ? _serverDiscount : 0m) - VoucherDiscount);
    public bool HasOtherDiscount => OtherDiscountAmount > 0;
    private decimal EffectiveRedemptionRate => CustomerPointRedemptionRate > 0 ? CustomerPointRedemptionRate : 1000m;

    [RelayCommand]
    private void SelectPaymentMethod(string method)
    {
        if (string.IsNullOrWhiteSpace(method)) return;
        if (!CanEditSePaySelection) { ShowWarning("Đơn đã thu tiền. Tiếp tục thanh toán phần còn thiếu theo phân bổ đã xác nhận."); return; }

        if (IsSplitPayment)
        {
            AddOrFocusSplitMethod(method);
        }
        else
        {
            if (method is not ("BankTransfer" or "MoMo"))
                _sePayMonitorCts?.Cancel();

            SelectedPaymentMethod = method;
            UpdatePaymentMethodInfo(method);

            if (method == "Cash")
            {
                TenderedCash = GrandTotal;
                TenderedCashInput = GrandTotal.ToString("N0", CultureInfo.InvariantCulture);
                ChangeAmount = 0;
            }
        }
        SyncPaymentToCfd();
    }

    public void UpdatePaymentMethodInfo(string method)
    {
        switch (method)
        {
            case "BankTransfer":
                SelectedPaymentMethodTitle = "VietQR Banking";
                SelectedPaymentMethodDescription = "Quét mã QR chuyển khoản tự động qua ngân hàng";
                break;
            case "MoMo":
                SelectedPaymentMethodTitle = "Ví MoMo";
                SelectedPaymentMethodDescription = "Mở app MoMo để quét mã thanh toán";
                break;
            case "Card":
                SelectedPaymentMethodTitle = "Thẻ";
                SelectedPaymentMethodDescription = "Mastercard / Visa / NAPAS • Quẹt trên máy POS";
                break;
            case "Cash":
            default:
                SelectedPaymentMethodTitle = "Tiền mặt";
                SelectedPaymentMethodDescription = "Nhận tiền mặt trực tiếp và trả tiền thừa cho khách";
                break;
        }

        InitializeCenterViewForMethod(method);
    }

    private void InitializeCenterViewForMethod(string method)
    {
        switch (method)
        {
            case "BankTransfer":
                GenerateDynamicQrs();
                break;
            case "MoMo":
                MoMoStatus = "Đang chờ quét mã ví MoMo...";
                GenerateDynamicQrs();
                break;
            case "Card":
                CardStatus = "Sẵn sàng quẹt thẻ / cắm chip";
                break;
        }
    }

    // ── Card Commands ──
    [RelayCommand]
    private void SelectCardType(string cardType)
    {
        if (string.IsNullOrWhiteSpace(cardType)) return;
        SelectedCardType = cardType;
    }

    // ── Loyalty Points Commands & Calculations (theo MemberTier.PointRedemptionRate, mặc định 1 điểm = 1.000 VNĐ) ──
    [RelayCommand]
    private void ApplyAllPoints()
    {
        var basePayable = BasePayable;
        var maxPointsForBill = Math.Ceiling(basePayable / EffectiveRedemptionRate);
        MaxRedeemablePoints = Math.Min(CustomerLoyaltyPoints, maxPointsForBill);
        PointsToRedeem = MaxRedeemablePoints;
        PointsToRedeemInput = PointsToRedeem.ToString("N0", CultureInfo.InvariantCulture);
        RecalculatePoints();
    }

    [RelayCommand]
    private void ApplyHalfPoints()
    {
        var basePayable = BasePayable;
        var maxPointsForBill = Math.Ceiling(basePayable / EffectiveRedemptionRate);
        MaxRedeemablePoints = Math.Min(CustomerLoyaltyPoints, maxPointsForBill);
        PointsToRedeem = Math.Floor(MaxRedeemablePoints / 2);
        PointsToRedeemInput = PointsToRedeem.ToString("N0", CultureInfo.InvariantCulture);
        RecalculatePoints();
    }

    [RelayCommand]
    private void ApplyPointsPreset(object? param)
    {
        if (param == null) return;

        decimal points = 0;
        if (param is decimal d) points = d;
        else if (param is int i) points = i;
        else if (param is long l) points = l;
        else if (decimal.TryParse(param.ToString(), out var pDec)) points = pDec;

        var basePayable = BasePayable;
        var maxPointsForBill = Math.Ceiling(basePayable / EffectiveRedemptionRate);
        MaxRedeemablePoints = Math.Min(CustomerLoyaltyPoints, maxPointsForBill);
        PointsToRedeem = Math.Min(points, MaxRedeemablePoints);
        PointsToRedeemInput = PointsToRedeem.ToString("N0", CultureInfo.InvariantCulture);
        RecalculatePoints();
    }

    [RelayCommand]
    private void ClearPoints()
    {
        PointsToRedeem = 0;
        PointsToRedeemInput = "0";
        RecalculatePoints();
    }

    partial void OnPointsToRedeemInputChanged(string value)
    {
        var basePayable = BasePayable;
        var maxPointsForBill = Math.Ceiling(basePayable / EffectiveRedemptionRate);
        MaxRedeemablePoints = Math.Min(CustomerLoyaltyPoints, maxPointsForBill);

        if (string.IsNullOrWhiteSpace(value))
        {
            PointsToRedeem = 0;
            RecalculatePoints();
            return;
        }

        var clean = Regex.Replace(value, @"[^\d]", "");
        if (decimal.TryParse(clean, out var parsed))
        {
            PointsToRedeem = Math.Min(parsed, MaxRedeemablePoints);
            RecalculatePoints();
        }
    }

    public void RecalculatePoints()
    {
        var basePayable = BasePayable;
        var rate = EffectiveRedemptionRate;
        var maxPointsForBill = Math.Ceiling(basePayable / rate);
        MaxRedeemablePoints = Math.Min(CustomerLoyaltyPoints, maxPointsForBill);

        if (PointsToRedeem > MaxRedeemablePoints)
        {
            PointsToRedeem = MaxRedeemablePoints;
            PointsToRedeemInput = PointsToRedeem.ToString("N0", CultureInfo.InvariantCulture);
        }

        PointsDiscountAmount = Math.Min(PointsToRedeem * rate, basePayable);
        PointsRemainingAfter = Math.Max(0, CustomerLoyaltyPoints - PointsToRedeem);

        // Cập nhật tổng tiền cần thanh toán
        GrandTotal = Math.Max(0, basePayable - PointsDiscountAmount);

        OnPropertyChanged(nameof(HasPointsDiscount));
        OnPropertyChanged(nameof(HasCustomerPoints));
        OnPropertyChanged(nameof(OtherDiscountAmount));
        OnPropertyChanged(nameof(HasOtherDiscount));

        if (!IsSplitPayment)
        {
            if (SelectedPaymentMethod == "Cash")
            {
                TenderedCash = GrandTotal;
                TenderedCashInput = GrandTotal.ToString("N0", CultureInfo.InvariantCulture);
                ChangeAmount = 0;
            }
            else if (SelectedPaymentMethod == "BankTransfer" || SelectedPaymentMethod == "MoMo")
            {
                GenerateDynamicQrs();
            }
        }
        else
        {
            RecalculateSplitTotals();
        }

        SyncPaymentToCfd();
    }

    // ── Cash Calculations ──
    public bool HasInvalidCashInput => !MoneyInput.TryParse(TenderedCashInput, out _);
    public decimal CashShortage => Math.Max(0, (IsSplitPayment
        ? SplitPayments.FirstOrDefault(p => p.IsCash)?.Amount ?? 0
        : _sePayOrderId.HasValue ? Math.Max(0, SePayOrderTotal - SePayAlreadyPaid) : GrandTotal) - TenderedCash);
    public bool IsCashShort => CashShortage > 0;
    public string CashBalanceLabel => IsCashShort ? "Khách còn thiếu" : "Tiền thối lại cho khách";
    public decimal CashBalanceAmount => IsCashShort ? CashShortage : ChangeAmount;

    private void NotifyCashBalance()
    {
        OnPropertyChanged(nameof(CashShortage));
        OnPropertyChanged(nameof(IsCashShort));
        OnPropertyChanged(nameof(CashBalanceLabel));
        OnPropertyChanged(nameof(CashBalanceAmount));
    }

    partial void OnTenderedCashChanged(decimal value) => NotifyCashBalance();
    partial void OnChangeAmountChanged(decimal value) => NotifyCashBalance();
    partial void OnGrandTotalChanged(decimal value) => NotifyCashBalance();

    partial void OnTenderedCashInputChanged(string value)
    {
        TenderedCash = MoneyInput.TryParse(value, out var parsed) ? parsed : 0;
        OnPropertyChanged(nameof(HasInvalidCashInput));
        var due = _sePayOrderId.HasValue ? Math.Max(0, SePayOrderTotal - SePayAlreadyPaid) : GrandTotal;
        if (IsSplitPayment && SplitPayments.FirstOrDefault(p => p.IsCash) is { } cashItem)
        {
            cashItem.TenderedCashInput = value;
            due = cashItem.Amount;
        }
        ChangeAmount = Math.Max(0, TenderedCash - due);
        NotifyCashBalance();
        SyncPaymentToCfd();
    }

    [RelayCommand]
    private void AddQuickCash(object? param)
    {
        if (param == null) return;

        decimal addAmount = 0;
        if (param is int iVal) addAmount = iVal;
        else if (param is long lVal) addAmount = lVal;
        else if (param is decimal dVal) addAmount = dVal;
        else if (decimal.TryParse(param.ToString(), out var pVal)) addAmount = pVal;

        if (addAmount > 0)
        {
            TenderedCash += addAmount;
            TenderedCashInput = TenderedCash.ToString("N0", CultureInfo.InvariantCulture);

            if (IsSplitPayment)
            {
                var cashItem = SplitPayments.FirstOrDefault(p => p.IsCash);
                if (cashItem != null)
                {
                    cashItem.TenderedCash = TenderedCash;
                    ChangeAmount = Math.Max(0, TenderedCash - cashItem.Amount);
                }
            }
            else
            {
                ChangeAmount = Math.Max(0, TenderedCash - GrandTotal);
            }

            SyncPaymentToCfd();
        }
    }

    [RelayCommand]
    private void SetExactCash()
    {
        if (IsSplitPayment)
        {
            var cashItem = SplitPayments.FirstOrDefault(p => p.IsCash);
            if (cashItem != null)
            {
                TenderedCash = cashItem.Amount;
                TenderedCashInput = cashItem.Amount.ToString("N0", CultureInfo.InvariantCulture);
                ChangeAmount = 0;
            }
        }
        else
        {
            TenderedCash = GrandTotal;
            TenderedCashInput = GrandTotal.ToString("N0", CultureInfo.InvariantCulture);
            ChangeAmount = 0;
        }

        SyncPaymentToCfd();
    }
}
