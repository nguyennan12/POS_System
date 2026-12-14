using POS.Contracts.V1.Common;
using POS.Contracts.V1.Reports;

namespace POS.WinUI.Core.ApiClients;

public sealed partial class ReportApiClient
{
    public Task<ApiResponse<IReadOnlyList<TopSellingProductItem>>?> TopSellingAsync(DateTimeOffset from, DateTimeOffset to, int limit, Guid? store, CancellationToken ct) =>
        GetAsync<ApiResponse<IReadOnlyList<TopSellingProductItem>>>($"api/v1/reports/top-selling?from={Uri.EscapeDataString(from.ToString("O"))}&to={Uri.EscapeDataString(to.ToString("O"))}&limit={limit}" + (store.HasValue ? $"&storeId={store}" : ""), ct);
    public Task<ApiResponse<IReadOnlyList<SlowMovingItemResponse>>?> SlowMovingAsync(int days, Guid? store, CancellationToken ct) =>
        GetAsync<ApiResponse<IReadOnlyList<SlowMovingItemResponse>>>($"api/v1/reports/slow-moving?days={days}" + (store.HasValue ? $"&storeId={store}" : ""), ct);
    public Task<ApiResponse<ShiftReportResponse>?> ShiftReportAsync(Guid shift, CancellationToken ct) =>
        GetAsync<ApiResponse<ShiftReportResponse>>($"api/v1/reports/shift/{shift}", ct);
}
