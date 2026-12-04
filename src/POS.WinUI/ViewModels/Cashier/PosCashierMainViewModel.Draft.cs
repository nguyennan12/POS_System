using POS.Contracts.V1.Orders;
using POS.WinUI.Core.Models;

namespace POS.WinUI.ViewModels.Cashier;

public partial class PosCashierMainViewModel
{
    public Guid? CurrentDraftOrderId { get; private set; }
    private bool _draftBusy;
    private bool _draftNeedsInitialSync;
    private decimal _serverDiscount;
    private decimal _serverTax;
    private decimal BasePayable => Math.Max(0, SubTotal - (CurrentDraftOrderId.HasValue ? _serverDiscount : VoucherDiscount)
        + (CurrentDraftOrderId.HasValue ? _serverTax : 0));
    public void LoadDraftOrder(OrderDetailResponse order)
    {
        if (order.Status != "Draft" || order.StoreId.ToString() != _sessionService.EffectiveStoreId ||
            order.CreatedBy.ToString() != _sessionService.EmployeeId)
            throw new InvalidOperationException("Đơn nháp không thuộc phiên bán hàng hiện tại.");
        if (CartItems.Count > 0 && CurrentDraftOrderId != order.Id)
            throw new InvalidOperationException("Giỏ hiện tại còn hàng. Hãy xử lý giỏ trước khi mở đơn AI.");
        CurrentDraftOrderId = order.Id;
        CurrentShiftId = order.ShiftId;
        SelectedCustomerId = order.CustomerId;
        SelectedCustomerName = order.CustomerName ?? "Khách lẻ";
        CustomerPhoneNumber = order.CustomerPhone ?? "";
        HasSelectedCustomer = order.CustomerId.HasValue;
        OrderNote = order.Note ?? "";
        SyncCartFromOrder(order);
    }
    public void SyncCartFromOrder(OrderDetailResponse order)
    {
        var selected = SelectedCartItem?.SkuId;
        CartItems.Clear();
        foreach (var item in order.Items)
            CartItems.Add(new PosCartItem { SkuId = item.SkuId, Name = item.ProductName,
                Sku = item.SkuCode, Price = item.UnitPrice, Quantity = item.Qty, StockQuantity = int.MaxValue });
        SelectedCartItem = CartItems.FirstOrDefault(i => i.SkuId == selected) ?? CartItems.LastOrDefault();
        _serverDiscount = order.DiscountTotal; _serverTax = order.TaxTotal;
        RecalculateTotals();
    }
    private async Task SetServerDraftItemAsync(Guid skuId, decimal quantity)
    {
        if (_draftNeedsInitialSync) { ShowWarning("Đơn đang thêm hàng dở dang. Hãy thử thanh toán lại hoặc hủy giỏ trước khi sửa."); return; }
        if (_draftBusy || IsProcessingCheckout || _sePayOrderId.HasValue) return;
        if (CurrentDraftOrderId is not { } id) return;
        _draftBusy = true;
        try
        {
            var result = await _orderApiClient.SetItemAsync(id, skuId, quantity);
            if (result?.Data is not { } order) throw new InvalidOperationException("Không thể cập nhật đơn nháp.");
            SyncCartFromOrder(order);
        }
        catch (Exception ex) { ShowError(ex.Message); }
        finally { _draftBusy = false; }
    }
    private async Task CancelServerDraftAsync()
    {
        if (_draftBusy || IsProcessingCheckout || _sePayOrderId.HasValue || CurrentDraftOrderId is not { } id) return;
        _draftBusy = true;
        try
        {
            var response = await _orderApiClient.CancelOrderAsync(id, new CancelOrderRequest("Thu ngân xóa giỏ hàng"));
            if (response?.Success != true) throw new InvalidOperationException("Không thể hủy đơn nháp.");
            ResetDraft(); ClearCart();
        }
        catch (Exception ex) { ShowError(ex.Message); }
        finally { _draftBusy = false; }
    }
    private void ResetDraft()
    { CurrentDraftOrderId = null; _serverDiscount = 0; _serverTax = 0; _draftNeedsInitialSync = false; }
}
