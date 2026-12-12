using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using POS.Application.Abstractions.AI;
using POS.Application.UseCases.AI.Queries.AskAi;
using POS.Application.UseCases.AI.Retrieval;
using POS.Application.UseCases.AI.Tools.Common;
using POS.Infrastructure.AI.Groq;
using Xunit.Abstractions;
using static POS.Application.UseCases.AI.Tools.Common.AiToolNames;

namespace POS.Infrastructure.Tests.AI;

public sealed class AiRetrievalReplayTests(ITestOutputHelper output)
{
    private static readonly Scenario[] Scenarios =
    [
        new("Mã vạch 8931234567890 là hàng gì?", [SearchProducts], [[SearchProducts]]),
        new("Sản phẩm Ông Thọ thuộc danh mục nào?", [GetProductDetail, SearchProducts], [[SearchProducts], [GetProductDetail]]),
        new("Coca còn bao nhiêu lon?", [GetInventory, SearchProducts], [[SearchProducts]]),
        new("Có món nào dưới ngưỡng cần nhập không?", [GetStockAlerts], [[GetStockAlerts]]),
        new("Những đơn đã trả tiền từ sáng tới giờ?", [ListOrders], [[ListOrders]]),
        new("Đơn vừa rồi gồm mặt hàng gì?", [GetOrderDetail, ListOrders], [[ListOrders], [GetOrderDetail]]),
        new("Tuần rồi có những hóa đơn trả bằng thẻ nào?", [SearchInvoices], [[SearchInvoices]]),
        new("Bill HD007 có những món gì?", [GetInvoiceDetail, SearchInvoices], [[SearchInvoices], [GetInvoiceDetail]]),
        new("Hôm qua tiền bán được là bao nhiêu?", [GetRevenueReport], [[GetRevenueReport]]),
        new("Mặt hàng nào bán nhiều nhất tháng trước?", [GetTopSellingProducts], [[GetTopSellingProducts]]),
        new("Tra khách theo số 0900000000 giúp em", [SearchCustomers], [[SearchCustomers]]),
        new("Cho xem hồ sơ của chị Mai", [GetCustomerDetail, SearchCustomers], [[SearchCustomers], [GetCustomerDetail]]),
        new("Chi Mai gio may diem roi?", [GetCustomerLoyalty, SearchCustomers], [[SearchCustomers], [GetCustomerLoyalty]]),
        new("Ca của tôi đang trực bắt đầu lúc nào?", [GetCurrentShift], [[GetCurrentShift]]),
        new("Coupon GIAM10 xài được cho đơn vừa lập không?", [ValidateVoucher, ListOrders], [[ListOrders], [ValidateVoucher]]),
        new("Xem tình hình kinh doanh của tiệm tuần qua", [GetDashboardSummary], [[GetDashboardSummary]]),
        new("Có hàng ế nằm cả tháng không?", [GetSlowMovingProducts], [[GetSlowMovingProducts]]),
        new("Cho xem các lần vào ra kho của Coca", [GetStockHistory, SearchProducts], [[SearchProducts], [GetStockHistory]]),
        new("Tuần tới lô sữa nào cận date?", [GetExpiringBatches], [[GetExpiringBatches]]),
        new("Tiệm đang có chương trình nào cho khách?", [ListActivePromotions], [[ListActivePromotions]]),
        new("Cà phê sữa còn ưu đãi không?", [GetProductPromotions, SearchProducts], [[SearchProducts], [GetProductPromotions]]),
        new("Thử xem đơn mới mua 2 tặng 1 được không?", [PreviewOrderPromotions, ListOrders], [[ListOrders], [PreviewOrderPromotions]]),
        new("Doanh thu hôm nay bao nhiêu và có khuyến mãi gì?", [GetRevenueReport, ListActivePromotions], [[GetRevenueReport, ListActivePromotions]]),
        new("Chào bạn!", [], [], Reply: "Xin chào!"),
        new("Tôi cần làm gì để bắt đầu ca?", [], [], Reply: "Nhập tiền đầu ca không âm.", Guide: true),
        new("loại lon thì sao?", [GetInventory, SearchProducts], [[SearchProducts]], History:
        [
            AiConversationTurn.User("Hôm qua doanh số thế nào?"),
            AiConversationTurn.Assistant("Đã xem báo cáo."),
            AiConversationTurn.User("Coca còn mấy sản phẩm?"),
            AiConversationTurn.Assistant("Bạn hỏi loại lon hay chai?")
        ]),
        new("Nước ngọt Coca còn bao nhiêu?", [GetInventory, SearchProducts], [[SearchProducts]],
            Reply: "Bạn hỏi Coca lon hay Coca chai?"),
        new("Đơn này dùng mã giảm giá được không?", [ValidateVoucher, ListOrders], [],
            Reply: "Bạn cho tôi mã voucher và mã đơn nhé."),
        new("Mở ca như thế nào và doanh số hôm nay ra sao?", [GetRevenueReport], [[GetRevenueReport]], Guide: true)
    ];

