using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using POS.Contracts.V1.Orders;
using POS.WinUI.Core.ApiClients;
using POS.WinUI.Core.Services;

namespace POS.WinUI.ViewModels.Operations;

public sealed partial class OrderManagementWorkspaceViewModel(OrderApiClient api, IConfirmDialogService dialogs,
    SessionService session) : ApiWorkspaceViewModel(session)
{
    public override string TabId => "OrderManagement";
    public override string Title => "Danh sách đơn hàng";
    public override string Subtitle => "Tra đơn nháp, đơn chờ và khoản đã thu trước khi xử lý";
    public ObservableCollection<OrderSummaryResponse> Orders { get; } = [];
    public IReadOnlyList<Choice> Statuses { get; } = [new("", "Tất cả trạng thái"), new("Draft", "Nháp"), new("Confirmed", "Chờ thanh toán"), new("Paid", "Đã thanh toán"), new("Cancelled", "Đã hủy")];
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private DateTime? _from = DateTime.Today.AddDays(-7);
    [ObservableProperty] private DateTime? _to = DateTime.Today;
    private bool _hasInitialized;

    partial void OnStatusChanged(string value) => TriggerAutoSearch();
    partial void OnFromChanged(DateTime? value) => TriggerAutoSearch();
    partial void OnToChanged(DateTime? value) => TriggerAutoSearch();

    private void TriggerAutoSearch()
    {
        if (!_hasInitialized || !CanInteract) return;
        if (From.HasValue && To.HasValue && From.Value.Date > To.Value.Date) { Error = "Ngày bắt đầu phải trước hoặc bằng ngày kết thúc."; return; }
        Error = null;
        Page = 1;
        _ = InitializeAsync();
    }
    [ObservableProperty] private int _page = 1;
    [ObservableProperty] private int _totalCount;
    [ObservableProperty] private OrderSummaryResponse? _selected;
    [ObservableProperty] private OrderDetailResponse? _detail;
    [ObservableProperty] private string _cancelReason = "";
    public string PageText => $"Trang {Page} / {Math.Max(1, (int)Math.Ceiling(TotalCount / 20d))} — {TotalCount} đơn";
    public decimal PaidAmount => Detail?.Payments.Where(p => p.Status == "Success").Sum(p => p.Amount - (p.ChangeAmount ?? 0)) ?? 0;
    public decimal RemainingAmount => Math.Max(0, (Detail?.GrandTotal ?? 0) - PaidAmount);
    public bool CanCancelSelected => Detail is { Status: "Draft" or "Confirmed" } && !Detail.Payments.Any(p => p.Status == "Success")
        && (HasPermission("orders:cancel") || (HasPermission("orders:cancel_own") && Detail.CreatedBy.ToString() == SessionService.EmployeeId));
    public override bool HasUnsavedChanges => !string.IsNullOrWhiteSpace(CancelReason);
    partial void OnSelectedChanged(OrderSummaryResponse? value) { Detail = null; CancelReason = ""; }
    partial void OnDetailChanged(OrderDetailResponse? value) { OnPropertyChanged(nameof(PaidAmount)); OnPropertyChanged(nameof(RemainingAmount)); OnPropertyChanged(nameof(CanCancelSelected)); }
    public override Task InitializeAsync() => RunAsync(async ct => { RequireSavedChanges(); await LoadAsync(ct); _hasInitialized = true; }, "orders:read");
    private async Task LoadAsync(CancellationToken ct)
    {
        Require(!From.HasValue || !To.HasValue || From.Value.Date <= To.Value.Date, "Ngày bắt đầu phải trước hoặc bằng ngày kết thúc.");
        var result = await api.GetOrdersAsync(new(StoreId: StoreId, Status: string.IsNullOrWhiteSpace(Status) ? null : Status,
            From: From.HasValue ? new DateTimeOffset(From.Value.Date) : null, To: To.HasValue ? new DateTimeOffset(To.Value.Date.AddDays(1).AddTicks(-1)) : null, PageNumber: Page, PageSize: 20), ct);
        Require(result is { Success: true, Data: not null }, "Không tải được đơn hàng."); ct.ThrowIfCancellationRequested();
        Replace(Orders, result!.Data!.Items); TotalCount = result.Data.TotalCount; Selected = null; OnPropertyChanged(nameof(PageText));
    }
    [RelayCommand] private Task SearchAsync() { Page = 1; return InitializeAsync(); }
    [RelayCommand] private Task PreviousAsync() { if (Page > 1 && CanInteract) Page--; return InitializeAsync(); }
    [RelayCommand] private Task NextAsync() { if (Page * 20 < TotalCount && CanInteract) Page++; return InitializeAsync(); }
    [RelayCommand] private Task DetailsAsync() => RunAsync(async ct =>
    {
        Require(Selected != null, "Chọn đơn hàng."); var response = await api.GetOrderByIdAsync(Selected!.Id, ct);
        Require(response is { Success: true, Data: not null }, "Không tải được chi tiết đơn."); ct.ThrowIfCancellationRequested(); Detail = response!.Data;
    }, "orders:read");
    [RelayCommand] private Task CancelOrderAsync() => RunAsync(async ct =>
    {
        Require(CanCancelSelected && Detail != null && Selected?.Id == Detail.Id, "Chỉ hủy đơn đủ quyền, chưa thu tiền và còn ở trạng thái cho phép.");
        Require(!string.IsNullOrWhiteSpace(CancelReason), "Nhập lý do hủy đơn."); var id = Detail!.Id;
        if (!await dialogs.ShowDangerConfirmAsync("Hủy đơn hàng", $"Hủy đơn {id}?", confirmText: "Hủy đơn")) return;
        ct.ThrowIfCancellationRequested(); var result = await api.CancelOrderAsync(id, new(CancelReason.Trim()), ct);
        Require(result is { Success: true, Data: not null }, result?.Error?.Message ?? "Không hủy được đơn.");
        await LoadAsync(ct); CancelReason = ""; ShowSuccess("Máy chủ đã xác nhận hủy đơn.");
    });
    protected override void ClearContext() { Orders.Clear(); Selected = null; Detail = null; Page = 1; TotalCount = 0; CancelReason = ""; }
}
