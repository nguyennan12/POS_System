using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using POS.Contracts.V1.Products;

namespace POS.WinUI.ViewModels.Products;

public partial class ProductsViewModel
{
    private CancellationTokenSource? _policyLoadCts;
    private Guid? _editingUnitId;
    private string _cachedStoreTimezone = string.Empty;
    private string? _cachedTimezoneStoreId;

    public ObservableCollection<UnitConversionResponse> EditingSkuUnits { get; } = [];
    public ObservableCollection<PriceListResponse> EditingSkuPriceLists { get; } = [];

    public IReadOnlyList<string> CustomerGroupOptions { get; } =
        ["Tất cả khách hàng", "Bronze", "Silver", "Gold", "Platinum", "VIP"];

    [ObservableProperty] private ProductSkuItemModel? _selectedEditingSku;
    [ObservableProperty] private UnitConversionResponse? _selectedEditingUnit;
    [ObservableProperty] private bool _isPolicyLoading;
    [ObservableProperty] private string _policyUnitName = string.Empty;
    [ObservableProperty] private string _policyUnitFactor = string.Empty;
    [ObservableProperty] private string _policyUnitPrice = string.Empty;
    [ObservableProperty] private string _policyPrice = string.Empty;
    [ObservableProperty] private string _policyCustomerGroup = "Tất cả khách hàng";
    [ObservableProperty] private DateTime? _policyValidFrom = DateTime.Today;
    [ObservableProperty] private DateTime? _policyValidTo;
    [ObservableProperty] private string _policyFromTime = "00:00";
    [ObservableProperty] private string _policyToTime = "23:59";
    [ObservableProperty] private string _policyStoreTimezone = "Asia/Ho_Chi_Minh";
    [ObservableProperty] private string _policyStatusMessage = string.Empty;
    [ObservableProperty] private bool _isPolicyError;

    public bool HasSelectedSavedSku => SelectedEditingSku != null && SelectedEditingSku.Id != Guid.Empty;
    public bool ShowUnsavedSkuPolicyNotice => SelectedEditingSku == null || SelectedEditingSku.Id == Guid.Empty;
    public bool HasPolicyStatusMessage => !string.IsNullOrWhiteSpace(PolicyStatusMessage);
    public bool HasNoEditingUnits => !IsPolicyLoading && EditingSkuUnits.Count == 0;
    public bool HasNoEditingPriceLists => !IsPolicyLoading && EditingSkuPriceLists.Count == 0;
    public bool IsEditingExistingUnit => _editingUnitId.HasValue;
    public string UnitSaveButtonText => _editingUnitId.HasValue ? "Cập nhật đơn vị" : "Thêm đơn vị";

    public string SelectedEditingSkuLabel => SelectedEditingSku == null
        ? "Chưa chọn SKU"
        : SelectedEditingSku.Id == Guid.Empty
            ? $"{SelectedEditingSku.SkuCode} (chưa lưu)"
            : $"{SelectedEditingSku.SkuCode} — {SelectedEditingSku.SellPrice:N0} đ / {EditBaseUnit}";

    partial void OnPolicyStatusMessageChanged(string value) => OnPropertyChanged(nameof(HasPolicyStatusMessage));

    partial void OnIsPolicyLoadingChanged(bool value)
    {
        OnPropertyChanged(nameof(HasNoEditingUnits));
        OnPropertyChanged(nameof(HasNoEditingPriceLists));
    }

    partial void OnSelectedEditingSkuChanged(ProductSkuItemModel? value)
    {
        foreach (var item in EditingSkus)
        {
            item.IsPolicySelected = ReferenceEquals(item, value);
        }

        OnPropertyChanged(nameof(HasSelectedSavedSku));
        OnPropertyChanged(nameof(ShowUnsavedSkuPolicyNotice));
        OnPropertyChanged(nameof(SelectedEditingSkuLabel));

        _policyLoadCts?.Cancel();
        ResetUnitEditorFields();
        PolicyStatusMessage = string.Empty;
        EditingSkuUnits.Clear();
        EditingSkuPriceLists.Clear();
        OnPropertyChanged(nameof(HasNoEditingUnits));
        OnPropertyChanged(nameof(HasNoEditingPriceLists));

        if (value != null && value.Id != Guid.Empty)
        {
            _policyLoadCts = new CancellationTokenSource();
            _ = LoadSelectedSkuPoliciesAsync(value.Id, _policyLoadCts.Token);
        }
    }