    [Fact]
    public async Task CompareFullCatalogAndRetrievedSchemasOnTheSameVietnameseReplay()
    {
        var registry = new AiToolRegistry();
        var retriever = new AiToolRetriever(registry, new AiGuideRetriever());
        var baseline = new Totals();
        var retrieval = new Totals();
        foreach (var scenario in Scenarios)
        {
            foreach (var fullCatalog in new[] { true, false })
            {
                using var wire = new Replay(scenario);
                using var http = new HttpClient(wire) { BaseAddress = new Uri("https://groq.test/") };
                var groq = new GroqClient(http, Options.Create(new GroqOptions
                {
                    Enabled = true, ApiKey = "test-key", Model = "test-model"
                }), NullLogger<GroqClient>.Instance);
                IAiModelClient model = fullCatalog ? new FullCatalogControl(groq, registry) : groq;
                var executor = new FixtureExecutor(scenario);
                var handler = new AskAiQueryHandler(model, retriever, executor,
                    NullLogger<AskAiQueryHandler>.Instance);
                var result = await handler.Handle(new AskAiQuery(scenario.Question, scenario.History ?? []), CancellationToken.None);
                var initialRequired = scenario.Required.Where(name =>
                    !scenario.Required.Contains(SearchProducts) || name is not (GetInventory or GetProductDetail)).ToArray();
                var covered = initialRequired.All(wire.Offered[0].Contains);
                var correct = result.IsSuccess && result.Value!.Reply == scenario.Expected &&
                    executor.Executed.SequenceEqual(scenario.Steps.SelectMany(step => step));
                Assert.True(covered, $"{scenario.Question}: offered {string.Join(", ", wire.Offered[0])}");
                Assert.True(correct, scenario.Question);
                Assert.Equal(scenario.Steps.Length + 1, wire.Offered.Count);
                if (!fullCatalog)
                    Assert.True(initialRequired.Order().SequenceEqual(wire.Offered[0].Order()),
                        $"{scenario.Question}: expected {string.Join(", ", scenario.Required)}, offered {string.Join(", ", wire.Offered[0])}");
                var totals = fullCatalog ? baseline : retrieval;
                totals.Add(wire, covered, correct);
            }
        }

        output.WriteLine($"Cases={Scenarios.Length}; full catalog: {baseline}");
        output.WriteLine($"Cases={Scenarios.Length}; retrieval:    {retrieval}");
        Assert.Equal(baseline.Calls, retrieval.Calls);
        Assert.True(retrieval.Bytes < baseline.Bytes);
        Assert.True(retrieval.SchemaBytes < baseline.SchemaBytes);
    }

    [Theory]
    [InlineData("Tổng lượng mưa hôm nay bao nhiêu?", "Bạn muốn tra cứu gì trong POS?")]
    [InlineData("Hướng dẫn in tem điện tử", "Tài liệu POS hiện chưa có đủ hướng dẫn")]
    public async Task MissingToolOrGuideReturnsClarificationWithoutCallingTheProvider(string question, string expected)
    {
        var handler = new AskAiQueryHandler(new UnexpectedModel(), new AiToolRetriever(new AiToolRegistry(), new AiGuideRetriever()),
            new FixtureExecutor(new Scenario(question, [], [])), NullLogger<AskAiQueryHandler>.Instance);
        var result = await handler.Handle(new AskAiQuery(question, []), CancellationToken.None);
        Assert.StartsWith(expected, result.Value!.Reply);
    }

    [Fact]
    public async Task LeadFollowUpReachesGroqWithTheCustomerAndOriginalOrderGoal()
    {
        const string question = "Cho xem đơn của khách Trần Hoàng Nam có những mặt hàng gì và đã thanh toán bằng phương thức nào?";
        const string clarification = "Bạn có số điện thoại của khách không?";
        const string followUp = "kh có, tra theo tên đi";
        using var wire = new Replay(new Scenario(followUp, [SearchCustomers], [[SearchCustomers]]));
        using var http = new HttpClient(wire) { BaseAddress = new Uri("https://groq.test/") };
        var model = new GroqClient(http, Options.Create(new GroqOptions
        {
            Enabled = true, ApiKey = "test-key", Model = "test-model"
        }), NullLogger<GroqClient>.Instance);
        var handler = new AskAiQueryHandler(model, new AiToolRetriever(new AiToolRegistry(), new AiGuideRetriever()),
            new FixtureExecutor(new Scenario(followUp, [SearchCustomers], [[SearchCustomers]])),
            NullLogger<AskAiQueryHandler>.Instance);

        await handler.Handle(new AskAiQuery(followUp,
            [AiConversationTurn.User(question), AiConversationTurn.Assistant(clarification)]), CancellationToken.None);

        Assert.NotEmpty(wire.Offered);
        Assert.Contains(SearchCustomers, wire.Offered[0]);
    }

