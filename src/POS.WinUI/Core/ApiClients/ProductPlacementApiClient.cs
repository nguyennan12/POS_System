using System.Net.Http;
using POS.Contracts.V1.Common;
using POS.Contracts.V1.StoreLayouts;
using POS.WinUI.Core.Constants;
using POS.WinUI.Core.Services;

namespace POS.WinUI.Core.ApiClients;

public sealed class ProductPlacementApiClient(HttpClient http, SessionService session) : BaseApiClient(http, session)
{
    public Task<ApiResponse<ProductLocationsResponse>?> GetBySkuAsync(
        Guid skuId,
        Guid? storeId = null,
        Guid? layoutId = null,
        CancellationToken ct = default)
    {
        var queryParams = new List<string>();
        if (storeId.HasValue) queryParams.Add($"storeId={storeId.Value}");
        if (layoutId.HasValue) queryParams.Add($"layoutId={layoutId.Value}");
        var url = ApiRoutes.ProductPlacements.BySku(skuId);
        if (queryParams.Count > 0) url += "?" + string.Join("&", queryParams);
        return GetAsync<ApiResponse<ProductLocationsResponse>>(url, ct);
    }

    public Task<ApiResponse<ShelfContentsResponse>?> GetShelfContentsAsync(
        Guid shelfId,
        Guid? storeId = null,
        CancellationToken ct = default)
    {
        var url = ApiRoutes.ProductPlacements.ShelfContents(shelfId);
        if (storeId.HasValue) url += $"?storeId={storeId.Value}";
        return GetAsync<ApiResponse<ShelfContentsResponse>>(url, ct);
    }

    public Task<ApiResponse<LayoutPlacementsSummaryResponse>?> GetByLayoutAsync(
        Guid layoutId,
        Guid? storeId = null,
        CancellationToken ct = default)
    {
        var url = ApiRoutes.ProductPlacements.ByLayout(layoutId);
        if (storeId.HasValue) url += $"?storeId={storeId.Value}";
        return GetAsync<ApiResponse<LayoutPlacementsSummaryResponse>>(url, ct);
    }

    public Task<ApiResponse<PagedResponse<PlacementHistoryResponse>>?> GetHistoryAsync(
        Guid skuId,
        Guid? storeId = null,
        int pageNumber = 1,
        int pageSize = 20,
        CancellationToken ct = default)
    {
        var url = $"{ApiRoutes.ProductPlacements.History(skuId)}?pageNumber={pageNumber}&pageSize={pageSize}";
        if (storeId.HasValue) url += $"&storeId={storeId.Value}";
        return GetAsync<ApiResponse<PagedResponse<PlacementHistoryResponse>>>(url, ct);
    }

    public Task<ApiResponse<ProductPlacementResponse>?> AssignAsync(
        AssignProductPlacementRequest request,
        CancellationToken ct = default)
        => PostAsync<ApiResponse<ProductPlacementResponse>>(ApiRoutes.ProductPlacements.Base, request, ct);

    public Task<ApiResponse<ProductPlacementResponse>?> MoveAsync(
        Guid id,
        MoveProductPlacementRequest request,
        CancellationToken ct = default)
        => PostAsync<ApiResponse<ProductPlacementResponse>>(ApiRoutes.ProductPlacements.Move(id), request, ct);

    public Task<ApiResponse<ProductPlacementResponse>?> SetPrimaryAsync(
        Guid id,
        SetPrimaryPlacementRequest request,
        CancellationToken ct = default)
        => PutAsync<ApiResponse<ProductPlacementResponse>>(ApiRoutes.ProductPlacements.Primary(id), request, ct);

    public Task<ApiResponse<LayoutMutationResponse>?> RemoveAsync(
        Guid id,
        Guid layoutId,
        int expectedRevision,
        string? note = null,
        CancellationToken ct = default)
    {
        var url = $"{ApiRoutes.ProductPlacements.Delete(id)}?layoutId={layoutId}&expectedRevision={expectedRevision}";
        if (!string.IsNullOrWhiteSpace(note)) url += $"&note={Uri.EscapeDataString(note)}";
        return DeleteAsync<ApiResponse<LayoutMutationResponse>>(url, ct);
    }

    public Task<ApiResponse<BulkAssignProductPlacementsResponse>?> BulkAssignAsync(
        BulkAssignProductPlacementsRequest request,
        CancellationToken ct = default)
        => PostAsync<ApiResponse<BulkAssignProductPlacementsResponse>>(ApiRoutes.ProductPlacements.BulkAssign, request, ct);

    public async Task<ApiResponse<PlacementImportPreviewResponse>?> PreviewImportAsync(
        string filePath,
        Guid layoutId,
        CancellationToken ct = default)
    {
        AttachToken();
        using var form = new MultipartFormDataContent();
        await using var fileStream = System.IO.File.OpenRead(filePath);
        using var streamContent = new StreamContent(fileStream);

        var ext = System.IO.Path.GetExtension(filePath).ToLowerInvariant();
        var mimeType = ext switch
        {
            ".csv" => "text/csv",
            ".xls" => "application/vnd.ms-excel",
            _ => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"
        };

        streamContent.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(mimeType);
        form.Add(streamContent, "file", System.IO.Path.GetFileName(filePath));
        form.Add(new StringContent(layoutId.ToString()), "layoutId");

        var response = await _http.PostAsync(ApiRoutes.ProductPlacements.ImportPreview, form, ct);
        await HandleFailureResponseAsync(response, ct);
        return await System.Net.Http.Json.HttpContentJsonExtensions.ReadFromJsonAsync<ApiResponse<PlacementImportPreviewResponse>>(response.Content, _jsonOptions, ct);
    }

    public async Task<ApiResponse<PlacementImportResultResponse>?> ImportAsync(
        string filePath,
        Guid layoutId,
        int expectedRevision,
        CancellationToken ct = default)
    {
        AttachToken();
        using var form = new MultipartFormDataContent();
        await using var fileStream = System.IO.File.OpenRead(filePath);
        using var streamContent = new StreamContent(fileStream);

        var ext = System.IO.Path.GetExtension(filePath).ToLowerInvariant();
        var mimeType = ext switch
        {
            ".csv" => "text/csv",
            ".xls" => "application/vnd.ms-excel",
            _ => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"
        };

        streamContent.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(mimeType);
        form.Add(streamContent, "file", System.IO.Path.GetFileName(filePath));
        form.Add(new StringContent(layoutId.ToString()), "layoutId");
        form.Add(new StringContent(expectedRevision.ToString(System.Globalization.CultureInfo.InvariantCulture)), "expectedRevision");

        var response = await _http.PostAsync(ApiRoutes.ProductPlacements.Import, form, ct);
        await HandleFailureResponseAsync(response, ct);
        return await System.Net.Http.Json.HttpContentJsonExtensions.ReadFromJsonAsync<ApiResponse<PlacementImportResultResponse>>(response.Content, _jsonOptions, ct);
    }

    public async Task<byte[]> DownloadImportTemplateAsync(CancellationToken ct = default)
    {
        AttachToken();
        var response = await _http.GetAsync(ApiRoutes.ProductPlacements.ImportTemplate, ct);
        await HandleFailureResponseAsync(response, ct);
        return await response.Content.ReadAsByteArrayAsync(ct);
    }
}