    partial void OnSelectedEditingUnitChanged(UnitConversionResponse? value)
    {
        if (value == null) return;
        _editingUnitId = value.Id;
        PolicyUnitName = value.UnitName;
        PolicyUnitFactor = value.ConversionFactor.ToString("0.####", CultureInfo.InvariantCulture);
        PolicyUnitPrice = value.SellPrice.ToString("0.##", CultureInfo.InvariantCulture);
        OnPropertyChanged(nameof(IsEditingExistingUnit));
        OnPropertyChanged(nameof(UnitSaveButtonText));
    }

    [RelayCommand]
    public void SelectEditingSku(ProductSkuItemModel? sku)
    {
        if (sku != null)
        {
            SelectedEditingSku = sku;
        }
    }

    [RelayCommand]
    public Task OpenEditProductModalForSkuAsync(ProductSkuItemModel? sku)
    {
        if (sku == null) return Task.CompletedTask;
        var product = Products.FirstOrDefault(p => p.Id == sku.ProductId);
        return product == null
            ? Task.CompletedTask
            : OpenEditProductModalInternalAsync(product, sku.Id);
    }

    [RelayCommand]
    public Task ReloadSelectedSkuPoliciesAsync()
    {
        if (SelectedEditingSku == null || SelectedEditingSku.Id == Guid.Empty)
            return Task.CompletedTask;

        _policyLoadCts?.Cancel();
        _policyLoadCts = new CancellationTokenSource();
        return LoadSelectedSkuPoliciesAsync(SelectedEditingSku.Id, _policyLoadCts.Token);
    }

    [RelayCommand]
    public void ApplyQuickUnitPreset(string? preset)
    {
        if (string.IsNullOrWhiteSpace(preset)) return;
        var parts = preset.Split('|');
        if (parts.Length != 2 || !decimal.TryParse(parts[1], NumberStyles.Number, CultureInfo.InvariantCulture, out var factor))
            return;

        _editingUnitId = null;
        SelectedEditingUnit = null;
        PolicyUnitName = parts[0];
        PolicyUnitFactor = factor.ToString("0.####", CultureInfo.InvariantCulture);
        var baseSell = SelectedEditingSku?.SellPrice ?? 0m;
        PolicyUnitPrice = (baseSell * factor).ToString("0.##", CultureInfo.InvariantCulture);
        OnPropertyChanged(nameof(IsEditingExistingUnit));
        OnPropertyChanged(nameof(UnitSaveButtonText));
    }

    [RelayCommand]
    public void BeginEditUnit(UnitConversionResponse? unit)
    {
        if (unit != null)
        {
            SelectedEditingUnit = unit;
        }
    }

    [RelayCommand]
    public void ResetUnitForm()
    {
        ResetUnitEditorFields();
    }

    [RelayCommand]
    public async Task SaveEditingUnitAsync()
    {
        if (SelectedEditingSku == null || SelectedEditingSku.Id == Guid.Empty)
        {
            SetPolicyStatus("Hãy lưu sản phẩm & SKU trước khi thêm đơn vị quy đổi.", isError: true);
            return;
        }

        if (string.IsNullOrWhiteSpace(PolicyUnitName))
        {
            SetPolicyStatus("Vui lòng nhập tên đơn vị quy đổi (ví dụ: Lốc, Thùng).", isError: true);
            return;
        }

        if (!TryParsePositiveDecimal(PolicyUnitFactor, out var factor) || factor <= 0)
        {
            SetPolicyStatus("Hệ số quy đổi phải lớn hơn 0.", isError: true);
            return;
        }

        if (!TryParseNonNegativeDecimal(PolicyUnitPrice, out var sellPrice))
        {
            SetPolicyStatus("Giá bán đơn vị phải là số lớn hơn hoặc bằng 0.", isError: true);
            return;
        }

        var skuId = SelectedEditingSku.Id;
        IsPolicyLoading = true;
        PolicyStatusMessage = string.Empty;

        try
        {
            if (_editingUnitId is { } unitId)
                await _operationsApi.UpdateUnitAsync(skuId, unitId, new(PolicyUnitName.Trim(), factor, sellPrice), CancellationToken.None);
            else
                await _operationsApi.CreateUnitAsync(skuId, new(PolicyUnitName.Trim(), factor, sellPrice), CancellationToken.None);

            ResetUnitEditorFields();
            await LoadSelectedSkuPoliciesAsync(skuId, CancellationToken.None);
            _queryCache.InvalidateByPrefix("products");
            _queryCache.InvalidateByPrefix("pos-catalog");
            SetPolicyStatus("Đã lưu đơn vị quy đổi cho SKU.", isError: false);
        }
        catch (Exception ex)
        {
            SetPolicyStatus($"Không lưu được đơn vị quy đổi: {ex.Message}", isError: true);
        }
        finally
        {
            IsPolicyLoading = false;
        }
    }