    private sealed record Scenario(string Question, string[] Required, string[][] Steps,
        string? Reply = null, bool Guide = false, AiConversationTurn[]? History = null)
    {
        public string Expected => Reply ?? "Đã tra cứu dữ liệu mẫu.";
    }

    // Isolates the old 22-schema policy while holding messages and the mocked model's decisions constant.
    private sealed class FullCatalogControl(GroqClient groq, IAiToolRegistry registry) : IAiModelClient
    {
        public Task<AiGenerationResponse> GenerateAsync(AiGenerationRequest request, CancellationToken cancellationToken) =>
            groq.GenerateAsync(request with { Tools = registry.GetAvailableTools() }, cancellationToken);
    }

    private sealed class UnexpectedModel : IAiModelClient
    {
        public Task<AiGenerationResponse> GenerateAsync(AiGenerationRequest request, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("The model should not be called.");
    }

    private sealed class FixtureExecutor(Scenario scenario) : IAiToolExecutor
    {
        public List<string> Executed { get; } = [];

        public Task<AiToolResult> ExecuteAsync(AiToolCall call, CancellationToken cancellationToken)
        {
            Executed.Add(call.Name);
            var data = AiToolExecutionResult.Ok(new { fixture = call.Name, answer = scenario.Expected }, 1);
            return Task.FromResult(new AiToolResult(call.Id, call.Name, data, IsError: false));
        }

        public Task<AiToolResult> RejectAsync(AiToolCall call, CancellationToken cancellationToken) =>
            throw new InvalidOperationException($"The replay tool {call.Name} was not offered.");
    }

    private sealed class Replay(Scenario scenario) : HttpMessageHandler
    {
        public List<string[]> Offered { get; } = [];
        public long Bytes { get; private set; }
        public long SchemaBytes { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = await request.Content!.ReadAsByteArrayAsync(cancellationToken);
            Bytes += body.Length;
            using var json = JsonDocument.Parse(body);
            var root = json.RootElement;
            string[] names = [];
            if (root.TryGetProperty("tools", out var tools))
            {
                SchemaBytes += System.Text.Encoding.UTF8.GetByteCount(tools.GetRawText());
                names = tools.EnumerateArray().Select(tool => tool.GetProperty("function").GetProperty("name").GetString()!).ToArray();
                Assert.Equal("auto", root.GetProperty("tool_choice").GetString());
            }
            else
            {
                Assert.False(root.TryGetProperty("tool_choice", out _));
            }

            var step = Offered.Count;
            Offered.Add(names);
            var messages = root.GetProperty("messages");
            if (scenario.Guide)
                Assert.Contains("Tiền đầu ca không được âm.", messages[0].GetProperty("content").GetString());
            else
                Assert.DoesNotContain("Trích đoạn hướng dẫn POS:", messages[0].GetProperty("content").GetString());
            if (scenario.History is not null)
            {
                Assert.Equal(scenario.History.Select(turn => turn.Content),
                    messages.EnumerateArray().Skip(1).Take(scenario.History.Length)
                        .Select(turn => turn.GetProperty("content").GetString()));
            }

            if (step > 0)
            {
                var priorTools = scenario.Steps[step - 1];
                for (var i = 0; i < priorTools.Length; i++)
                {
                    var toolMessage = messages[messages.GetArrayLength() - priorTools.Length + i];
                    Assert.Equal("tool", toolMessage.GetProperty("role").GetString());
                    Assert.Equal($"{step - 1}-{i}", toolMessage.GetProperty("tool_call_id").GetString());
                    using var result = JsonDocument.Parse(toolMessage.GetProperty("content").GetString()!);
                    Assert.Equal(priorTools[i], result.RootElement.GetProperty("data").GetProperty("fixture").GetString());
                }
            }

            var calls = step < scenario.Steps.Length
                ? scenario.Steps[step].Select((name, index) => new
                {
                    id = $"{step}-{index}", type = "function", function = new { name, arguments = "{}" }
                }).ToArray()
                : null;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new
                {
                    choices = new[]
                    {
                        new { finish_reason = calls is null ? "stop" : "tool_calls",
                            message = new { content = calls is null ? scenario.Expected : null, tool_calls = calls } }
                    }
                })
            };
        }
    }

    private sealed class Totals
    {
        private int Schemas { get; set; }
        private int Covered { get; set; }
        private int Correct { get; set; }
        public int Calls { get; private set; }
        public long Bytes { get; private set; }
        public long SchemaBytes { get; private set; }

        public void Add(Replay replay, bool covered, bool correct)
        {
            Calls += replay.Offered.Count;
            Schemas += replay.Offered.Sum(names => names.Length);
            Bytes += replay.Bytes;
            SchemaBytes += replay.SchemaBytes;
            Covered += covered ? 1 : 0;
            Correct += correct ? 1 : 0;
        }

        public override string ToString() =>
            $"calls={Calls}, schemas={Schemas}, bodyBytes={Bytes}, schemaArrayBytes={SchemaBytes}, coverage={Covered}, correct={Correct}";
    }
}
