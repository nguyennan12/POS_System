using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using POS.Contracts.V1.Payments;
using POS.WinUI.Core.ApiClients;
using POS.WinUI.Core.Services;

namespace POS.WinUI.ViewModels.Operations;

public sealed partial class SePayWorkspaceViewModel(ConfigApiClient api, IConfirmDialogService dialogs, SessionService session) : ApiWorkspaceViewModel(session)
{
    public override string TabId => "Reconciliation";
    public override string Title => "Đối soát chuyển khoản";
    public override string Subtitle => "Kiểm tra giao dịch cần xử lý và yêu cầu máy chủ đối soát lại";
    public ObservableCollection<SePayTransactionResponse> Transactions { get; } = [];
    public IReadOnlyList<Choice> Statuses { get; } = [new("", "Tất cả trạng thái"), new("RequiresReconciliation", "Cần đối soát"), new("Received", "Đã nhận"), new("Retry", "Cần thử lại"), new("Processed", "Đã xử lý")];
    [ObservableProperty] private SePaySettingsResponse? _settings;
    [ObservableProperty] private SePayTransactionResponse? _selected;
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private int _page = 1;
    [ObservableProperty] private bool _hasMore;
    [ObservableProperty] private DateTime? _recoveryFrom = DateTime.Today.AddDays(-7);
    public string PageText => $"Trang {Page} — {Transactions.Count} giao dịch";
    public string ReconciledThroughDisplay => Settings?.ReconciledThrough is { } dt
        ? dt.ToLocalTime().ToString("dd/MM/yyyy HH:mm:ss")
        : "Chưa có mốc đối soát";
    partial void OnSettingsChanged(SePaySettingsResponse? value) => OnPropertyChanged(nameof(ReconciledThroughDisplay));
    partial void OnStatusChanged(string value)
    {
        if (!IsLoading && SessionService.IsLoggedIn)
        {
            Page = 1;
            _ = InitializeAsync();
        }
    }
    public override Task InitializeAsync() => RunAsync(LoadAsync, "payments:read");
    private async Task LoadAsync(CancellationToken ct)
    {
        Require(IsOwner || IsStoreManager, "Chỉ chủ chuỗi hoặc quản lý được đối soát giao dịch.");
        var settings = await api.GetSePaySettingsAsync(ct);
        var result = await api.GetSePayTransactionsAsync(StoreId, Status, Search, Page, ct);
        Require(settings is { Success: true, Data: not null } && result is { Success: true, Data: not null }, "Không tải được dữ liệu đối soát.");
        ct.ThrowIfCancellationRequested(); Settings = settings!.Data; Replace(Transactions, result!.Data!.Items);
        HasMore = result.Data.HasMore; Selected = null; OnPropertyChanged(nameof(PageText));
    }
    [RelayCommand] private Task SearchAsync() { Page = 1; return InitializeAsync(); }
    [RelayCommand] private Task PreviousAsync() { if (Page > 1 && CanInteract) Page--; return InitializeAsync(); }
    [RelayCommand] private Task NextAsync() { if (HasMore && CanInteract) Page++; return InitializeAsync(); }
    [RelayCommand] private Task RetryAsync() => RunAsync(async ct =>
    {
        Require(IsOwner || IsStoreManager, "Bạn không được đối soát giao dịch."); Require(Selected != null, "Chọn giao dịch cần kiểm tra lại.");
        var id = Selected!.Id;
        if (!await dialogs.ShowConfirmAsync(new() { Title = "Kiểm tra lại giao dịch", Message = "Máy chủ sẽ xác minh giao dịch theo các điều kiện thanh toán hiện tại. Tiếp tục?", ConfirmText = "Kiểm tra lại", CancelText = "Hủy" })) return;
        ct.ThrowIfCancellationRequested(); var result = await api.RetrySePayTransactionAsync(id, ct);
        Require(result?.Success == true, result?.Error?.Message ?? "Không gửi được yêu cầu.");
        await LoadAsync(ct); ShowInfo("Đã yêu cầu kiểm tra lại. Trạng thái thanh toán do máy chủ xác nhận.");
    }, "payments:create_own");
    [RelayCommand] private Task RecoverAsync() => RunAsync(async ct =>
    {
        Require(RecoveryFrom.HasValue && RecoveryFrom.Value.Date <= DateTime.Today, "Chọn ngày bắt đầu không nằm trong tương lai.");
        if (!await dialogs.ShowConfirmAsync(new() { Title = "Yêu cầu đối soát", Message = $"Yêu cầu máy chủ đối soát từ {RecoveryFrom:dd/MM/yyyy}?", ConfirmText = "Gửi yêu cầu", CancelText = "Hủy" })) return;
        ct.ThrowIfCancellationRequested(); var result = await api.RequestSePayRecoveryAsync(new DateTimeOffset(RecoveryFrom!.Value.Date), ct);
        Require(result?.Success == true, result?.Error?.Message ?? "Không gửi được yêu cầu đối soát.");
        ShowInfo("Đã xếp lịch đối soát trên máy chủ. Bấm làm mới sau chu kỳ đồng bộ để xem kết quả.");
    }, "config:manage_global");
    protected override void ClearContext() { Settings = null; Selected = null; Transactions.Clear(); Search = ""; Page = 1; HasMore = false; }
}