    [RelayCommand]
    public async Task CreateEditingPriceListAsync()
    {
        if (SelectedEditingSku == null || SelectedEditingSku.Id == Guid.Empty)
        {
            SetPolicyStatus("Hãy lưu sản phẩm & SKU trước khi tạo bảng giá.", isError: true);
            return;
        }

        if (!TryParseNonNegativeDecimal(PolicyPrice, out var price))
        {
            SetPolicyStatus("Giá áp dụng phải là số lớn hơn hoặc bằng 0.", isError: true);
            return;
        }

        if (!PolicyValidFrom.HasValue)
        {
            SetPolicyStatus("Vui lòng chọn ngày bắt đầu hiệu lực.", isError: true);
            return;
        }

        if (!TimeSpan.TryParseExact(PolicyFromTime.Trim(), @"hh\:mm", CultureInfo.InvariantCulture, out var fromTime) ||
            !TimeSpan.TryParseExact(PolicyToTime.Trim(), @"hh\:mm", CultureInfo.InvariantCulture, out var toTime))
        {
            SetPolicyStatus("Giờ bắt đầu / kết thúc phải theo định dạng HH:mm (ví dụ 00:00).", isError: true);
            return;
        }

        var zoneId = string.IsNullOrWhiteSpace(PolicyStoreTimezone) ? "Asia/Ho_Chi_Minh" : PolicyStoreTimezone;
        var zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId);
        var start = DateTime.SpecifyKind(PolicyValidFrom.Value.Date + fromTime, DateTimeKind.Unspecified);
        var finish = PolicyValidTo.HasValue
            ? DateTime.SpecifyKind(PolicyValidTo.Value.Date + toTime, DateTimeKind.Unspecified)
            : (DateTime?)null;

        if (zone.IsInvalidTime(start) || (finish.HasValue && zone.IsInvalidTime(finish.Value)))
        {
            SetPolicyStatus("Thời điểm đã chọn không hợp lệ theo múi giờ chi nhánh.", isError: true);
            return;
        }

        var from = new DateTimeOffset(start, zone.GetUtcOffset(start));
        DateTimeOffset? to = finish.HasValue ? new DateTimeOffset(finish.Value, zone.GetUtcOffset(finish.Value)) : null;
        if (to.HasValue && to.Value <= from)
        {
            SetPolicyStatus("Thời điểm kết thúc phải sau thời điểm bắt đầu.", isError: true);
            return;
        }

        var customerGroup = string.IsNullOrWhiteSpace(PolicyCustomerGroup) ||
                            string.Equals(PolicyCustomerGroup.Trim(), "Tất cả khách hàng", StringComparison.OrdinalIgnoreCase)
            ? null
            : PolicyCustomerGroup.Trim();

        var skuId = SelectedEditingSku.Id;
        IsPolicyLoading = true;
        PolicyStatusMessage = string.Empty;

