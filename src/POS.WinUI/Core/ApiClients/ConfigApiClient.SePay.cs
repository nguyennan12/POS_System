using POS.Contracts.V1.Common;
using POS.Contracts.V1.Payments;
namespace POS.WinUI.Core.ApiClients;
public sealed partial class ConfigApiClient
{
    public Task<ApiResponse<SePaySettingsResponse>?> GetSePaySettingsAsync(CancellationToken ct = default) =>
        GetAsync<ApiResponse<SePaySettingsResponse>>("api/v1/payments/sepay/settings", ct);
    public Task<ApiResponse<SePayTransactionPage>?> GetSePayTransactionsAsync(Guid? storeId, string? status, string? search, int page, CancellationToken ct = default) =>
        GetAsync<ApiResponse<SePayTransactionPage>>("api/v1/payments/sepay/transactions?page=" + page
            + (storeId.HasValue ? "&storeId=" + storeId : "")
            + "&status=" + Uri.EscapeDataString(status ?? "") + "&search=" + Uri.EscapeDataString(search ?? ""), ct);
    public Task<ApiResponse<bool>?> RequestSePayRecoveryAsync(DateTimeOffset? from, CancellationToken ct = default) =>
        PostAsync<ApiResponse<bool>>("api/v1/payments/sepay/reconcile" + (from.HasValue ? "?from=" + Uri.EscapeDataString(from.Value.ToString("O")) : ""), new { }, ct);
    public Task<ApiResponse<bool>?> RetrySePayTransactionAsync(Guid id, CancellationToken ct = default) =>
        PostAsync<ApiResponse<bool>>($"api/v1/payments/sepay/transactions/{id}/retry", new { }, ct);
}
