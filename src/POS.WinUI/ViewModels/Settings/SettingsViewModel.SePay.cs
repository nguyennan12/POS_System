using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using POS.Contracts.V1.Payments;
namespace POS.WinUI.ViewModels.Settings;
public sealed partial class SettingsViewModel
{
    [ObservableProperty] private SePaySettingsResponse? _sePaySettings;
    [ObservableProperty] private string _sePaySearch = "";
    [ObservableProperty] private string _sePayFilter = "RequiresReconciliation";
    [ObservableProperty] private int _sePayPage = 1;
    [ObservableProperty] private SePayTransactionResponse? _selectedSePayTransaction;
    public ObservableCollection<SePayTransactionResponse> SePayTransactions { get; } = [];
    public bool CanReviewSePay => IsOwner || IsStoreManager;

    [RelayCommand]
    private async Task LoadSePayAsync()
    {
        try
        {
            var settings = await _configApi.GetSePaySettingsAsync();
            SePaySettings = settings?.Data;
            if (!CanReviewSePay) return;
            Guid? store = Guid.TryParse(CurrentStoreId, out var id) ? id : null;
            var response = await _configApi.GetSePayTransactionsAsync(store, SePayFilter.Trim(), SePaySearch.Trim(), Math.Max(1, SePayPage));
            SePayTransactions.Clear();
            if (response?.Data is { } data) foreach (var row in data.Items) SePayTransactions.Add(row);
        }
        catch (Exception ex) { ShowError("Không thể tải cấu hình chuyển khoản: " + ex.Message); }
    }

    [ObservableProperty] private DateTime? _sePayRecoveryFrom = DateTime.Today.AddDays(-7);
    [RelayCommand]
    private async Task RequestSePayRecoveryAsync()
    {
        try
        {
            var result = await _configApi.RequestSePayRecoveryAsync(SePayRecoveryFrom.HasValue ? new DateTimeOffset(SePayRecoveryFrom.Value) : null);
            if (result?.Success == true) ShowInfo("Đã xếp lịch đối soát. Kiểm tra lại giao dịch sau chu kỳ đồng bộ.");
        }
        catch (Exception ex) { ShowError(ex.Message); }
    }

    [RelayCommand]
    private async Task RetrySePayAsync()
    {
        if (SelectedSePayTransaction is not { } row) return;
        try
        {
            var response = await _configApi.RetrySePayTransactionAsync(row.Id);
            if (response?.Success == true) { ShowInfo("Đã yêu cầu kiểm tra lại. Máy chủ vẫn kiểm tra đầy đủ điều kiện thanh toán."); await LoadSePayAsync(); }
        }
        catch (Exception ex) { ShowError(ex.Message); }
    }
}
