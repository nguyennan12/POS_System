using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using POS.Contracts.V1.Chatbot;
using POS.Contracts.V1.Common;
using POS.WinUI.Core.Constants;
using POS.WinUI.Core.Services;

namespace POS.WinUI.Core.ApiClients;

public sealed class AiAssistantApiClient(HttpClient http, SessionService session)
    : BaseApiClient(http, session)
{
    public async Task<AskAiResponse> AskAsync(
        AskAiRequest request,
        CancellationToken cancellationToken = default)
    {
        AttachToken();
        using var response = await _http.PostAsJsonAsync(ApiRoutes.AiAssistant.Ask, request, cancellationToken);
        if (response.StatusCode == HttpStatusCode.TooManyRequests)
        {
            var header = response.Headers.RetryAfter;
            var retryAt = header?.Date;
            if (header?.Delta is { } delay)
                retryAt = DateTimeOffset.UtcNow.Add(delay);
            throw new AiRateLimitException(retryAt);
        }

        await HandleFailureResponseAsync(response, cancellationToken);
        var envelope = await response.Content.ReadFromJsonAsync<ApiResponse<AskAiResponse>>(_jsonOptions, cancellationToken);
        return envelope?.Data
            ?? throw new InvalidOperationException("Không nhận được câu trả lời từ trợ lý AI.");
    }
}

internal sealed class AiRateLimitException(DateTimeOffset? retryAt) : Exception
{
    public DateTimeOffset? RetryAt { get; } = retryAt;
}
