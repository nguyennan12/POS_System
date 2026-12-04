using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace POS.WinUI.ViewModels.Cashier;

public partial class PosCashierMainViewModel
{
    [ObservableProperty] private string _sePayBankName = "";
    [ObservableProperty] private string _sePayAccountNo = "";
    [ObservableProperty] private string _sePayAccountName = "";
    [ObservableProperty] private string _sePayTransferContent = "";
    [ObservableProperty] private string _sePayStatus = "Đang chuẩn bị mã QR chuyển khoản...";
    [ObservableProperty] private System.Windows.Media.Imaging.BitmapSource? _sePayCodeImage;
    [ObservableProperty] private decimal _sePayAmount;
    [ObservableProperty] private string _sePayExpiryText = "";
    private Guid? _sePayOrderId;
    private Guid? _sePayPaymentId;
    private string? _sePayQrData;
    private System.Threading.CancellationTokenSource? _sePayMonitorCts;

    public bool HasSavedSePayOrder => _localDeviceSettingsService.GetPendingBankOrder(_sessionService.EmployeeId).HasValue;
    private bool _sePayCompleting;
    private bool _sePaySandbox = true;
    public bool CanEditSePaySelection => !_sePayOrderId.HasValue && !IsProcessingCheckout && !_bankQrAutoCreating;
    private bool _bankQrAutoCreating;
    private string _qrMethod = "BankTransfer";
    private DateTimeOffset _sePayExpiresAt;
    [ObservableProperty] private decimal _sePayOrderTotal;
    [ObservableProperty] private decimal _sePayAlreadyPaid;

    [RelayCommand]
    private async Task ResumeSePayOrderAsync()
    {
        var id = _sePayOrderId ?? _localDeviceSettingsService.GetPendingBankOrder(_sessionService.EmployeeId);
        if (!id.HasValue) return;
        try
        {
            var response = await _orderApiClient.GetOrderByIdAsync(id.Value);
            if (response?.Data is not { } order) throw new InvalidOperationException("Không thể tải đơn đang chờ từ máy chủ.");
            if (order.StoreId.ToString() != _sessionService.StoreId) throw new InvalidOperationException("Đơn thuộc cửa hàng khác.");
            if (!_sePayOrderId.HasValue && CartItems.Count > 0)
            {
                ShowWarning("Có đơn chờ từ phiên trước. Hãy lưu/xóa giỏ cục bộ trước khi mở lại đơn chờ.");
                return;
            }
            if (CartItems.Count == 0)
            {
                foreach (var item in order.Items)
                    CartItems.Add(new POS.WinUI.Core.Models.PosCartItem {
                        SkuId = item.SkuId, Name = item.ProductName, Sku = item.SkuCode,
                        Price = item.UnitPrice, Quantity = item.Qty, DiscountAmount = item.DiscountAmount });
                SubTotal = order.Subtotal;
                GrandTotal = order.GrandTotal;
            }
            _sePayOrderId = order.Id;
            OnPropertyChanged(nameof(CanEditSePaySelection));
            _qrMethod = order.Payments.LastOrDefault(p => p.Method is "BankTransfer" or "MoMo")?.Method ?? "BankTransfer";
            SelectedPaymentMethod = _qrMethod;
            IsSplitPayment = false;
            IsPaymentModalOpen = true;
            var paid = order.Payments.LastOrDefault(p => p.Method == _qrMethod && p.Status == "Success");
            if (paid is not null)
            {
                _sePayPaymentId = paid.Id;
                await ConfirmSePayPaidAsync();
                return;
            }
            if (order.Status == "Cancelled")
            {
                _sePayOrderId = null;
                _localDeviceSettingsService.SavePendingBankOrder(null, _sessionService.EmployeeId);
                IsPaymentModalOpen = false;
                OnPropertyChanged(nameof(HasSavedSePayOrder));
                ShowInfo("Đơn chờ đã được hủy trên máy chủ."); return;
            }
            await StartSePayAsync(order.Id);
        }
        catch (Exception ex) { ShowError(ex.Message); }
    }

    public void StopSePayMonitoring() => _sePayMonitorCts?.Cancel();

    [RelayCommand]
    private async Task CancelSePayAsync()
    {
        if (_sePayPaymentId is not { } paymentId) return;
        try
        {
            var result = await _orderApiClient.CancelBankPaymentAsync(paymentId);
            if (result?.Data?.Status == "Success") { await ApplySePayStatusAsync(result.Data); return; }
            if (result?.Success != true) throw new InvalidOperationException(result?.Error?.Message ?? "Không thể hủy yêu cầu.");
            _sePayMonitorCts?.Cancel();
            SePayCodeImage = null; _sePayQrData = null;
            SePayStatus = "Đã hủy QR. Tiền chuyển đến sau sẽ cần đối soát.";
            // Preserve the order reference: never create another order for an already recorded cash split.
            SyncPaymentToCfd();
        }
        catch (Exception ex) { ShowError(ex.Message); }
    }

