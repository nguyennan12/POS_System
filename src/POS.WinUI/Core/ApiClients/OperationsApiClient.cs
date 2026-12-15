using System.Net.Http;
using System.Net.Http.Json;
using POS.Contracts.V1.Auth;
using POS.Contracts.V1.Common;
using POS.Contracts.V1.Employees;
using POS.Contracts.V1.Inventory;
using POS.Contracts.V1.Products;
using POS.Contracts.V1.Promotions;
using POS.Contracts.V1.Rbac;
using POS.Contracts.V1.Stores;
using POS.WinUI.Core.Services;

namespace POS.WinUI.Core.ApiClients;

/// <summary>Typed access to management APIs, using the same authenticated client as the POS.</summary>
public sealed class OperationsApiClient(HttpClient http, SessionService session) : BaseApiClient(http, session)
{
    private static T Data<T>(ApiResponse<T>? response) => response is { Success: true, Data: not null }
        ? response.Data : throw new InvalidOperationException(response?.Error?.Message ?? "Máy chủ không trả về dữ liệu hợp lệ.");
    public async Task<PagedResponse<SupplierResponse>> SuppliersAsync(string search, bool? active, int page, CancellationToken ct) =>
        Data(await GetAsync<ApiResponse<PagedResponse<SupplierResponse>>>($"api/v1/suppliers?search={Uri.EscapeDataString(search.Trim())}&pageNumber={page}&pageSize=20" + (active.HasValue ? $"&isActive={active.Value.ToString().ToLowerInvariant()}" : ""), ct));
    public async Task<SupplierResponse> SupplierAsync(Guid id, CancellationToken ct) => Data(await GetAsync<ApiResponse<SupplierResponse>>($"api/v1/suppliers/{id}", ct));
    public async Task<SupplierResponse> CreateSupplierAsync(CreateSupplierRequest request, CancellationToken ct) => Data(await PostAsync<ApiResponse<SupplierResponse>>("api/v1/suppliers", request, ct));
    public async Task<SupplierResponse> UpdateSupplierAsync(Guid id, UpdateSupplierRequest request, CancellationToken ct) => Data(await PutAsync<ApiResponse<SupplierResponse>>($"api/v1/suppliers/{id}", request, ct));
    public Task DeleteSupplierAsync(Guid id, CancellationToken ct) => DeleteHttpAsync($"api/v1/suppliers/{id}", ct);
    public async Task<IReadOnlyList<SupplierPaymentResponse>> SupplierPaymentsAsync(Guid id, CancellationToken ct) => Data(await GetAsync<ApiResponse<IReadOnlyList<SupplierPaymentResponse>>>($"api/v1/suppliers/{id}/payments", ct));
    public async Task<SupplierPaymentResponse> PaySupplierAsync(Guid id, CreateSupplierPaymentRequest request, CancellationToken ct) => Data(await PostAsync<ApiResponse<SupplierPaymentResponse>>($"api/v1/suppliers/{id}/payments", request, ct));
    public async Task<IReadOnlyList<RoleResponse>> RolesAsync(Guid? store, CancellationToken ct) => Data(await GetAsync<ApiResponse<IReadOnlyList<RoleResponse>>>("api/v1/roles" + (store.HasValue ? $"?storeId={store}" : ""), ct));
    public async Task<RoleDetailResponse> RoleAsync(Guid id, CancellationToken ct) => Data(await GetAsync<ApiResponse<RoleDetailResponse>>($"api/v1/roles/{id}", ct));
    public async Task<IReadOnlyList<ResourceResponse>> ResourcesAsync(CancellationToken ct) => Data(await GetAsync<ApiResponse<IReadOnlyList<ResourceResponse>>>("api/v1/resources", ct));
    public async Task<IReadOnlyList<PermissionResponse>> PermissionsAsync(CancellationToken ct) => Data(await GetAsync<ApiResponse<IReadOnlyList<PermissionResponse>>>("api/v1/permissions", ct));
    public async Task<RoleResponse> CreateRoleAsync(CreateRoleRequest request, CancellationToken ct) => Data(await PostAsync<ApiResponse<RoleResponse>>("api/v1/roles", request, ct));
    public async Task<RoleResponse> UpdateRoleAsync(Guid id, UpdateRoleRequest request, CancellationToken ct) => Data(await PutAsync<ApiResponse<RoleResponse>>($"api/v1/roles/{id}", request, ct));
    public async Task<RoleDetailResponse> SavePermissionsAsync(Guid id, IReadOnlyList<Guid> ids, CancellationToken ct) => Data(await PutAsync<ApiResponse<RoleDetailResponse>>($"api/v1/roles/{id}/permissions", new UpdateRolePermissionsRequest(ids), ct));
    public async Task<PagedResponse<LoginHistoryResponse>> LoginHistoryAsync(Guid id, int page, CancellationToken ct) => Data(await GetAsync<ApiResponse<PagedResponse<LoginHistoryResponse>>>($"api/v1/employees/{id}/login-history?pageNumber={page}&pageSize=20", ct));
    public async Task<StoreDetailResponse> SetStoreStatusAsync(Guid id, bool active, CancellationToken ct) => Data(await PutAsync<ApiResponse<StoreDetailResponse>>($"api/v1/stores/{id}/status", new UpdateStoreStatusRequest(active), ct));
    public async Task<StoreDetailResponse> AssignAdminAsync(Guid id, Guid employee, CancellationToken ct) => Data(await PostAsync<ApiResponse<StoreDetailResponse>>($"api/v1/stores/{id}/assign-admin", new StoreAdminAssignmentRequest(employee), ct));
    public async Task<IReadOnlyList<PriceListResponse>> GetPriceListsAsync(Guid sku, CancellationToken ct) => Data(await GetAsync<ApiResponse<IReadOnlyList<PriceListResponse>>>($"api/v1/skus/{sku}/price-lists", ct));
    public async Task<PriceListResponse> CreatePriceAsync(Guid sku, CreatePriceListRequest request, CancellationToken ct) => Data(await PostAsync<ApiResponse<PriceListResponse>>($"api/v1/skus/{sku}/price-lists", request, ct));
    public async Task<UnitConversionResponse> CreateUnitAsync(Guid sku, CreateUnitConversionRequest request, CancellationToken ct) => Data(await PostAsync<ApiResponse<UnitConversionResponse>>($"api/v1/skus/{sku}/unit-conversions", request, ct));
    public async Task<UnitConversionResponse> UpdateUnitAsync(Guid sku, Guid id, UpdateUnitConversionRequest request, CancellationToken ct) => Data(await PutAsync<ApiResponse<UnitConversionResponse>>($"api/v1/skus/{sku}/unit-conversions/{id}", request, ct));
    public async Task<VoucherResponse> UpdateVoucherAsync(Guid id, UpdateVoucherRequest request, CancellationToken ct) => Data(await PutAsync<ApiResponse<VoucherResponse>>($"api/v1/vouchers/{id}", request, ct));
    public async Task DeleteVoucherAsync(Guid id, CancellationToken ct) { var response = await DeleteAsync<ApiResponse<bool>>($"api/v1/vouchers/{id}", ct); if (response?.Success != true) throw new InvalidOperationException(response?.Error?.Message ?? "Không thể xóa voucher."); }
    public async Task<CurrentUserResponse> MeAsync(CancellationToken ct) => Data(await GetAsync<ApiResponse<CurrentUserResponse>>("api/v1/auth/me", ct));
    public async Task ChangePasswordAsync(ChangePasswordRequest request, CancellationToken ct) { AttachToken(); using var response = await _http.PostAsJsonAsync("api/v1/auth/change-password", request, ct); await HandleFailureResponseAsync(response, ct); }
    public async Task ChangePinAsync(ChangePinRequest request, CancellationToken ct) { AttachToken(); using var response = await _http.PostAsJsonAsync("api/v1/auth/change-pin", request, ct); await HandleFailureResponseAsync(response, ct); }
}
