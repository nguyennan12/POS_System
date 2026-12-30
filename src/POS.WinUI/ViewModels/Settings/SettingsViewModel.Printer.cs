using System;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using POS.Contracts.V1.Orders;
using POS.WinUI.Core.Services;

namespace POS.WinUI.ViewModels.Settings;

public sealed partial class SettingsViewModel
{
    // ── Thiết lập máy in nhiệt ───────────────────────────────────────
    [ObservableProperty]
    private string _printerModel = "K80";

    [ObservableProperty]
    private bool _isK80 = true;

    [ObservableProperty]
    private bool _isK58;

    [ObservableProperty]
    private double _previewWidth = 380;

    [ObservableProperty]
    private string _selectedPort = "";

    public ObservableCollection<string> AvailablePorts { get; } = [];

    [ObservableProperty]
    private bool _autoPrintReceipt = true;

    [ObservableProperty]
    private int _printCopies = 1;

    public ObservableCollection<int> AvailableCopies { get; } = [1, 2, 3];

    // ── Tiêu đề và Chân trang hóa đơn ────────────────────────────────
    [ObservableProperty]
    private string _receiptHeader = "";

    [ObservableProperty]
    private string _receiptFooter = "";

    [ObservableProperty]
    private int _headerCharCount;

    [ObservableProperty]
    private int _footerCharCount;

    partial void OnReceiptHeaderChanged(string value)
    {
        HeaderCharCount = value?.Length ?? 0;
        OnPropertyChanged(nameof(PreviewReceipt));
    }

    partial void OnReceiptFooterChanged(string value)
    {
        FooterCharCount = value?.Length ?? 0;
        OnPropertyChanged(nameof(PreviewReceipt));
    }

    // ── Mã QR WiFi trên hóa đơn ───────────────────────────────────────
    [ObservableProperty]
    private string _wifiSsid = "";

    [ObservableProperty]
    private string _wifiPassword = "";

    [ObservableProperty]
    private bool _showWifiPassword;

    private void InitializePrinterSettings()
    {
        HeaderCharCount = ReceiptHeader.Length;
        FooterCharCount = ReceiptFooter.Length;
        ApplyPrinterModel("K80");
        LoadPrinterNames();
    }

    private void ApplyPrinterModel(string model)
    {
        model = model == "K58" ? "K58" : "K80";
        PrinterModel = model;
        if (model == "K58")
        {
            IsK58 = true;
            IsK80 = false;
            PreviewWidth = 300;
        }
        else
        {
            IsK80 = true;
            IsK58 = false;
            PreviewWidth = 380;
        }
        OnPropertyChanged(nameof(PreviewReceipt));
    }

    public ReceiptDataResponse PreviewReceipt => new(StoreName, StoreAddress, Phone, "MAU-000123", "Thu ngân", DateTimeOffset.Now,
        [new(Guid.Empty, Guid.Empty, "DEMO1", "Coca Cola 330ml", 2, 12000, 0, 0, 24000),
         new(Guid.Empty, Guid.Empty, "DEMO2", "Bánh Croissant", 1, 15000, 0, 0, 15000)],
        39000, 0, 0, 39000, 39000, 0, ReceiptHeader, ReceiptFooter)
        { InvoiceNo = "MAU-000123", PaperWidth = IsK58 ? 58 : 80, WifiSsid = WifiSsid, WifiPassword = WifiPassword,
          Payments = [new(Guid.Empty, "Cash", 39000, 0, null, "Success", DateTimeOffset.Now)] };

    partial void OnWifiSsidChanged(string value) => OnPropertyChanged(nameof(PreviewReceipt));
    partial void OnWifiPasswordChanged(string value) => OnPropertyChanged(nameof(PreviewReceipt));
    partial void OnStoreNameChanged(string value) => OnPropertyChanged(nameof(PreviewReceipt));
    partial void OnStoreAddressChanged(string value) => OnPropertyChanged(nameof(PreviewReceipt));
    partial void OnPhoneChanged(string value) => OnPropertyChanged(nameof(PreviewReceipt));

    private void LoadPrinterNames()
    {
        var previous = SelectedPort;
        AvailablePorts.Clear();
        try
        {
            foreach (var printer in _invoiceOutput?.GetPrinterNames() ?? [])
                if (printer != InvoiceOutputService.ChoosePrinter && printer != InvoiceOutputService.SavePdfOption)
                    AvailablePorts.Add(printer);
        }
        catch (Exception ex) { ShowWarning("Không đọc được máy in. Hóa đơn sẽ được lưu PDF. " + ex.Message); }
        AvailablePorts.Add(InvoiceOutputService.SavePdfOption);
        SelectedPort = AvailablePorts.Contains(previous) ? previous
            : AvailablePorts.FirstOrDefault(InvoiceOutputService.IsPhysicalPrinter) ?? InvoiceOutputService.SavePdfOption;
    }

    [RelayCommand]
    private void SelectK80()
    {
        ApplyPrinterModel("K80");
    }

    [RelayCommand]
    private void SelectK58()
    {
        ApplyPrinterModel("K58");
    }

    [RelayCommand]
    private void RefreshPorts()
    {
        LoadPrinterNames();
        ShowInfo("Đã cập nhật danh sách máy in Windows. Nếu không có máy in, hóa đơn sẽ được lưu PDF.");
    }

    [RelayCommand]
    private void ToggleWifiPassword()
    {
        ShowWifiPassword = !ShowWifiPassword;
    }

    [RelayCommand]
    private void GenerateWifiQr()
    {
        if (string.IsNullOrWhiteSpace(WifiSsid))
        {
            ShowWarning("Vui lòng nhập tên WiFi trước khi tạo mã QR.");
            return;
        }
        ShowSuccess($"Đã cập nhật mã QR WiFi cho mạng '{WifiSsid}' trên hóa đơn!");
    }
}
