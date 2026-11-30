using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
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
    public async Task RateLimitShowsAssistantCooldownAndDoesNotSendAgainBeforeRetryAfter()
    {
        using var handler = new RateLimitedApi();
        using var client = new HttpClient(handler) { BaseAddress = new Uri("https://localhost") };
        var session = new SessionService();
        using var viewModel = new AiAssistantViewModel(new AiAssistantApiClient(client, session), session, new AiChatHistoryStore());
        viewModel.MessageDraft = "Coca còn bao nhiêu lon?";

        await viewModel.SendMessageCommand.ExecuteAsync(null);
        var error = Assert.Single(viewModel.Messages, message => message.IsError);
        Assert.Contains("Trợ lý AI đang bị giới hạn", error.Content);
        Assert.Contains("giây", error.Content);
        Assert.DoesNotContain("kết nối", error.Content);
        Assert.False(viewModel.IsSending);

        await viewModel.RetryMessageCommand.ExecuteAsync(error);
        viewModel.MessageDraft = "Doanh thu hôm nay?";
        await viewModel.SendMessageCommand.ExecuteAsync(null);
        Assert.Equal(1, handler.Count);
        Assert.Contains("Trợ lý AI đang bị giới hạn", viewModel.StatusMessage);
        Assert.Equal("Doanh thu hôm nay?", viewModel.MessageDraft);
    }

    [Fact]
    public async Task ChatSendsRetriesAndClearsConversation()
    {
        using var handler = new ApiStub();
        using var client = new HttpClient(handler) { BaseAddress = new Uri("https://localhost") };
        var session = new SessionService();
        session.SetSession("test-token", "test-refresh", Guid.NewGuid().ToString(), "Manager", "StoreManager", Guid.NewGuid().ToString());
        using var directory = new TestDirectory();
        using var viewModel = new AiAssistantViewModel(new AiAssistantApiClient(client, session), session, directory.Open());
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

    [Fact]
    public async Task ReopeningRestoresAllMessagesAndTheRollingSummaryOnlyForTheSameAccountAndBranch()
    {
        using var directory = new TestDirectory();
        using var wire = new HistoryApi();
        using var client = new HttpClient(wire) { BaseAddress = new Uri("https://localhost") };
        var user = Guid.NewGuid();
        var branch = Guid.NewGuid();
        var secondBranch = Guid.NewGuid();
        var session = new SessionService();
        LogIn(session, user, branch);
        using (var original = Open(session))
        {
            for (var index = 1; index <= 22; index++)
                await Send(original, $"Câu hỏi {index}");

            original.ToggleChatCommand.Execute(null);
            original.CloseChatCommand.Execute(null);
            original.ToggleChatCommand.Execute(null);
            Assert.Equal(44, original.Messages.Count(message => message.ExchangeId.HasValue));
        }

        var restarted = new SessionService();
        LogIn(restarted, user, branch);
        using var reopened = Open(restarted);
        Assert.Equal("Câu hỏi 1", reopened.Messages[1].Content);
        Assert.Equal("Phản hồi Câu hỏi 22", reopened.Messages[^1].Content);
        Assert.Equal(44, reopened.Messages.Count(message => message.ExchangeId.HasValue));
        await Send(reopened, "Câu hỏi tiếp theo");
        Assert.NotNull(wire.Requests[^1].Summary);
        Assert.Equal(10, wire.Requests[^1].History!.Count);
        Assert.DoesNotContain(wire.Requests[^1].History!, turn => turn!.Content == "Câu hỏi 1");

        restarted.SetStore(secondBranch.ToString());
        Assert.Single(reopened.Messages);
        await Send(reopened, "Chi nhánh khác");
        Assert.Empty(wire.Requests[^1].History!);
        Assert.Null(wire.Requests[^1].Summary);
        Assert.Equal(secondBranch.ToString(), wire.Stores[^1]);

        LogIn(restarted, Guid.NewGuid(), branch);
        Assert.Single(reopened.Messages);
        await Send(reopened, "Nhân viên khác");
        Assert.Empty(wire.Requests[^1].History!);
        Assert.Equal(branch.ToString(), wire.Stores[^1]);

        LogIn(restarted, user, branch);
        Assert.Equal("Phản hồi Câu hỏi tiếp theo", reopened.Messages[^1].Content);
        reopened.ClearConversationCommand.Execute(null);
        await Send(reopened, "Hội thoại mới");
        Assert.Empty(wire.Requests[^1].History!);
        Assert.Null(wire.Requests[^1].Summary);
        using var afterClear = Open(restarted);
        Assert.Equal(new[] { "Hội thoại mới", "Phản hồi Hội thoại mới" },
            afterClear.Messages.Where(message => message.ExchangeId.HasValue).Select(message => message.Content));

        AiAssistantViewModel Open(SessionService activeSession) =>
            new(new AiAssistantApiClient(client, activeSession), activeSession, directory.Open());
    }

    [Fact]
    public async Task RestoredPendingExchangeRetriesWithoutDuplicatingThePrompt()
    {
        using var directory = new TestDirectory();
        using var wire = new ApiStub();
        using var client = new HttpClient(wire) { BaseAddress = new Uri("https://localhost") };
        var session = new SessionService();
        LogIn(session, Guid.NewGuid(), Guid.NewGuid());
        var api = new AiAssistantApiClient(client, session);
        using (var first = new AiAssistantViewModel(api, session, directory.Open()))
            await Send(first, "Đơn này được giảm gì?");

        using var restored = new AiAssistantViewModel(api, session, directory.Open());
        var pending = Assert.Single(restored.Messages, message => message.IsError);
        await restored.RetryMessageCommand.ExecuteAsync(pending);
        Assert.Single(restored.Messages, message => message.IsUser);
        Assert.Equal("Giảm 10 đồng.", restored.Messages[^1].Content);
        Assert.Equal(2, wire.Count);
        using var reopened = new AiAssistantViewModel(api, session, directory.Open());
        Assert.Single(reopened.Messages, message => message.IsUser);
        Assert.DoesNotContain(reopened.Messages, message => message.IsError);
    }

    [Fact]
    public async Task LateReplyFromPreviousBranchDoesNotAppearInTheNewBranch()
    {
        using var directory = new TestDirectory();
        using var wire = new LateReplyApi();
        using var client = new HttpClient(wire) { BaseAddress = new Uri("https://localhost") };
        var session = new SessionService();
        var branch = Guid.NewGuid();
        LogIn(session, Guid.NewGuid(), branch);
        using var model = new AiAssistantViewModel(new AiAssistantApiClient(client, session), session, directory.Open());
        var inFlight = Send(model, "Câu hỏi ở chi nhánh cũ");
        Assert.True(model.IsSending);

        session.SetStore(Guid.NewGuid().ToString());
        wire.Reply.SetResult(Ok(new AskAiResponse("Phản hồi từ chi nhánh cũ", DateTimeOffset.UtcNow)));
        await inFlight;
        Assert.Single(model.Messages);
        Assert.False(model.IsSending);

        session.SetStore(branch.ToString());
        Assert.Single(model.Messages, message => message.IsUser && message.Content == "Câu hỏi ở chi nhánh cũ");
        Assert.DoesNotContain(model.Messages, message => message.Content == "Phản hồi từ chi nhánh cũ");
    }

    private static void LogIn(SessionService session, Guid user, Guid branch) =>
        session.SetSession("token", "refresh", user.ToString(), "Manager", "StoreManager", branch.ToString());

    private static Task Send(AiAssistantViewModel model, string message)
    {
        model.MessageDraft = message;
        return model.SendMessageCommand.ExecuteAsync(null);
    }

    private static HttpResponseMessage Ok(AskAiResponse reply) =>
        new(HttpStatusCode.OK) { Content = JsonContent.Create(ApiResponse<AskAiResponse>.Ok(reply)) };

    private sealed class HistoryApi : HttpMessageHandler
    {
        public List<AskAiRequest> Requests { get; } = [];
        public List<string> Stores { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal("/api/v1/ai/ask", request.RequestUri!.AbsolutePath);
            var body = (await request.Content!.ReadFromJsonAsync<AskAiRequest>(cancellationToken))!;
            Requests.Add(body);
            Stores.Add(Assert.Single(request.Headers.GetValues("X-Store-Id")));
            var evicted = Math.Max(0, body.History!.Count - 8);
            return Ok(new AskAiResponse("Phản hồi " + body.Message, DateTimeOffset.UtcNow,
                evicted == 0 ? body.Summary : $"Tóm tắt sau {Requests.Count} lượt", evicted));
        }
    }

    private sealed class LateReplyApi : HttpMessageHandler
    {
        internal TaskCompletionSource<HttpResponseMessage> Reply { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Reply.Task;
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

    private sealed class TestDirectory : IDisposable
    {
        private readonly System.IO.DirectoryInfo _directory = System.IO.Directory.CreateTempSubdirectory("pos-ai-chat-");

        internal AiChatHistoryStore Open() => new(_directory.FullName);

        public void Dispose() => _directory.Delete(recursive: true);
    }

    private sealed class RateLimitedApi : HttpMessageHandler
    {
        public int Count { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Count++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.TooManyRequests)
            {
                Headers = { RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(60)) }
            });
        }
    }
}
