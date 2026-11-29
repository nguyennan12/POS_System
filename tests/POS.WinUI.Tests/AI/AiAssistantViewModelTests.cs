using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using POS.Contracts.V1.Chatbot;
using POS.Contracts.V1.Common;
using POS.WinUI.Core.ApiClients;
using POS.WinUI.Core.Services;
using POS.WinUI.ViewModels.AiAssistant;

namespace POS.WinUI.Tests.AI;

public sealed class AiAssistantViewModelTests
{
    [Fact]
    public async Task ChatSendsRetriesAndClearsConversation()
    {
        using var handler = new ApiStub();
        using var client = new HttpClient(handler) { BaseAddress = new Uri("https://localhost") };
        var session = new SessionService();
        session.SetSession("test-token", "test-refresh", Guid.NewGuid().ToString(), "Manager", "StoreManager", Guid.NewGuid().ToString());
        using var viewModel = new AiAssistantViewModel(new AiAssistantApiClient(client, session), session);
        Assert.Contains("voucher", Assert.Single(viewModel.Messages).Content);
        viewModel.MessageDraft = "Đơn này được giảm gì?";

        await viewModel.SendMessageCommand.ExecuteAsync(null);
        var error = Assert.Single(viewModel.Messages, message => message.IsError);
        Assert.False(viewModel.IsSending);
        await viewModel.RetryMessageCommand.ExecuteAsync(error);
        Assert.Equal("Giảm 10 đồng.", viewModel.Messages[^1].Content);
        Assert.Equal(2, handler.Count);
        Assert.DoesNotContain(viewModel.Messages, message => message.IsError);
        viewModel.ClearConversationCommand.Execute(null);
        Assert.Contains("đã được làm mới", Assert.Single(viewModel.Messages).Content);
    }

    private sealed class ApiStub : HttpMessageHandler
    {
        public int Count { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal("/api/v1/ai/ask", request.RequestUri!.AbsolutePath);
            var body = await request.Content!.ReadFromJsonAsync<AskAiRequest>(cancellationToken);
            Assert.Equal("Đơn này được giảm gì?", body!.Message);
            Assert.Empty(body.History!);
            Count++;
            return Count == 1 ? new HttpResponseMessage(HttpStatusCode.InternalServerError) : new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(ApiResponse<AskAiResponse>.Ok(new AskAiResponse("Giảm 10 đồng.", DateTimeOffset.UtcNow)))
            };
        }
    }
}
