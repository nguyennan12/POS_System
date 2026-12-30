using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using POS.Contracts.V1.Config;
using POS.Contracts.V1.Stores;
using POS.WinUI.Core.Constants;

namespace POS.WinUI.ViewModels.Settings;

public sealed partial class SettingsViewModel
{
    // ── Thông tin cửa hàng ──────────────────────────────────────────
    [ObservableProperty]
    private string _storeName = "Cửa Hàng Trung Tâm";

    [ObservableProperty]
    private string _taxCode = "0101234567";

    [ObservableProperty]
    private string _phone = "0901234567";

    [ObservableProperty]
    private string _businessEmail = "contact@abcmart.vn";

    [ObservableProperty]
    private string _storeAddress = "123 Đường Nguyễn Huệ, Quận 1, TP. Hồ Chí Minh";

    [ObservableProperty]
    private string _businessCategory = "Bán lẻ & Siêu thị mini";

    [ObservableProperty]
    private string _timezone = "Asia/Ho_Chi_Minh";

    [ObservableProperty]
    private string _currencyCode = "VND";

    private void InitializeStoreSettings()
    {
        // Khởi tạo các giá trị mặc định cho mô hình bán lẻ
        BusinessCategory = "Bán lẻ & Siêu thị mini";
        Timezone = "Asia/Ho_Chi_Minh";
        CurrencyCode = "VND";
    }

    public async Task LoadSettingsAsync()
    {
        if (IsLoading) return;
        IsLoading = true;

        try
        {
            if (Guid.TryParse(CurrentStoreId, out var storeGuid))
            {
                ApplyPrinterModel("K80");
                AutoPrintReceipt = true;
                PrintCopies = 1;
                WifiSsid = "";
                WifiPassword = "";
                ReceiptHeader = "";
                ReceiptFooter = "";
                // 1. Tải thông tin Store từ Backend Store API
                var storeRes = await _storeApi.GetByIdAsync(storeGuid);
                if (storeRes?.Success == true && storeRes.Data is { } s)
                {
                    if (!string.IsNullOrWhiteSpace(s.Name)) StoreName = s.Name;
                    if (!string.IsNullOrWhiteSpace(s.Address)) StoreAddress = s.Address;
                    if (!string.IsNullOrWhiteSpace(s.Phone)) Phone = s.Phone;
                    if (!string.IsNullOrWhiteSpace(s.TaxCode)) TaxCode = s.TaxCode;
                    if (!string.IsNullOrWhiteSpace(s.Timezone)) Timezone = s.Timezone;
                    if (!string.IsNullOrWhiteSpace(s.CurrencyCode)) CurrencyCode = s.CurrencyCode;
                    ReceiptHeader = s.ReceiptHeader ?? "";
                    ReceiptFooter = s.ReceiptFooter ?? "";
                }

                // 2. Tải cấu hình thiết bị từ SystemConfig
                var configRes = await _configApi.GetStoreConfigAsync(storeGuid);
                if (configRes?.Success == true && configRes.Data?.Configs is { } dict)
                {
                    if (dict.TryGetValue("business_email", out var email) && !string.IsNullOrWhiteSpace(email))
                        BusinessEmail = email;

                    if (dict.TryGetValue("printer_model", out var model) && !string.IsNullOrWhiteSpace(model))
                        ApplyPrinterModel(model);

                    SelectedPort = dict.GetValueOrDefault("printer_name") ?? dict.GetValueOrDefault("printer_port") ?? "";
                    LoadPrinterNames();

                    if (dict.TryGetValue("auto_print", out var autoStr) && bool.TryParse(autoStr, out var autoP))
                        AutoPrintReceipt = autoP;

                    if (dict.TryGetValue("print_copies", out var copiesStr) && int.TryParse(copiesStr, out var copies))
                        PrintCopies = Math.Clamp(copies, 1, 3);

                    WifiSsid = dict.GetValueOrDefault("wifi_ssid") ?? "";
                    WifiPassword = dict.GetValueOrDefault("wifi_password") ?? "";
                }
            }
        }
        catch (Exception ex)
        {
            ShowError($"Không thể tải cấu hình cửa hàng: {ex.Message}");
        }
        finally
        {
            IsLoading = false;
        }
    }