        try
        {
            var created = await _operationsApi.CreatePriceAsync(
                skuId,
                new(price, from, to, customerGroup),
                CancellationToken.None);

            EditingSkuPriceLists.Insert(0, created);
            PolicyPrice = string.Empty;
            OnPropertyChanged(nameof(HasNoEditingPriceLists));
            _queryCache.InvalidateByPrefix("pos-catalog");
            SetPolicyStatus("Đã tạo bảng giá theo thời gian cho SKU.", isError: false);
        }
        catch (Exception ex)
        {
            SetPolicyStatus($"Không tạo được bảng giá: {ex.Message}", isError: true);
        }
        finally
        {
            IsPolicyLoading = false;
        }
    }

    private async Task LoadSelectedSkuPoliciesAsync(Guid skuId, CancellationToken ct)
    {
        IsPolicyLoading = true;
        try
        {
            await EnsureStoreTimezoneLoadedAsync(ct);

            var skuRes = await _productApi.GetSkuByIdAsync(skuId, ct);
            ct.ThrowIfCancellationRequested();

            EditingSkuUnits.Clear();
            if (skuRes?.Data?.UnitConversions != null)
            {
                foreach (var unit in skuRes.Data.UnitConversions)
                {
                    EditingSkuUnits.Add(unit);
                }
            }

            EditingSkuPriceLists.Clear();
            try
            {
                var prices = await _operationsApi.GetPriceListsAsync(skuId, ct);
                ct.ThrowIfCancellationRequested();
                foreach (var item in prices)
                {
                    EditingSkuPriceLists.Add(item);
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException)
            {
                // Keep unit conversion editor usable even if server has not exposed GET price-lists yet.
            }
        }
        catch (OperationCanceledException)
        {
            // Ignore superseded SKU selection loads.
        }
        catch (Exception ex)
        {
            SetPolicyStatus($"Không tải được đơn vị / bảng giá của SKU: {ex.Message}", isError: true);
        }
        finally
        {
            IsPolicyLoading = false;
            OnPropertyChanged(nameof(HasNoEditingUnits));
            OnPropertyChanged(nameof(HasNoEditingPriceLists));
        }
    }

    private async Task EnsureStoreTimezoneLoadedAsync(CancellationToken ct)
    {
        if (Guid.TryParse(CurrentStoreId, out var storeId))
        {
            if (_cachedTimezoneStoreId == CurrentStoreId && !string.IsNullOrWhiteSpace(_cachedStoreTimezone))
            {
                PolicyStoreTimezone = _cachedStoreTimezone;
                return;
            }

            try
            {
                var storeRes = await _storeApi.GetByIdAsync(storeId, ct);
                if (storeRes is { Success: true, Data: not null } && !string.IsNullOrWhiteSpace(storeRes.Data.Timezone))
                {
                    _cachedTimezoneStoreId = CurrentStoreId;
                    _cachedStoreTimezone = storeRes.Data.Timezone;
                    PolicyStoreTimezone = _cachedStoreTimezone;
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                // Fallback to default Asia/Ho_Chi_Minh timezone.
            }
        }
    }

    private void ClearSkuPolicyState()
    {
        _policyLoadCts?.Cancel();
        SelectedEditingSku = null;
        ResetUnitEditorFields();
        EditingSkuUnits.Clear();
        EditingSkuPriceLists.Clear();
        PolicyPrice = string.Empty;
        PolicyCustomerGroup = CustomerGroupOptions[0];
        PolicyValidFrom = DateTime.Today;
        PolicyValidTo = null;
        PolicyFromTime = "00:00";
        PolicyToTime = "23:59";
        PolicyStatusMessage = string.Empty;
        OnPropertyChanged(nameof(HasNoEditingUnits));
        OnPropertyChanged(nameof(HasNoEditingPriceLists));
    }

    private void ResetUnitEditorFields()
    {
        _editingUnitId = null;
        SelectedEditingUnit = null;
        PolicyUnitName = string.Empty;
        PolicyUnitFactor = string.Empty;
        PolicyUnitPrice = string.Empty;
        OnPropertyChanged(nameof(IsEditingExistingUnit));
        OnPropertyChanged(nameof(UnitSaveButtonText));
    }

    private void SetPolicyStatus(string message, bool isError)
    {
        IsPolicyError = isError;
        PolicyStatusMessage = message;
    }

    private static bool TryParsePositiveDecimal(string text, out decimal value) =>
        decimal.TryParse(text.Trim().Replace(",", ""), NumberStyles.Number, CultureInfo.InvariantCulture, out value) && value > 0;

    private static bool TryParseNonNegativeDecimal(string text, out decimal value) =>
        decimal.TryParse(text.Trim().Replace(",", ""), NumberStyles.Number, CultureInfo.InvariantCulture, out value) && value >= 0;
}
