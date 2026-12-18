using POS.Contracts.V1.Orders;

namespace POS.WinUI.ViewModels.Cashier;

public partial class PosCashierMainViewModel
{
    // QR creation only reserves the selected QR amount. Cash is recorded on explicit confirmation.
    // Reload the authoritative ledger before every retry so previously collected money is never added twice.
    private async Task CompleteExistingPaymentSessionAsync()
    {
        if (_sePayOrderId is not { } orderId || _sePayCompleting) return;
        if (IsSplitPayment && (!IsSplitFullyAllocated || SplitPayments.Any(p => p.HasInvalidAmount || p.HasInvalidCash)))
        { ShowWarning("Kiểm tra lại số tiền phân bổ và tiền khách đưa."); return; }

        IsProcessingCheckout = true;
        try
        {
            var snapshot = (await _orderApiClient.GetOrderByIdAsync(orderId))?.Data
                ?? throw new InvalidOperationException("Không thể kiểm tra đơn hàng.");
            if (snapshot.Status == "Paid") { await FinishPaidOrderAsync(orderId); return; }

            decimal Applied(string method) => snapshot.Payments.Where(p => p.Status == "Success" && p.Method == method)
                .Sum(p => p.Amount - (p.ChangeAmount ?? 0));

            var requested = new List<PaymentSplitRequest>();
            if (IsSplitPayment)
            {
                foreach (var item in SplitPayments.Where(p => !p.IsQrMethod && p.Amount > 0))
                {
                    var due = Math.Max(0, item.Amount - Applied(item.Method));
                    if (due == 0) continue;
                    if (item.IsCash && item.TenderedCash < due)
                    { ShowWarning($"Tiền mặt còn thiếu {due - item.TenderedCash:N0} đ."); return; }
                    requested.Add(new PaymentSplitRequest(item.Method, due));
                }
            }
            else if (SelectedPaymentMethod is not ("BankTransfer" or "MoMo"))
            {
                var due = snapshot.GrandTotal - snapshot.Payments.Where(p => p.Status == "Success").Sum(p => p.Amount - (p.ChangeAmount ?? 0));
                if (SelectedPaymentMethod == "Cash" && (HasInvalidCashInput || TenderedCash < due))
                { ShowWarning($"Cần thu đủ {due:N0} đ tiền mặt."); return; }
                requested.Add(new PaymentSplitRequest(SelectedPaymentMethod, due));
            }
            if (PointsDiscountAmount > Applied("Points"))
                requested.Add(new PaymentSplitRequest("Points", PointsDiscountAmount - Applied("Points")));

            if (requested.Count > 0)
            {
                // Cancel pending bank reservations before collecting another method. Cancellation races
                // return Success; reload instead of blindly charging the original allocation.
                foreach (var pending in snapshot.Payments.Where(p => p.Status == "Pending" && p.Method is "BankTransfer" or "MoMo"))
                {
                    if (pending.Method == "MoMo")
                    { ShowWarning("Chờ MoMo xác nhận rồi xác nhận phần thanh toán còn lại."); return; }
                    var cancelled = await _orderApiClient.CancelBankPaymentAsync(pending.Id);
                    if (cancelled?.Success != true) throw new InvalidOperationException(cancelled?.Error?.Message ?? "Không thể hủy QR cũ.");
                    if (cancelled.Data?.Status == "Success")
                    { await ApplySePayStatusAsync(cancelled.Data); ShowInfo("Ngân hàng vừa nhận tiền. Kiểm tra lại phần còn thiếu rồi xác nhận."); return; }
                }
                var result = await _orderApiClient.CheckoutAsync(orderId, new CheckoutOrderRequest(requested.ToArray(), snapshot.CustomerId));
                if (result?.Data is not { } updated) throw new InvalidOperationException(result?.Error?.Message ?? "Không thể ghi nhận thanh toán.");
                if (updated.Status == "Paid") { await FinishPaidOrderAsync(orderId); return; }
                SePayAlreadyPaid = updated.Payments.Where(p => p.Status == "Success").Sum(p => p.Amount - (p.ChangeAmount ?? 0));
            }

            decimal? qrAmount = IsSplitPayment && SePayAlreadyPaid == 0
                ? SplitPayments.FirstOrDefault(p => p.Method == _qrMethod)?.Amount : null;
            await StartSePayAsync(orderId, amount: qrAmount);
        }
        catch (Exception ex) { ShowError(ex.Message); }
        finally { IsProcessingCheckout = false; }
    }
}
