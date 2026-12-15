using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using POS.Contracts.V1.Promotions;
using POS.WinUI.Core.ApiClients;
using POS.WinUI.Core.Services;

namespace POS.WinUI.ViewModels.Operations;

public sealed partial class VouchersWorkspaceViewModel(PromotionApiClient promotions, OperationsApiClient api,
    IConfirmDialogService dialogs, SessionService session) : ApiWorkspaceViewModel(session)
{
    public override string TabId => "VoucherManagement";
    public override string Title => "Quản lý mã voucher";
    public override string Subtitle => "Sửa hiệu lực, giới hạn sử dụng hoặc thu hồi mã đã phát hành";
    public ObservableCollection<VoucherResponse> Vouchers { get; } = [];
    public IReadOnlyList<Choice> Statuses { get; } = [new("", "Tất cả trạng thái"), new("true", "Đang hoạt động"), new("false", "Đã khóa")];
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private VoucherResponse? _selected;
    [ObservableProperty] private int _page = 1;
    [ObservableProperty] private int _totalCount;
    [ObservableProperty] private string _maxUses = "";
    [ObservableProperty] private string _perCustomerLimit = "";
    [ObservableProperty] private DateTime? _expiresAt;
    [ObservableProperty] private string _expiryTime = "23:59";
    [ObservableProperty] private bool _active;
    private Guid? _editingId;
    public string PageText => $"Trang {Page} / {Math.Max(1, (int)Math.Ceiling(TotalCount / 20d))} — {TotalCount} mã";
    public override Task InitializeAsync() => RunAsync(async ct => { RequireSavedChanges(); await LoadAsync(ct); }, "vouchers:read");
    private async Task LoadAsync(CancellationToken ct)
    {
        var result = await promotions.GetAllVouchersAsync(new(Search.Trim(), bool.TryParse(Status, out var state) ? state : null, Page, 20), ct);
        Require(result is { Success: true, Data: not null }, "Không tải được voucher."); ct.ThrowIfCancellationRequested();
        Replace(Vouchers, result!.Data!.Items); TotalCount = result.Data.TotalCount; Selected = null; OnPropertyChanged(nameof(PageText));
    }
    [RelayCommand] private Task SearchAsync() { Page = 1; return InitializeAsync(); }
    [RelayCommand] private Task PreviousAsync() { if (Page > 1 && CanBrowse) Page--; return InitializeAsync(); }
    [RelayCommand] private Task NextAsync() { if (Page * 20 < TotalCount && CanBrowse) Page++; return InitializeAsync(); }
    [RelayCommand] private void Edit()
    {
        if (Selected == null || !CanBrowse || !HasPermission("vouchers:manage")) return;
        _editingId = Selected.Id; MaxUses = Selected.MaxUses.ToString(); PerCustomerLimit = Selected.PerCustomerLimit.ToString();
        ExpiresAt = Selected.ExpiresAt?.LocalDateTime.Date; ExpiryTime = Selected.ExpiresAt?.LocalDateTime.ToString("HH:mm") ?? "23:59"; Active = Selected.IsActive; IsEditing = true;
    }
    [RelayCommand] private void Cancel() { if (CanInteract) { IsEditing = false; _editingId = null; } }
    [RelayCommand] private Task SaveAsync() => RunAsync(async ct =>
    {
        Require(IsEditing && _editingId.HasValue, "Chọn voucher để sửa.");
        Require(int.TryParse(MaxUses, out var max) && max > 0, "Tổng lượt dùng phải là số nguyên lớn hơn 0.");
        Require(int.TryParse(PerCustomerLimit, out var perCustomer) && perCustomer > 0, "Lượt dùng mỗi khách phải là số nguyên lớn hơn 0.");
        Require(TimeSpan.TryParseExact(ExpiryTime, @"hh\:mm", System.Globalization.CultureInfo.InvariantCulture, out var time), "Giờ hết hạn phải theo HH:mm.");
        DateTimeOffset? expiry = ExpiresAt.HasValue ? new DateTimeOffset(ExpiresAt.Value.Date + time) : null;
        await api.UpdateVoucherAsync(_editingId!.Value, new(max, perCustomer, expiry, Active), ct); ct.ThrowIfCancellationRequested();
        IsEditing = false; _editingId = null; await LoadAsync(ct); ShowSuccess("Đã cập nhật voucher.");
    }, "vouchers:manage");
    [RelayCommand] private Task DeleteAsync() => RunAsync(async ct =>
    {
        Require(Selected != null, "Chọn voucher cần xóa."); var id = Selected!.Id;
        if (!await dialogs.ShowDangerConfirmAsync("Xóa voucher", $"Xóa mã {Selected.Code}? Với mã đã sử dụng, nên sửa trạng thái thành khóa để giữ lịch sử.")) return;
        ct.ThrowIfCancellationRequested(); await api.DeleteVoucherAsync(id, ct); await LoadAsync(ct); ShowSuccess("Đã xóa voucher.");
    }, "vouchers:manage");
    protected override void ClearContext() { Vouchers.Clear(); Selected = null; _editingId = null; Page = 1; TotalCount = 0; MaxUses = PerCustomerLimit = Search = ""; }
}