    [RelayCommand]
    private async Task RefreshSePayAsync()
    {
        if (_sePayOrderId is not { } id)
        {
            if (IsSplitPayment || PointsDiscountAmount > 0) await ConfirmPaymentAsync();
            else await GenerateDynamicQrsAsync();
            return;
        }
        try
        {
            if (_sePayPaymentId is { } paymentId)
            {
                var status = await _orderApiClient.GetBankPaymentAsync(paymentId);
                if (status?.Data?.Status == "Success") { await ApplySePayStatusAsync(status.Data); return; }
            }
            await StartSePayAsync(id);
        }
        catch (Exception ex) { SePayStatus = "Chưa thể tải QR/trạng thái. Đơn vẫn được giữ trên máy chủ."; ShowError(ex.Message); }
    }

    [RelayCommand]
    private async Task ConfirmSePayPaidAsync()
    {
        if (_sePayPaymentId is not { } id) { await RefreshSePayAsync(); return; }
        try
        {
            var response = await _orderApiClient.GetBankPaymentAsync(id);
            if (response?.Data is { } status) await ApplySePayStatusAsync(status);
        }
        catch (Exception) { SePayStatus = "Mất kết nối. Chưa có xác nhận mới từ máy chủ."; }
    }

    [RelayCommand]
    private void CopySePayDetails() => System.Windows.Clipboard.SetText($"{SePayBankName} | {SePayAccountNo} | {SePayAccountName} | {SePayAmount:N0} VND | {SePayTransferContent}");

    private async Task StartSePayAsync(Guid orderId, string? method = null)
    {
        SePayStatus = "Đang tạo mã QR từ máy chủ...";
        _qrMethod = method ?? _qrMethod;
        var response = await _orderApiClient.GenerateQrAsync(orderId, _qrMethod);
        if (response?.Success != true || response.Data is null) throw new InvalidOperationException(response?.Error?.Message ?? "Không thể tạo mã QR chuyển khoản.");
        var qr = response.Data;
        _sePayPaymentId = qr.PaymentId;
        _sePaySandbox = qr.Mode != "Production";
        _localDeviceSettingsService.SavePendingBankOrder(orderId, _sessionService.EmployeeId);
        OnPropertyChanged(nameof(HasSavedSePayOrder));
        _sePayQrData = qr.QrCodeData;
        SePayBankName = qr.BankCode ?? "";
        SePayAccountNo = qr.AccountNo ?? "";
        SePayAccountName = qr.AccountName ?? "";
        SePayTransferContent = qr.TransferContent ?? "";
        SePayAmount = qr.Amount;
        _sePayExpiresAt = qr.ExpiresAt;
        SePayExpiryText = $"{(qr.Mode == "Sandbox" ? "THỬ NGHIỆM · " : "")}Hết hạn: {qr.ExpiresAt.ToLocalTime():HH:mm:ss}";
        if (_qrMethod == "BankTransfer") SePayCodeImage = ReadSePayImage(qr.QrCodeData);
        else { MoMoQrCodeImage = GenerateQrBitmap(qr.QrCodeData); MoMoStatus = "Đang chờ MoMo xác nhận."; }
        var orderSnapshot = await _orderApiClient.GetOrderByIdAsync(orderId);
        if (orderSnapshot?.Data is { } snapshot)
        {
            SePayOrderTotal = snapshot.GrandTotal;
            SePayAlreadyPaid = snapshot.Payments.Where(p => p.Status == "Success").Sum(p => p.Amount - (p.ChangeAmount ?? 0));
        }
        SePayStatus = "Đang chờ khách thanh toán...";
        SyncPaymentToCfd();
        _sePayMonitorCts?.Cancel();
        _sePayMonitorCts = new System.Threading.CancellationTokenSource();
        _ = MonitorSePayAsync(qr.PaymentId, _sePayMonitorCts.Token);
    }

    private async Task MonitorSePayAsync(Guid paymentId, System.Threading.CancellationToken ct)
    {
        try
        {
            await _orderApiClient.MonitorBankPaymentAsync(paymentId,
                async status => await System.Windows.Application.Current.Dispatcher.InvokeAsync(() => ApplySePayStatusAsync(status)).Task.Unwrap(),
                () => System.Windows.Application.Current.Dispatcher.InvokeAsync(() => SePayStatus = "Mất kết nối realtime. Đang kiểm tra lại với máy chủ..."), ct);
        }
        catch (OperationCanceledException) { }
        catch (Exception) { SePayStatus = "Chưa thể đồng bộ. Bấm Kiểm tra trạng thái để thử lại."; }
    }

