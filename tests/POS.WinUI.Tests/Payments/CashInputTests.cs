using POS.WinUI.Core.Models;
using POS.WinUI.Core.Models.Cfd;
using POS.WinUI.Core.Services;
using POS.WinUI.ViewModels.CustomerFacing;

namespace POS.WinUI.Tests.Payments;

[Collection("Bank QR WPF")]
public sealed class CashInputTests
{
    [Fact]
    public void Customer_display_shows_the_missing_cash_instead_of_zero_change()
    {
        var vm = new CfdLiveCartViewModel(new SessionService());
        vm.Receive(new CfdPaymentStateMessage(new CfdPaymentStateDto("Cash", 100000, 70000, 0)));
        Assert.Equal("CÒN THIẾU", vm.PaymentCashBalanceLabel);
        Assert.Equal(30000, vm.PaymentCashBalanceAmount);
        vm.Receive(new CfdPaymentStateMessage(new CfdPaymentStateDto("Cash", 100000, 120000, 20000)));
        Assert.False(vm.IsPaymentCashShort);
        Assert.Equal(20000, vm.PaymentCashBalanceAmount);
    }

    [Theory]
    [InlineData("-50000")]
    [InlineData("−50000")]
    [InlineData("(50000)")]
    [InlineData("abc50000")]
    [InlineData("99999999999999999999999999999999999999")]
    public void Invalid_input_never_turns_into_positive_money(string input)
    {
        Assert.False(MoneyInput.TryParse(input, out _));
        var row = new PosSplitPaymentItem { Amount = 100000, AmountInput = "100,000", TenderedCashInput = input };
        Assert.True(row.HasInvalidCash);
        Assert.Equal(0, row.TenderedCash);
        row.AmountInput = input;
        Assert.True(row.HasInvalidAmount);
        Assert.Equal(0, row.Amount);
    }

    [Fact]
    public void Short_cash_is_visible_and_recalculates_when_allocation_changes_or_input_is_cleared()
    {
        var row = new PosSplitPaymentItem { AmountInput = "100,000", TenderedCashInput = "70.000" };
        Assert.Equal(30000, row.CashShortage);
        Assert.Equal("Còn thiếu: ", row.CashBalanceLabel);
        Assert.Equal(30000, row.CashBalanceAmount);
        row.AmountInput = "50,000";
        Assert.False(row.IsCashShort);
        Assert.Equal(20000, row.CashBalanceAmount);
        row.TenderedCashInput = "";
        Assert.Equal(50000, row.CashBalanceAmount);
        Assert.True(row.IsCashShort);
    }
}
