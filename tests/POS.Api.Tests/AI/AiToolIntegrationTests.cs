using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using POS.Api.Tests.Employees;
using POS.Application.Abstractions.AI;
using POS.Application.UseCases.AI.Tools.Common;
using POS.Contracts.V1.Chatbot;
using POS.Contracts.V1.Common;
using POS.Contracts.V1.Promotions;
using POS.Domain.Auditing;
using POS.Domain.Products;
using POS.Domain.Promotions;
using POS.Domain.Promotions.Enums;
using POS.Domain.Rbac;
using POS.Domain.Rbac.Enums;
using POS.Infrastructure.AI.Groq;

namespace POS.Api.Tests.AI;

public sealed class AiToolIntegrationTests
{
    [EmployeePostgresTheory]
    [InlineData("Coca 330")]
    [InlineData("SKU-A")]
    [InlineData("BAR-A")]
    public async Task AskUsesRealStoreDataAndAuditsToolsThroughTheGroqProtocol(string searchKeyword)
    {
        await using var fixture = new EmployeeApiFactory();
        await fixture.InitializeAsync();

        var promotionName = "Ưu đãi AI-10";
        var skuId = await SeedStoreDataAsync(fixture, searchKeyword);
        using var groq = new GroqStub(searchKeyword);
        await using var api = fixture.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IOptions<GroqOptions>>(new OptionsWrapper<GroqOptions>(new GroqOptions
            {
                Enabled = true, ApiKey = "test-key", Model = "test-model", BaseUrl = "https://groq.test/"
            }));
            services.AddHttpClient<IAiModelClient, GroqClient>().ConfigurePrimaryHttpMessageHandler(() => groq);
        }));
        using var client = api.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        await fixture.LoginAsync(client, "manager");
        using var created = await client.PostAsJsonAsync("/api/v1/promotions", new CreatePromotionRequest(promotionName, "CartFixed", 10m));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        using var greeting = await client.PostAsJsonAsync("/api/v1/ai/ask", new AskAiRequest("Xin chào"));
        Assert.Equal(HttpStatusCode.OK, greeting.StatusCode);
        Assert.Equal("Xin chào!", (await greeting.Content.ReadFromJsonAsync<ApiResponse<AskAiResponse>>())?.Data?.Reply);

        using var ask = await client.PostAsJsonAsync("/api/v1/ai/ask", new AskAiRequest("Tìm Coca và xem ưu đãi hôm nay"));
        Assert.Equal(HttpStatusCode.OK, ask.StatusCode);
        Assert.Equal("Đã tra cứu.", (await ask.Content.ReadFromJsonAsync<ApiResponse<AskAiResponse>>())?.Data?.Reply);
        Assert.Equal(3, groq.Requests.Count);

        var first = groq.Requests[1];
        Assert.Equal(22, first.GetProperty("tools").GetArrayLength());
        Assert.Equal("auto", first.GetProperty("tool_choice").GetString());
        var turns = groq.Requests[2].GetProperty("messages").EnumerateArray().ToArray();
        Assert.Equal(4, turns[2].GetProperty("tool_calls").GetArrayLength());
        Assert.Equal(7, turns.Length);
        for (var i = 0; i < 4; i++)
        {
            Assert.Equal("tool", turns[3 + i].GetProperty("role").GetString());
            Assert.Equal($"call_{i}", turns[3 + i].GetProperty("tool_call_id").GetString());
        }

        var products = ToolResult(turns[3]).GetProperty("data");
        Assert.Equal(skuId, Assert.Single(products.EnumerateArray()).GetProperty("skuId").GetGuid());
        Assert.DoesNotContain("costPrice", products.GetRawText(), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(promotionName, Assert.Single(ToolResult(turns[4]).GetProperty("data").EnumerateArray()).GetProperty("name").GetString());
        Assert.Equal(AiToolErrors.ToolNotFound, ToolResult(turns[5]).GetProperty("errorCode").GetString());
        Assert.Equal(AiToolErrors.InvalidArguments, ToolResult(turns[6]).GetProperty("errorCode").GetString());

        await using var db = fixture.Db();
        var audit = await db.Set<AuditLog>().Where(entry => entry.EntityType == "AiTool").ToListAsync();
        Assert.Equal(4, audit.Count);
        Assert.All(audit, entry =>
        {
            Assert.Equal(fixture.People["manager"].Id, entry.EmployeeId);
            Assert.Equal(fixture.A.Id, entry.StoreId);
            Assert.Contains("DurationMs=", entry.Description);
            Assert.DoesNotContain(searchKeyword, entry.Description);
            Assert.DoesNotContain(promotionName, entry.Description);
        });
        var searchAudit = Assert.Single(audit, entry => entry.Action == AiToolNames.SearchProducts);
        Assert.StartsWith("Status=Success", searchAudit.Description);
        Assert.EndsWith("ResultCount=1", searchAudit.Description);
        Assert.Contains(audit, entry => entry.Action == AiToolNames.GetProductDetail &&
            entry.Description!.StartsWith("Status=Failure") && entry.Description.EndsWith("ErrorCode=INVALID_ARGUMENTS"));

        await fixture.LoginAsync(client, "cashier");
        using var denied = await client.PostAsJsonAsync("/api/v1/ai/ask", new AskAiRequest("Cho tôi xem doanh thu"));
        Assert.Equal(HttpStatusCode.OK, denied.StatusCode);
        var denialTurn = groq.Requests[4].GetProperty("messages")[3];
        var denial = ToolResult(denialTurn);
        Assert.Equal(AiToolErrors.PermissionDenied, denial.GetProperty("errorCode").GetString());
        Assert.Equal("Bạn không có quyền xem báo cáo doanh thu.",
            (await denied.Content.ReadFromJsonAsync<ApiResponse<AskAiResponse>>())?.Data?.Reply);
    }

    private static JsonElement ToolResult(JsonElement turn) =>
        JsonSerializer.Deserialize<JsonElement>(turn.GetProperty("content").GetString()!);

    private static async Task<Guid> SeedStoreDataAsync(EmployeeApiFactory fixture, string searchKeyword)
    {
        await using var db = fixture.Db();
        db.Attach(fixture.Manager);
        var products = new Resource("products");
        var promotions = new Resource("promotions");
        foreach (var (resource, action) in new[]
        {
            (products, PermissionAction.Read), (promotions, PermissionAction.Read), (promotions, PermissionAction.Manage)
        })
        {
            var permission = new Permission(resource.Id, resource, action);
            db.RolePermissions.Add(new RolePermission(fixture.Manager.Id, fixture.Manager, permission.Id, permission));
        }

        var categoryA = Category.Create(fixture.A.Id, "Đồ uống A");
        var categoryB = Category.Create(fixture.B.Id, "Đồ uống B");
        var productA = new Product(fixture.A.Id, categoryA.Id, "Coca 330", "lon");
        var productB = new Product(fixture.B.Id, categoryB.Id, $"Coca 330 {searchKeyword}", "lon");
        var skuA = new Sku(productA.Id, fixture.A.Id, "SKU-A", "BAR-A", 100m, costPrice: 70m);
        var skuB = new Sku(productB.Id, fixture.B.Id, "SKU-B", "BAR-B", 300m);
        db.Categories.AddRange(categoryA, categoryB);
        db.Products.AddRange(productA, productB);
        db.Skus.AddRange(skuA, skuB);
        db.Promotions.Add(new Promotion(fixture.B.Id, "Ưu đãi chi nhánh B", PromotionType.CartFixed, 20m,
            createdBy: fixture.People["managerB"].Id));
        await db.SaveChangesAsync();
        return skuA.Id;
    }

    private sealed class GroqStub(string searchKeyword) : HttpMessageHandler
    {
        public List<JsonElement> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = await request.Content!.ReadFromJsonAsync<JsonElement>(cancellationToken);
            Requests.Add(body);
            object[]? calls = Requests.Count switch
            {
                2 =>
                [
                    Call(0, AiToolNames.SearchProducts, new { keyword = searchKeyword }),
                    Call(1, AiToolNames.ListActivePromotions, new { }),
                    Call(2, "unknown_tool", new { }),
                    Call(3, AiToolNames.GetProductDetail, new { productId = "invalid" })
                ],
                4 => [Call(0, AiToolNames.GetRevenueReport, new { from = "2026-01-01", to = "2026-01-02" })],
                _ => null
            };
            var reply = Requests.Count switch
            {
                1 => "Xin chào!",
                5 => "Bạn không có quyền xem báo cáo doanh thu.",
                _ => "Đã tra cứu."
            };
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new
                {
                    choices = new[]
                    {
                        new
                        {
                            finish_reason = calls is null ? "stop" : "tool_calls",
                            message = new { role = "assistant", content = calls is null ? reply : null, tool_calls = calls }
                        }
                    }
                })
            };
        }

        private static object Call(int index, string name, object arguments) =>
            new { id = $"call_{index}", type = "function", function = new { name, arguments = JsonSerializer.Serialize(arguments) } };
    }
}