    private async Task ApplySePayStatusAsync(POS.Contracts.V1.Payments.PaymentStatusResponse status)
    {
        if (_sePayPaymentId != status.PaymentId || _sePayCompleting) return;
        if (status.Status == "Success")
        {
            _sePayCompleting = true;
            try
            {
            var order = await _orderApiClient.GetOrderByIdAsync(status.OrderId);
            if (order?.Data?.Status != "Paid") { SePayStatus = "Đã nhận chuyển khoản. Đơn chưa thanh toán đủ."; return; }
            await FinishPaidOrderAsync(status.OrderId);
            }
            finally { _sePayCompleting = false; }
        }
        else SePayStatus = status.Status switch
        {
            "Timeout" => "QR đã hết hạn. Kiểm tra giao dịch đến muộn trước khi tạo lại.",
            "Failed" => "Thanh toán thất bại. Đơn vẫn được lưu trên máy chủ.",
            _ => "Đang chờ ngân hàng xác nhận."
        };
        if (status.Status == "Pending")
            SePayExpiryText = $"{(_sePaySandbox ? "THỬ NGHIỆM · " : "")}Còn {Math.Max(0, (int)(_sePayExpiresAt - DateTimeOffset.UtcNow).TotalSeconds)} giây";
        if (_qrMethod == "MoMo") MoMoStatus = SePayStatus;
        SyncPaymentToCfd();
    }

    private async Task FinishPaidOrderAsync(Guid orderId)
    {
            _localDeviceSettingsService.SavePendingBankOrder(null, _sessionService.EmployeeId);
            OnPropertyChanged(nameof(HasSavedSePayOrder));
            _sePayMonitorCts?.Cancel();
            _sePayOrderId = null;
            _sePayPaymentId = null;
            SePayStatus = "Máy chủ đã xác nhận đơn thanh toán đủ.";
            SyncPaymentToCfd(isCompleted: true);
            IsPaymentModalOpen = false;
            ResetDraft();
            ClearCart();
            QuickSelectCustomer("Retail");
            ShowSuccess("Đã thanh toán. Hóa đơn đã được lưu trên máy chủ.");
            _ = FetchProductsFromApiAsync();
            if (ShouldPrintReceipt && !_sePaySandbox)
            {
                try
                {
                    var service = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<POS.WinUI.Core.Services.PaidSaleReceiptService>(App.Services);
                    await service.PrintAsync(orderId);
                }
                catch (Exception) { ShowWarning("Đơn đã thanh toán. Chưa in được hóa đơn; hãy in lại trong danh sách hóa đơn."); }
            }
        OnPropertyChanged(nameof(CanEditSePaySelection));
    }

    [RelayCommand]
    private async Task PayBankRemainderInCashAsync()
    {
        if (_sePayOrderId is not { } orderId || _qrMethod != "BankTransfer" || _sePayCompleting) return;
        _sePayCompleting = true;
        try
        {
            var snapshot = (await _orderApiClient.GetOrderByIdAsync(orderId))?.Data
                ?? throw new InvalidOperationException("Chưa thể kiểm tra đơn trên máy chủ.");
            if (snapshot.Status == "Paid") { await FinishPaidOrderAsync(orderId); return; }
            var applied = snapshot.Payments.Where(p => p.Status == "Success").Sum(p => p.Amount - (p.ChangeAmount ?? 0));
            var remaining = snapshot.GrandTotal - applied;
            if (remaining <= 0 || TenderedCash < remaining) { ShowWarning($"Cần thu đủ {remaining:N0} đ tiền mặt. Nhập số tiền khách đưa trước khi xác nhận."); return; }
            var pending = snapshot.Payments.FirstOrDefault(p => p.Method == "BankTransfer" && p.Status == "Pending");
            if (pending is not null)
            {
                var cancelled = await _orderApiClient.CancelBankPaymentAsync(pending.Id);
                if (cancelled?.Data?.Status == "Success") { ShowWarning("Ngân hàng vừa xác nhận tiền vào. Hãy kiểm tra trạng thái."); return; }
                if (cancelled?.Success != true) throw new InvalidOperationException(cancelled?.Error?.Message ?? "Không thể hủy QR.");
            }
            var result = await _orderApiClient.CheckoutAsync(orderId, new POS.Contracts.V1.Orders.CheckoutOrderRequest(
                [new POS.Contracts.V1.Orders.PaymentSplitRequest("Cash", TenderedCash)], snapshot.CustomerId));
            if (result?.Data?.Status != "Paid") throw new InvalidOperationException(result?.Error?.Message ?? "Chưa hoàn tất thanh toán tiền mặt.");
            await FinishPaidOrderAsync(orderId);
        }
        catch (Exception ex) { ShowError(ex.Message); }
        finally { _sePayCompleting = false; }
    }

