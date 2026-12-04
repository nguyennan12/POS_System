using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using POS.Contracts.V1.AI;
using POS.Contracts.V1.Common;
using POS.Contracts.V1.Orders;
using POS.WinUI.Core.Services;
namespace POS.WinUI.Core.ApiClients;

public sealed class AiOrderProposalConflictException(ApiError error) : Exception(error.Message)
{ public ApiError Error { get; } = error; }
public sealed class AiOrderProposalApiClient(HttpClient http, SessionService session) : BaseApiClient(http, session)
{
    private const string Root = "api/v1/ai/order-proposals";
    public Task<AiOrderCandidate[]> SearchAsync(Guid id, string search, CancellationToken ct = default) =>
        SendAsync<AiOrderCandidate[]>(HttpMethod.Get, $"{Root}/{id}/candidates?search={Uri.EscapeDataString(search)}", null, ct);
    public Task<AiOrderProposalResponse> GetProposalAsync(Guid id, CancellationToken ct = default) => SendAsync<AiOrderProposalResponse>(HttpMethod.Get, $"{Root}/{id}", null, ct);
    public Task<AiOrderProposalResponse> SelectAsync(Guid id, Guid item, Guid sku, int revision, CancellationToken ct = default) =>
        SendAsync<AiOrderProposalResponse>(HttpMethod.Put, $"{Root}/{id}/items/{item}/selection", new SelectAiOrderItemRequest(sku, revision), ct);
    public Task<AiOrderProposalResponse> RejectAsync(Guid id, int revision, CancellationToken ct = default) =>
        SendAsync<AiOrderProposalResponse>(HttpMethod.Post, $"{Root}/{id}/reject", new AiOrderRevisionRequest(revision), ct);
    public Task<OrderDetailResponse> ConfirmAsync(Guid id, int revision, CancellationToken ct = default) =>
        SendAsync<OrderDetailResponse>(HttpMethod.Post, $"{Root}/{id}/confirm", new AiOrderRevisionRequest(revision), ct);
    private async Task<T> SendAsync<T>(HttpMethod method, string url, object? body, CancellationToken ct) where T : class
    {
        AttachToken();
        using var request = new HttpRequestMessage(method, url);
        if (body is not null) request.Content = JsonContent.Create(body);
        using var response = await _http.SendAsync(request, ct);
        if (response.StatusCode == HttpStatusCode.Conflict)
        {
            var failure = await response.Content.ReadFromJsonAsync<ApiResponse<object>>(_jsonOptions, ct);
            throw new AiOrderProposalConflictException(failure?.Error ?? new ApiError { Message = "Đề xuất đã thay đổi. Tải lại rồi thử lại." });
        }
        await HandleFailureResponseAsync(response, ct);
        var value = await response.Content.ReadFromJsonAsync<ApiResponse<T>>(_jsonOptions, ct);
        return value?.Data ?? throw new InvalidOperationException("Không nhận được dữ liệu đề xuất.");
    }
}
