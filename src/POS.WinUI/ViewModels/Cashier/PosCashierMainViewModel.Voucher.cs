using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace POS.WinUI.ViewModels.Cashier;

public partial class PosCashierMainViewModel
{
    // ════════════════════ ƯU ĐÃI & VOUCHER ════════════════════

    [ObservableProperty]
    private string _voucherCode = string.Empty;

    [ObservableProperty]
    private decimal _voucherDiscount = 0;

    [ObservableProperty]
    private string _voucherMessage = string.Empty;

    [ObservableProperty]
    private bool _isApplyingVoucher = false;

    private bool _hasValidatedVoucher;

    partial void OnVoucherCodeChanged(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            _hasValidatedVoucher = false;
            VoucherDiscount = 0;
            VoucherMessage = string.Empty;
        }
    }

    [RelayCommand]
    private async Task ApplyVoucherAsync(string? code)
    {
        if (CurrentDraftOrderId is { } draftId)
        {
            if (_draftBusy || IsProcessingCheckout || _sePayOrderId.HasValue) return;
            _draftBusy = true;
            try
            {
                var applied = await _orderApiClient.ApplyVoucherAsync(draftId, new POS.Contracts.V1.Orders.ApplyVoucherRequest((code ?? VoucherCode).Trim()));
                if (applied?.Data is not { } order) throw new InvalidOperationException("Không thể áp dụng voucher.");
                VoucherCode = (code ?? VoucherCode).Trim();
                SyncCartFromOrder(order);
                VoucherMessage = "Đã tính lại ưu đãi theo máy chủ.";
            }
            catch (Exception ex) { ShowError(ex.Message); }
            finally { _draftBusy = false; }
            return;
        }
        var voucher = code ?? VoucherCode;
        if (string.IsNullOrWhiteSpace(voucher))
        {
            ShowWarning("Vui lòng nhập mã voucher");
            return;
        }

        IsApplyingVoucher = true;
        VoucherMessage = string.Empty;

        try
        {
            var res = await _voucherApiClient.ValidateVoucherAsync(voucher.Trim(), SubTotal, SelectedCustomerId);
            if (res?.Success == true && res.Data != null)
            {
                if (res.Data.IsValid)
                {
                    _hasValidatedVoucher = true;
                    VoucherCode = voucher.Trim();
                    VoucherDiscount = res.Data.DiscountAmount;
                    VoucherMessage = res.Data.DiscountAmount > 0
                        ? $"Áp dụng voucher thành công: -{res.Data.DiscountAmount:N0} đ"
                        : "Mã voucher hợp lệ — mức giảm theo sản phẩm sẽ được tính khi thanh toán.";
                    ShowSuccess(VoucherMessage);
                    RecalculateTotals();
                }
                else
                {
                    _hasValidatedVoucher = false;
                    VoucherDiscount = 0;
                    VoucherMessage = res.Data.ErrorMessage ?? "Mã voucher không hợp lệ";
                    ShowError(VoucherMessage);
                    RecalculateTotals();
                }
            }
            else
            {
                VoucherDiscount = 0;
                VoucherMessage = "Không thể kiểm tra voucher";
                ShowError(VoucherMessage);
            }
        }
        catch (Exception ex)
        {
            VoucherDiscount = 0;
            VoucherMessage = ex.Message;
            ShowError($"Lỗi áp dụng voucher: {ex.Message}");
        }
        finally
        {
            IsApplyingVoucher = false;
        }
    }
}