    public async Task GenerateDynamicQrsAsync()
    {
        if (!IsPaymentModalOpen || _bankQrAutoCreating || IsProcessingCheckout || _sePayCompleting) return;
        if (SelectedPaymentMethod != "BankTransfer" && !IsSePayInSplit) return;
        if (_sePayOrderId.HasValue) return; // Existing sessions are refreshed explicitly; never reserve twice.
        if (IsSplitPayment || PointsDiscountAmount > 0)
        {
            SePayStatus = "Xác nhận phân bổ thanh toán để tạo mã QR.";
            return; // Choosing a method must not automatically collect cash or redeem points.
        }
        _bankQrAutoCreating = true;
        OnPropertyChanged(nameof(CanEditSePaySelection));
        SePayCodeImage = null;
        _sePayQrData = null;
        SePayTransferContent = "";
        SePayBankName = "";
        SePayAccountNo = "";
        SePayAccountName = "";
        SePayAmount = GrandTotal;
        SePayOrderTotal = GrandTotal;
        SePayAlreadyPaid = 0;
        SePayStatus = "Đang tạo mã QR chuyển khoản...";
        SyncPaymentToCfd();
        try
        {
            var settings = await _orderApiClient.GetBankTransferSettingsAsync();
            if (settings is not { Success: true, Data: not null })
                throw new InvalidOperationException(settings?.Error?.Message ?? "Không thể tải cấu hình chuyển khoản.");
            SePayBankName = settings.Data.BankCode;
            SePayAccountNo = settings.Data.AccountNo;
            SePayAccountName = settings.Data.AccountName;
            if (!settings.Data.Configured)
            {
                SePayStatus = "Chưa cấu hình tài khoản nhận tiền. Vui lòng kiểm tra cấu hình chuyển khoản trên máy chủ.";
                SyncPaymentToCfd();
                return;
            }
            if (!IsPaymentModalOpen || SelectedPaymentMethod != "BankTransfer" || IsSplitPayment) return;
            await CreatePaymentSessionAsync();
            if (IsPaymentModalOpen && SePayCodeImage is null)
                SePayStatus = ToastType == "Error" ? ToastMessage ?? "Chưa thể tạo mã QR. Hãy thử lại." : "Chưa thể tạo mã QR. Hãy thử lại.";
        }
        catch (Exception ex)
        {
            SePayStatus = ex.Message;
            ShowError(ex.Message);
        }
        finally
        {
            _bankQrAutoCreating = false;
            OnPropertyChanged(nameof(CanEditSePaySelection));
            SyncPaymentToCfd();
        }
    }
    public void GenerateDynamicQrs() => _ = GenerateDynamicQrsAsync();

    public static System.Windows.Media.Imaging.BitmapSource ReadSePayImage(string data)
    {
        const string prefix = "data:image/png;base64,";
        if (!data.StartsWith(prefix, StringComparison.Ordinal)) throw new InvalidOperationException("Ảnh mã QR chuyển khoản không hợp lệ.");
        using var stream = new System.IO.MemoryStream(Convert.FromBase64String(data[prefix.Length..]));
        var image = new System.Windows.Media.Imaging.BitmapImage();
        image.BeginInit(); image.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
        image.StreamSource = stream; image.EndInit(); image.Freeze();
        return image;
    }

    public static System.Windows.Media.Imaging.BitmapSource? GenerateQrBitmap(string content, int size = 200)
    {
        try
        {
            var writer = new ZXing.BarcodeWriterPixelData
            {
                Format = ZXing.BarcodeFormat.QR_CODE,
                Options = new ZXing.QrCode.QrCodeEncodingOptions
                {
                    Height = size,
                    Width = size,
                    Margin = 1
                }
            };
            var pixelData = writer.Write(content);
            var bmp = System.Windows.Media.Imaging.BitmapSource.Create(
                pixelData.Width,
                pixelData.Height,
                96,
                96,
                System.Windows.Media.PixelFormats.Bgra32,
                null,
                pixelData.Pixels,
                pixelData.Width * 4);

            bmp.Freeze(); // Cho phép cross-thread rendering và GPU render mượt mà
            return bmp;
        }
        catch
        {
            return null;
        }
    }
}
