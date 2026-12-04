using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using POS.Contracts.V1.AI;
using POS.Contracts.V1.Orders;
using POS.WinUI.Core.ApiClients;
namespace POS.WinUI.ViewModels.AiAssistant;

public sealed partial class AiOrderProposalItemViewModel(AiOrderProposalItemResponse item) : ObservableObject
{
    public AiOrderProposalItemResponse Item { get; } = item;
    [ObservableProperty] private AiOrderCandidate? _selectedCandidate;
    [ObservableProperty] private string _search = item.Query;
    [ObservableProperty] private IReadOnlyList<AiOrderCandidate> _candidates = item.Candidates;
    public bool NeedsSelection => Item.Resolution != "Resolved";
    public string Resolution => Item.SkuId is null && Candidates.Count > 0 ? "Cần chọn SKU" : Item.Resolution switch { "Resolved" => "Đã xác định", "Ambiguous" => "Cần chọn SKU",
        "NotFound" => "Chưa tìm thấy", "Inactive" => "Ngừng bán", "InsufficientStock" => "Không đủ tồn", _ => Item.Resolution };
    public string Description => Item.SkuId is null
        ? $"{Item.Query} × {Item.Quantity}\n{Resolution} · Chọn sản phẩm để xem giá và tồn kho."
        : $"{Item.Name ?? Item.Query} ({Item.SkuCode}) × {Item.Quantity}\nGiá: {Item.Price:N0}đ · Tồn: {Item.Stock} · {Resolution}\n{Item.Location ?? "Chưa có vị trí kệ"}";
    partial void OnCandidatesChanged(IReadOnlyList<AiOrderCandidate> value)
    {
        SelectedCandidate = null;
        OnPropertyChanged(nameof(Resolution));
        OnPropertyChanged(nameof(Description));
    }
}

public sealed partial class AiOrderProposalViewModel : ObservableObject
{
    private readonly AiOrderProposalApiClient _api;
    private readonly Func<bool> _canOpen;
    private readonly Action<OrderDetailResponse> _open;
    private readonly CancellationTokenSource _lifetime = new();
    [ObservableProperty] private AiOrderProposalResponse _proposal;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _message = "Đề xuất không giữ hàng. Kiểm tra và xác nhận để tạo đơn nháp.";
    public IReadOnlyList<AiOrderProposalItemViewModel> Items { get; private set; } = [];
    public bool CanConfirm => !IsBusy && !_lifetime.IsCancellationRequested &&
        (Proposal.Status == "Committed" || Proposal.Status == "Pending" && Proposal.ExpiresAt > DateTime.UtcNow && Proposal.Items.All(i => i.Resolution == "Resolved"));
    public string StatusLabel => Proposal.Status switch { "Pending" => "Chờ xác nhận", "NeedsSelection" => "Cần chọn sản phẩm",
        "Committed" => "Đã tạo đơn nháp", "Rejected" => "Đã hủy", "Expired" => "Đã hết hạn", _ => Proposal.Status };
    public string Summary => $"{StatusLabel} · Hết hạn: {Proposal.ExpiresAt.ToLocalTime():HH:mm}\nTạm tính {Proposal.Subtotal:N0}đ · Giảm {Proposal.Discount:N0}đ · Thuế {Proposal.Tax:N0}đ\nTổng dự kiến: {Proposal.Total:N0}đ";
    public AiOrderProposalViewModel(AiOrderProposalResponse proposal, AiOrderProposalApiClient api, Func<bool> canOpen, Action<OrderDetailResponse> open)
    { _proposal = proposal; _api = api; _canOpen = canOpen; _open = open; Update(proposal); }
    partial void OnIsBusyChanged(bool value) => ConfirmCommand.NotifyCanExecuteChanged();
    public void Invalidate() { _lifetime.Cancel(); ConfirmCommand.NotifyCanExecuteChanged(); }
    private void Update(AiOrderProposalResponse p)
    {
        Proposal = p; Items = p.Items.Select(i => new AiOrderProposalItemViewModel(i)).ToArray();
        OnPropertyChanged(nameof(Items)); OnPropertyChanged(nameof(Summary)); OnPropertyChanged(nameof(CanConfirm));
        ConfirmCommand.NotifyCanExecuteChanged();
    }
    [RelayCommand(CanExecute = nameof(CanConfirm))]
    private Task ConfirmAsync() => RunAsync(async () =>
    {
        if (!_canOpen()) { Message = "Giỏ hiện tại còn hàng hoặc đang thanh toán. Hãy xử lý giỏ trước khi mở đơn AI."; return; }
        var order = await _api.ConfirmAsync(Proposal.Id, Proposal.Revision, _lifetime.Token);
        if (_lifetime.IsCancellationRequested) return;
        _open(order);
        Update(Proposal with { Status = "Committed", CommittedOrderId = order.Id });
        Message = "Đã mở đơn nháp trong màn hình bán hàng. Thanh toán theo quy trình POS.";
    });
    [RelayCommand]
    private Task RefreshAsync() => RunAsync(async () => Update(await _api.GetProposalAsync(Proposal.Id, _lifetime.Token)));
    [RelayCommand]
    private Task RejectAsync() => RunAsync(async () => Update(await _api.RejectAsync(Proposal.Id, Proposal.Revision, _lifetime.Token)));
    [RelayCommand]
    private Task SelectAsync(AiOrderProposalItemViewModel? item) => RunAsync(async () =>
    {
        if (item?.SelectedCandidate is not { } candidate) { Message = "Chọn sản phẩm trước."; return; }
        Update(await _api.SelectAsync(Proposal.Id, item.Item.Id, candidate.SkuId, Proposal.Revision, _lifetime.Token));
    });
    [RelayCommand]
    private Task SearchAsync(AiOrderProposalItemViewModel? item) => RunAsync(async () =>
    {
        if (item is null) return;
        item.Candidates = await _api.SearchAsync(Proposal.Id, item.Search, _lifetime.Token);
        Message = item.Candidates.Count == 0 ? "Không tìm thấy SKU. Thử tên hoặc mã khác." : "Chọn SKU rồi bấm Chọn SKU.";
    });
    private async Task RunAsync(Func<Task> action)
    {
        if (IsBusy || _lifetime.IsCancellationRequested) return;
        IsBusy = true;
        try { await action(); }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (AiOrderProposalConflictException ex)
        {
            Message = ex.Message;
            if (ex.Error.UpdatedProposal is { } updated) Update(updated);
            else
            {
                try { Update(await _api.GetProposalAsync(Proposal.Id, _lifetime.Token)); }
                catch (Exception) { Message += " Bấm Tải lại để kiểm tra trạng thái."; }
            }
        }
        catch (Exception ex) { Message = ex.Message + " Có thể tải lại và thử lại; xác nhận lặp dùng cùng đơn."; }
        finally { IsBusy = false; }
    }
}