    public bool CanManageStoreProfile => HasPermission(AppPermissions.Stores.Manage);
    public bool CanManageStoreConfig => HasPermission(AppPermissions.Config.ManageStore);
    public bool IsStoreProfileReadOnly => !CanManageStoreProfile;
    public bool IsStoreConfigReadOnly => !CanManageStoreConfig;

    [RelayCommand]
    private async Task SaveAllSettingsAsync()
    {
        if (!CanManageStoreProfile && !CanManageStoreConfig)
        {
            ShowError("Tài khoản hiện tại không có quyền chỉnh sửa cài đặt cửa hàng.");
            return;
        }

        if (CanManageStoreProfile && string.IsNullOrWhiteSpace(StoreName))
        {
            ShowError("Tên cửa hàng không được để trống.");
            return;
        }

        if (CanManageStoreProfile && ReceiptHeader.Length > 300)
        {
            ShowError("Tiêu đề hóa đơn không được vượt quá 300 ký tự.");
            return;
        }

        if (CanManageStoreProfile && ReceiptFooter.Length > 300)
        {
            ShowError("Chân trang hóa đơn không được vượt quá 300 ký tự.");
            return;
        }

        IsSaving = true;

        try
        {
            if (Guid.TryParse(CurrentStoreId, out var storeGuid))
            {
                // 1. Cập nhật thông tin cửa hàng (chỉ Owner / tài khoản có quyền stores:manage)
                var savedStoreProfile = false;
                if (CanManageStoreProfile)
                {
                    var storeReq = new UpdateStoreRequest(
                        Name: StoreName.Trim(),
                        Address: StoreAddress?.Trim(),
                        Phone: Phone?.Trim(),
                        Timezone: Timezone,
                        CurrencyCode: CurrencyCode,
                        TaxCode: TaxCode?.Trim(),
                        ReceiptHeader: ReceiptHeader?.Trim(),
                        ReceiptFooter: ReceiptFooter?.Trim()
                    );

                    var updateStoreRes = await _storeApi.UpdateAsync(storeGuid, storeReq);
                    if (updateStoreRes?.Success != true)
                    {
                        ShowError(updateStoreRes?.Message ?? "Không thể cập nhật thông tin cửa hàng.");
                        return;
                    }

                    savedStoreProfile = true;
                }

                // 2. Cập nhật cấu hình cửa hàng & thiết bị (Owner / StoreManager có quyền config:manage_store)
                if (CanManageStoreConfig)
                {
                    var configMap = new Dictionary<string, string>
                    {
                        ["business_email"] = BusinessEmail?.Trim() ?? string.Empty,
                        ["business_category"] = "Retail",
                        ["printer_model"] = PrinterModel ?? "K80",
                        ["printer_name"] = SelectedPort,
                        ["printer_port"] = SelectedPort,
                        ["auto_print"] = AutoPrintReceipt.ToString().ToLowerInvariant(),
                        ["print_copies"] = PrintCopies.ToString(),
                        ["wifi_ssid"] = WifiSsid?.Trim() ?? string.Empty,
                        ["wifi_password"] = WifiPassword?.Trim() ?? string.Empty,
                    };

                    var configRes = await _configApi.UpdateStoreConfigAsync(storeGuid, new UpdateStoreConfigRequest(configMap));
                    if (configRes?.Success != true)
                    {
                        ShowWarning(savedStoreProfile
                            ? "Đã lưu thông tin cửa hàng, nhưng cấu hình máy in chưa được lưu vào server."
                            : (configRes?.Message ?? "Không thể lưu cấu hình thiết bị lên server."));
                        return;
                    }
                }

                ShowSuccess(savedStoreProfile && CanManageStoreConfig
                    ? "Lưu toàn bộ thông tin cửa hàng và cấu hình máy in thành công!"
                    : savedStoreProfile
                        ? "Đã lưu thông tin cửa hàng thành công!"
                        : "Đã lưu cấu hình thiết bị & vận hành cửa hàng thành công!");
            }
            else
            {
                ShowSuccess("Đã lưu cấu hình thiết bị trên máy trạm.");
            }
        }
        catch (Exception ex)
        {
            ShowError($"Lỗi khi lưu cài đặt: {ex.Message}");
        }
        finally
        {
            IsSaving = false;
        }
    }
}
