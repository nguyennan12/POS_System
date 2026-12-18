using System;
using CommunityToolkit.Mvvm.ComponentModel;
using Wpf.Ui.Controls;

namespace POS.WinUI.Core.Models;

/// <summary>
/// Model cho từng dòng phương thức thanh toán trong chế độ Split Payment
/// </summary>
public partial class PosSplitPaymentItem : ObservableObject
{
    public string Method { get; set; } = "Cash";
    public string Title { get; set; } = "Tiền mặt";
    public SymbolRegular Icon { get; set; } = SymbolRegular.Money24;
    public string IconColor { get; set; } = "#16A34A";
    public string IconBackground { get; set; } = "#FFFFFF";
    public string ImagePath { get; set; } = string.Empty;
    public bool HasImage => !string.IsNullOrWhiteSpace(ImagePath);

    [ObservableProperty]
    private string _badgeBg = "#DCFCE7";

    [ObservableProperty]
    private string _badgeFg = "#166534";

    [ObservableProperty]
    private double _percentage = 0;

    [ObservableProperty]
    private string _percentageText = "0%";

    [ObservableProperty]
    private decimal _amount = 0;

    [ObservableProperty]
    private string _amountInput = "0";

    [ObservableProperty]
    private decimal _tenderedCash = 0;

    [ObservableProperty]
    private string _tenderedCashInput = "0";

    [ObservableProperty]
    private decimal _changeAmount = 0;

    public bool IsCash => Method == "Cash";
    public bool IsSePay => Method == "BankTransfer";
    public bool IsMoMo => Method == "MoMo";
    public bool IsQrMethod => IsSePay || IsMoMo;

    public Action? OnAmountChangedCallback { get; set; }

    public bool HasInvalidAmount => !MoneyInput.TryParse(AmountInput, out _);
    public bool HasInvalidCash => IsCash && !MoneyInput.TryParse(TenderedCashInput, out _);
    public decimal CashShortage => IsCash ? Math.Max(0, Amount - TenderedCash) : 0;
    public bool IsCashShort => CashShortage > 0;
    public string CashBalanceLabel => IsCashShort ? "Còn thiếu: " : "Tiền thối lại: ";
    public decimal CashBalanceAmount => IsCashShort ? CashShortage : ChangeAmount;

    private void NotifyCashBalance()
    {
        ChangeAmount = Math.Max(0, TenderedCash - Amount);
        OnPropertyChanged(nameof(CashShortage));
        OnPropertyChanged(nameof(IsCashShort));
        OnPropertyChanged(nameof(CashBalanceLabel));
        OnPropertyChanged(nameof(CashBalanceAmount));
    }

    partial void OnAmountChanged(decimal value)
    {
        NotifyCashBalance();
        OnAmountChangedCallback?.Invoke();
    }

    partial void OnTenderedCashChanged(decimal value)
    {
        NotifyCashBalance();
        OnAmountChangedCallback?.Invoke();
    }

    partial void OnAmountInputChanged(string value)
    {
        Amount = MoneyInput.TryParse(value, out var parsed) ? parsed : 0;
        OnPropertyChanged(nameof(HasInvalidAmount));
        OnAmountChangedCallback?.Invoke();
    }

    partial void OnTenderedCashInputChanged(string value)
    {
        TenderedCash = MoneyInput.TryParse(value, out var parsed) ? parsed : 0;
        OnPropertyChanged(nameof(HasInvalidCash));
        OnAmountChangedCallback?.Invoke();
    }
}
