using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using POS.Contracts.V1.Common;
using POS.Contracts.V1.Shifts;
using POS.WinUI.Core.Constants;
using POS.WinUI.Core.Services;

namespace POS.WinUI.Core.ApiClients;

///  
/// Client gọi REST API cho tài nguyên ca làm việc 'shifts'
/// </summary>
public sealed class ShiftApiClient : BaseApiClient
{
  public ShiftApiClient(HttpClient http, SessionService session)
      : base(http, session) { }


  /// Lấy thông tin ca làm việc đang mở hiện tại của một cửa hàng hoặc theo quầy (kèm thống kê doanh thu tức thời)
  /// </summary>
  public Task<ApiResponse<ShiftSummaryResponse>?> GetCurrentShiftAsync(Guid storeId, Guid? registerId = null, CancellationToken ct = default)
  {
    var url = $"{ApiRoutes.Shifts.Current}?storeId={storeId}";
    if (registerId.HasValue)
    {
      url += $"&registerId={registerId.Value}";
    }
    return GetAsync<ApiResponse<ShiftSummaryResponse>>(url, ct);
  }


  /// Mở ca làm việc mới kèm số tiền mặt ban đầu
  /// </summary>
  public Task<ApiResponse<ShiftResponse>?> OpenShiftAsync(OpenShiftRequest request, CancellationToken ct = default)
      => PostAsync<ApiResponse<ShiftResponse>>(ApiRoutes.Shifts.Open, request, ct);


  /// Đóng/chốt ca làm việc và kiểm kê tiền mặt thực tế
  /// </summary>
  public Task<ApiResponse<ShiftSummaryResponse>?> CloseShiftAsync(Guid shiftId, CloseShiftRequest request, CancellationToken ct = default)
      => PostAsync<ApiResponse<ShiftSummaryResponse>>(ApiRoutes.Shifts.Close(shiftId), request, ct);


  /// Lấy chi tiết ca làm việc theo ID
  /// </summary>
  public Task<ApiResponse<ShiftResponse>?> GetShiftByIdAsync(Guid shiftId, CancellationToken ct = default)
      => GetAsync<ApiResponse<ShiftResponse>>(ApiRoutes.Shifts.GetById(shiftId), ct);

  /// <summary>
  /// Lấy danh sách ca làm việc theo cửa hàng và khoảng thời gian
  /// </summary>
  public Task<ApiResponse<List<ShiftResponse>>?> GetShiftsAsync(
      Guid? storeId = null,
      DateTimeOffset? from = null,
      DateTimeOffset? to = null,
      int limit = 200,
      CancellationToken ct = default)
  {
    var queryParams = new List<string> { $"limit={limit}" };
    if (storeId.HasValue) queryParams.Add($"storeId={storeId.Value}");
    if (from.HasValue) queryParams.Add($"from={Uri.EscapeDataString(from.Value.ToString("O"))}");
    if (to.HasValue) queryParams.Add($"to={Uri.EscapeDataString(to.Value.ToString("O"))}");

    return GetAsync<ApiResponse<List<ShiftResponse>>>($"{ApiRoutes.Shifts.Base}?{string.Join("&", queryParams)}", ct);
  }
}
