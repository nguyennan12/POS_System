using System.Collections.ObjectModel;
using System.Globalization;
using System.Net.Http;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using POS.Contracts.V1.Products;
using POS.WinUI.Core.ApiClients;
using POS.WinUI.Core.Services;

namespace POS.WinUI.ViewModels.Operations;

public sealed partial class SkuPoliciesWorkspaceViewModel(ProductApiClient products, OperationsApiClient api,
    StoreApiClient stores, SessionService session) : SkuWorkspaceViewModel(products, session)
{
    public override string TabId => "SkuPolicies";
    public override string Title => "Bảng giá & Quy đổi đơn vị";
    public override string Subtitle => "Chọn sản phẩm và SKU để cấu hình giá theo thời gian và đơn vị bán quy đổi";
    protected override bool AutoSelectFirstProduct => true;
    protected override bool AutoSelectFirstSku => true;

    public ObservableCollection<UnitConversionResponse> Units { get; } = [];
    public ObservableCollection<PriceListResponse> CreatedPrices { get; } = [];
    [ObservableProperty] private SkuDetailResponse? _skuDetail;
    [ObservableProperty] private UnitConversionResponse? _selectedUnit;
    [ObservableProperty] private string _unitName = "";
    [ObservableProperty] private string _factor = "";
    [ObservableProperty] private string _unitPrice = "";
    [ObservableProperty] private string _price = "";
    [ObservableProperty] private string _customerGroup = "";
    [ObservableProperty] private DateTime? _validFrom = DateTime.Today;
    [ObservableProperty] private DateTime? _validTo;
    [ObservableProperty] private string _fromTime = "00:00";
    [ObservableProperty] private string _toTime = "23:59";
    [ObservableProperty] private string _timezone = "";
    private Guid? _editingUnitId;

    public bool HasSkuDetail => SkuDetail != null;
    public override bool HasUnsavedChanges => !string.IsNullOrWhiteSpace(UnitName) || !string.IsNullOrWhiteSpace(Price) || !string.IsNullOrWhiteSpace(Factor) || !string.IsNullOrWhiteSpace(UnitPrice);

    partial void OnSkuDetailChanged(SkuDetailResponse? value) => OnPropertyChanged(nameof(HasSkuDetail));

    protected override void OnSkuContextChanged()
    {
        Units.Clear();
        CreatedPrices.Clear();
        SkuDetail = null;
        SelectedUnit = null;
        _editingUnitId = null;
        UnitName = Factor = UnitPrice = Price = CustomerGroup = Timezone = "";
    }

    protected override Task OnSkuAutoLoadedAsync(CancellationToken ct)
    {
        if (SelectedSku != null && StoreId.HasValue)
            return LoadPolicyCoreAsync(ct);
        return Task.CompletedTask;
    }

    protected override void OnSkuSelectionInteractiveChanged(SkuResponse? value)
    {
        if (value != null && StoreId.HasValue)
            _ = LoadPolicyAsync();
    }

    private async Task LoadPolicyCoreAsync(CancellationToken ct)
    {
        Require(SelectedSku != null && StoreId.HasValue, "Chọn cửa hàng và SKU.");
        var result = await ProductsApi.GetSkuByIdAsync(SelectedSku!.Id, ct);
        var store = await stores.GetByIdAsync(StoreId!.Value, ct);
        Require(result is { Success: true, Data: not null } && store is { Success: true, Data: not null }, "Không tải được SKU hoặc múi giờ chi nhánh.");
        IReadOnlyList<PriceListResponse> priceLists = [];
        try
        {
            priceLists = await api.GetPriceListsAsync(SelectedSku.Id, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException)
        {
            // Keep policy editor usable even if server hasn't exposed GET price-lists yet.
        }
        ct.ThrowIfCancellationRequested();
        SkuDetail = result!.Data;
        Replace(Units, result.Data!.UnitConversions);
        Replace(CreatedPrices, priceLists);
        Timezone = store!.Data!.Timezone;
    }

    [RelayCommand]
    private Task LoadPolicyAsync() => RunAsync(LoadPolicyCoreAsync, "skus:read");

    [RelayCommand]
    private void NewUnit()
    {
        if (!CanInteract) return;
        _editingUnitId = null;
        SelectedUnit = null;
        UnitName = Factor = UnitPrice = "";
    }

    [RelayCommand]
    private void ClearDraft()
    {
        if (!CanInteract) return;
        _editingUnitId = null;
        SelectedUnit = null;
        UnitName = Factor = UnitPrice = Price = CustomerGroup = "";
    }

    [RelayCommand]
    private void EditUnit()
    {
        if (SelectedUnit == null || !CanInteract) return;
        _editingUnitId = SelectedUnit.Id;
        UnitName = SelectedUnit.UnitName;
        Factor = SelectedUnit.ConversionFactor.ToString(CultureInfo.CurrentCulture);
        UnitPrice = SelectedUnit.SellPrice.ToString(CultureInfo.CurrentCulture);
    }

    [RelayCommand]
    private Task SaveUnitAsync() => RunAsync(async ct =>
    {
        Require(SelectedSku != null, "Chọn SKU.");
        Require(!string.IsNullOrWhiteSpace(UnitName), "Nhập tên đơn vị quy đổi.");
        var sku = SelectedSku!.Id;
        var factor = Number(Factor, "Hệ số quy đổi", true);
        var price = Number(UnitPrice, "Giá bán đơn vị");
        if (_editingUnitId is { } id) await api.UpdateUnitAsync(sku, id, new(UnitName.Trim(), factor, price), ct);
        else await api.CreateUnitAsync(sku, new(UnitName.Trim(), factor, price), ct);
        ct.ThrowIfCancellationRequested();
        _editingUnitId = null;
        UnitName = Factor = UnitPrice = "";
        var result = await ProductsApi.GetSkuByIdAsync(sku, ct);
        ct.ThrowIfCancellationRequested();
        Require(result is { Success: true, Data: not null }, "Đã lưu đơn vị; hãy tải lại SKU trước khi thao tác tiếp.");
        SkuDetail = result!.Data;
        Replace(Units, result.Data!.UnitConversions);
        ShowSuccess("Đã lưu đơn vị quy đổi.");
    }, "skus:manage");

    [RelayCommand]
    private Task SavePriceAsync() => RunAsync(async ct =>
    {
        Require(SelectedSku != null, "Chọn SKU.");
        Require(ValidFrom.HasValue && !string.IsNullOrWhiteSpace(Timezone), "Tải SKU và chọn ngày bắt đầu.");
        Require(TimeSpan.TryParseExact(FromTime, @"hh\:mm", CultureInfo.InvariantCulture, out var fromTime), "Giờ bắt đầu phải theo HH:mm.");
        Require(TimeSpan.TryParseExact(ToTime, @"hh\:mm", CultureInfo.InvariantCulture, out var toTime), "Giờ kết thúc phải theo HH:mm.");
        var zone = TimeZoneInfo.FindSystemTimeZoneById(Timezone);
        var start = DateTime.SpecifyKind(ValidFrom!.Value.Date + fromTime, DateTimeKind.Unspecified);
        var finish = ValidTo.HasValue ? DateTime.SpecifyKind(ValidTo.Value.Date + toTime, DateTimeKind.Unspecified) : (DateTime?)null;
        Require(!zone.IsInvalidTime(start) && (!finish.HasValue || !zone.IsInvalidTime(finish.Value)), "Giờ đã chọn không tồn tại trong múi giờ chi nhánh.");
        var from = new DateTimeOffset(start, zone.GetUtcOffset(start));
        DateTimeOffset? to = finish.HasValue ? new DateTimeOffset(finish.Value, zone.GetUtcOffset(finish.Value)) : null;
        Require(!to.HasValue || to.Value > from, "Thời điểm kết thúc phải sau bắt đầu.");
        var result = await api.CreatePriceAsync(SelectedSku!.Id, new(Number(Price, "Giá bán"), from, to, string.IsNullOrWhiteSpace(CustomerGroup) ? null : CustomerGroup.Trim()), ct);
        ct.ThrowIfCancellationRequested();
        CreatedPrices.Insert(0, result);
        Price = CustomerGroup = "";
        ShowSuccess("Đã tạo bảng giá. Máy chủ áp dụng theo thời gian và nhóm khách đã chọn.");
    }, "skus:price_override");

    protected override void ClearContext()
    {
        base.ClearContext();
        OnSkuContextChanged();
        Timezone = "";
        ValidTo = null;
    }
}
