using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Encodings.Web;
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
using POS.Domain.Customers;
using POS.Domain.Customers.Enums;
using POS.Domain.Employees;
using POS.Domain.Inventory.Stock;
using POS.Domain.Orders;
using POS.Domain.Orders.Enums;
using POS.Domain.Products;
using POS.Domain.Promotions;
using POS.Domain.Promotions.Enums;
using POS.Domain.Promotions.Services.Models;
using POS.Domain.Rbac;
using POS.Domain.Rbac.Enums;
using POS.Domain.Stores;
using POS.Infrastructure.AI.Groq;
using Xunit.Abstractions;

namespace POS.Api.Tests.AI;

public sealed class AiToolIntegrationTests(ITestOutputHelper output)
{
    [EmployeePostgresTheory]
    [InlineData("single")]
    [InlineData("duplicate-customers")]
    [InlineData("duplicate-orders")]
    [InlineData("selected-customer")]
    [InlineData("selected-order")]
    [InlineData("long")]
    [InlineData("empty")]
    [InlineData("denied")]
    [InlineData("invoice")]
    public async Task FollowUpByNameUsesScopedCustomerOrderAndPaymentData(string scenario)
    {
        const string customerName = "Trần Hoàng Nam";
        const string productName = "Cà phê sữa";
        const string clarification = "Bạn có số điện thoại của khách không?";
        const string followUp = "kh có, tra theo tên đi";
        const string chooseCustomer = "Có hai khách tên Trần Hoàng Nam. Bạn cho mình bốn số cuối điện thoại để chọn đúng khách nhé?";
        const string chooseOrder = "Có hai đơn của Trần Hoàng Nam. Bạn muốn xem đơn vào ngày nào hoặc có mã đơn không?";
        var question = $"Đơn của khách {customerName} có những mặt hàng gì và đã thanh toán bằng phương thức nào?";
        if (scenario == "invoice")
            question += " Cho tôi xem chi tiết hóa đơn.";

        await using var fixture = new EmployeeApiFactory();
        await fixture.InitializeAsync();
        var (customerId, orderId, invoiceId) = await SeedCustomerOrdersAsync(fixture, scenario, customerName, productName);
        var orderCode = orderId.ToString("N")[..8].ToUpperInvariant();
        var currentMessage = scenario switch
        {
            "selected-customer" => "4 số cuối là 0011",
            "selected-order" => $"Mã đơn {orderCode}",
            _ => followUp
        };
        const string rolling = "Mục tiêu đang chờ: tìm khách Trần Hoàng Nam, tra đơn để xem mặt hàng và phương thức thanh toán. Đã hỏi số điện thoại.";
        var reply = scenario switch
        {
            "duplicate-customers" => chooseCustomer,
            "duplicate-orders" => chooseOrder,
            "empty" => "Mình không tìm thấy khách Trần Hoàng Nam tại chi nhánh hiện tại.",
            "denied" => "Bạn không có quyền tra cứu khách hàng tại chi nhánh hiện tại.",
            "invoice" => "Hóa đơn HD-CHAT ghi 2 Cà phê sữa, đã thanh toán bằng thẻ.",
            _ => "Đơn của Trần Hoàng Nam có 2 Cà phê sữa và đã thanh toán bằng thẻ."
        };
        var lookupStep = 0;
        using var groq = new GroqStub((requestNumber, body) =>
        {
            var messages = body.GetProperty("messages");
            var last = messages[messages.GetArrayLength() - 1].GetProperty("content").GetString();
            if (requestNumber == 1)
            {
                Assert.Equal(question, last);
                return GroqStub.Answer(clarification);
            }

            if (!body.TryGetProperty("tools", out _))
            {
                Assert.Equal("long", scenario);
                if (last == "Cảm ơn")
                    return GroqStub.Answer("Rất vui được hỗ trợ!");
                using var transcript = JsonDocument.Parse(last!);
                var evicted = transcript.RootElement.GetProperty("turns")[0].GetProperty("Content").GetString();
                var previousSummary = transcript.RootElement.GetProperty("previous");
                if (previousSummary.ValueKind == JsonValueKind.Null)
                    Assert.Equal(question, evicted);
                else
                {
                    Assert.Equal(rolling, previousSummary.GetString());
                    Assert.Equal("Doanh thu ngày 1 thế nào?", evicted);
                }
                return GroqStub.Answer(rolling);
            }

            var offered = ToolNames(body);
            switch (++lookupStep)
            {
                case 1:
                    Assert.Equal(new[] { AiToolNames.SearchCustomers }, offered);
                    Assert.Equal(currentMessage, last);
                    if (scenario == "long")
                    {
                        Assert.Equal(10, messages.GetArrayLength() - 1); // summary, four exchanges, current prompt
                        Assert.Contains(rolling, messages[1].GetProperty("content").GetString());
                        Assert.DoesNotContain(messages.EnumerateArray(), turn => turn.GetProperty("content").GetString() == question);
                    }
                    else
                    {
                        Assert.Equal(question, messages[1].GetProperty("content").GetString());
                        Assert.Equal(clarification, messages[2].GetProperty("content").GetString());
                    }
                    return GroqStub.Tools(GroqStub.Call(0, AiToolNames.SearchCustomers,
                        scenario == "selected-customer" ? new { name = customerName, phoneSuffix = "0011" } : new { name = customerName }));
                case 2:
                    var customers = ReadLastTool(messages, "call_0");
                    if (scenario == "denied")
                    {
                        Assert.Equal(AiToolErrors.PermissionDenied, customers.GetProperty("errorCode").GetString());
                        Assert.Equal(new[] { AiToolNames.SearchCustomers }, offered);
                        return GroqStub.Answer(reply);
                    }

                    Assert.True(customers.GetProperty("success").GetBoolean(), customers.GetRawText());
                    Assert.DoesNotContain("090000", customers.GetRawText());
                    var matches = customers.GetProperty("data");
                    if (scenario is "empty" or "duplicate-customers")
                    {
                        var expectedMatches = scenario == "empty" ? 0 : 2;
                        Assert.Equal(expectedMatches, customers.GetProperty("totalCount").GetInt32());
                        Assert.Equal(expectedMatches, matches.GetArrayLength());
                        if (expectedMatches == 2)
                            Assert.Equal(new[] { "0011", "0022" },
                                matches.EnumerateArray().Select(item => item.GetProperty("phoneSuffix").GetString()).Order());
                        Assert.Equal(new[] { AiToolNames.SearchCustomers }, offered);
                        return GroqStub.Answer(reply);
                    }

                    Assert.Equal(customerId, Assert.Single(matches.EnumerateArray()).GetProperty("customerId").GetGuid());
                    Assert.Equal(new[] { AiToolNames.SearchCustomers, AiToolNames.ListOrders }, offered);
                    return GroqStub.Tools(GroqStub.Call(1, AiToolNames.ListOrders,
                        scenario == "selected-order" ? new { customerId, orderCode, limit = 1 } : new { customerId, limit = 1 }));
                case 3:
                    var orders = ReadLastTool(messages, "call_1");
                    Assert.True(orders.GetProperty("success").GetBoolean(), orders.GetRawText());
                    if (scenario == "duplicate-orders")
                    {
                        Assert.Equal(2, orders.GetProperty("totalCount").GetInt32());
                        Assert.DoesNotContain(AiToolNames.GetOrderDetail, offered);
                        return GroqStub.Answer(reply);
                    }

                    Assert.Equal(1, orders.GetProperty("totalCount").GetInt32());
                    var match = Assert.Single(orders.GetProperty("data").EnumerateArray());
                    Assert.Equal(orderId, match.GetProperty("orderId").GetGuid());
                    Assert.Equal(orderCode, match.GetProperty("orderCode").GetString());
                    Assert.Equal(new[] { AiToolNames.SearchCustomers, AiToolNames.ListOrders, AiToolNames.GetOrderDetail }, offered);
                    return GroqStub.Tools(GroqStub.Call(2, AiToolNames.GetOrderDetail, new { orderId }));
                case 4:
                    var order = ReadLastTool(messages, "call_2").GetProperty("data");
                    var item = Assert.Single(order.GetProperty("items").EnumerateArray());
                    Assert.Equal(productName, item.GetProperty("productName").GetString());
                    Assert.Equal(2m, item.GetProperty("qty").GetDecimal());
                    Assert.Equal("Card", Assert.Single(order.GetProperty("payments").EnumerateArray()).GetProperty("method").GetString());
                    Assert.DoesNotContain("transactionRef", order.GetRawText());
                    Assert.DoesNotContain("costPrice", order.GetRawText());
                    Assert.False(order.TryGetProperty("grandTotal", out _));
                    if (scenario != "invoice")
                        return GroqStub.Answer(reply);

                    Assert.Contains(AiToolNames.SearchInvoices, offered);
                    return GroqStub.Tools(GroqStub.Call(3, AiToolNames.SearchInvoices, new { orderId }));
                case 5:
                    var invoice = Assert.Single(ReadLastTool(messages, "call_3").GetProperty("data").EnumerateArray());
                    Assert.Equal(invoiceId, invoice.GetProperty("invoiceId").GetGuid());
                    Assert.Contains(AiToolNames.GetInvoiceDetail, offered);
                    return GroqStub.Tools(GroqStub.Call(4, AiToolNames.GetInvoiceDetail, new { invoiceId }));
                default:
                    var detail = ReadLastTool(messages, "call_4").GetProperty("data");
                    Assert.Equal("HD-CHAT", detail.GetProperty("invoiceNo").GetString());
                    Assert.False(detail.TryGetProperty("buyerTaxCode", out _));
                    Assert.False(detail.TryGetProperty("buyerAddress", out _));
                    return GroqStub.Answer(reply);
            }
        });

        await using var api = fixture.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => AddGroqStub(services, groq)));
        using var client = api.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        await fixture.LoginAsync(client, scenario == "denied" ? "cashier" : "manager");

        using var opening = await client.PostAsJsonAsync("/api/v1/ai/ask", new AskAiRequest(question));
        Assert.Equal(HttpStatusCode.OK, opening.StatusCode);
        var initialReply = (await opening.Content.ReadFromJsonAsync<ApiResponse<AskAiResponse>>())!.Data!.Reply;
        Assert.Equal(clarification, initialReply);

        var history = new List<AiChatTurnRequest?> { new("user", question), new("assistant", initialReply) };
        if (scenario is "selected-customer" or "selected-order")
        {
            history.Add(new("user", followUp));
            history.Add(new("assistant", scenario == "selected-customer" ? chooseCustomer : chooseOrder));
        }
        if (scenario == "long")
        {
            for (var index = 0; index < 4; index++)
            {
                history.Add(new("user", $"Doanh thu ngày {index + 1} thế nào?"));
                history.Add(new("assistant", "Đã xem báo cáo."));
            }
        }

        using var answer = await client.PostAsJsonAsync("/api/v1/ai/ask", new AskAiRequest(currentMessage, history));
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        var response = (await answer.Content.ReadFromJsonAsync<ApiResponse<AskAiResponse>>())!.Data!;
        Assert.Equal(reply, response.Reply);
        Assert.Equal(scenario == "long" ? 2 : 0, response.SummarizedHistoryCount);
        Assert.Equal(scenario == "long" ? rolling : null, response.Summary);
        if (scenario == "long")
        {
            history.RemoveRange(0, response.SummarizedHistoryCount);
            history.Add(new("user", currentMessage));
            history.Add(new("assistant", response.Reply));
            using var next = await client.PostAsJsonAsync("/api/v1/ai/ask", new AskAiRequest("Cảm ơn", history, response.Summary));
            Assert.Equal(HttpStatusCode.OK, next.StatusCode);
            var nextReply = (await next.Content.ReadFromJsonAsync<ApiResponse<AskAiResponse>>())!.Data!;
            Assert.Equal(2, nextReply.SummarizedHistoryCount);
            Assert.Equal(rolling, nextReply.Summary);
        }
        output.WriteLine($"Replies via mocked Groq: {response.Reply}");
        output.WriteLine($"Groq request bytes: {string.Join(", ", groq.BodyBytes)}");
        output.WriteLine($"Schema counts: {string.Join(", ", groq.Requests.Select(body => body.TryGetProperty("tools", out var tools) ? tools.GetArrayLength() : 0))}");
        if (scenario == "single")
        {
            await using var scope = api.Services.CreateAsyncScope();
            var catalog = scope.ServiceProvider.GetRequiredService<IAiToolRegistry>().GetAvailableTools();
            var catalogBytes = JsonSerializer.SerializeToUtf8Bytes(catalog.Select(tool => new
            {
                tool.Type,
                Function = new { tool.Name, tool.Description, tool.Parameters }
            }), new JsonSerializerOptions(JsonSerializerDefaults.Web)
            {
                Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            }).Length;
            var actual = groq.BodyBytes.Skip(1).Sum();
            var fullCatalog = groq.Requests.Skip(1).Select((body, index) => groq.BodyBytes[index + 1]
                - Encoding.UTF8.GetByteCount(body.GetProperty("tools").GetRawText()) + catalogBytes).Sum();
            Assert.Equal(22, catalog.Count);
            Assert.True(actual < fullCatalog);
            output.WriteLine($"Lead follow-up body bytes: selected={actual}, same messages with full catalog={fullCatalog}");
        }
    }

    private static JsonElement ReadLastTool(JsonElement messages, string callId)
    {
        var last = messages.GetArrayLength() - 1;
        Assert.Equal(callId, messages[last].GetProperty("tool_call_id").GetString());
        Assert.Equal(callId, messages[last - 1].GetProperty("tool_calls")[0].GetProperty("id").GetString());
        return ToolResult(messages[last]);
    }

    private static async Task<(Guid CustomerId, Guid OrderId, Guid InvoiceId)> SeedCustomerOrdersAsync(
        EmployeeApiFactory fixture, string scenario, string customerName, string productName)
    {
        await using var db = fixture.Db();
        db.Attach(fixture.Manager);
        foreach (var resourceName in new[] { "customers", "orders", "invoices" })
        {
            var resource = new Resource(resourceName);
            var permission = new Permission(resource.Id, resource, PermissionAction.Read);
            db.RolePermissions.Add(new RolePermission(fixture.Manager.Id, fixture.Manager, permission.Id, permission));
        }

        var manager = fixture.People["manager"];
        var register = new PosRegister(fixture.A.Id, "Quầy kiểm thử", "AI-CHAT", true);
        var shift = Shift.Open(fixture.A.Id, register.Id, manager.Id, 0m);
        var tier = new MemberTier(MemberTierName.Normal, 0, 1, 0);
        var customer = new Customer(customerName, "0900000011", tier.Id, email: "unused@example.test");
        var other = new Customer(scenario is "duplicate-customers" or "selected-customer" ? customerName : "Khách khác",
            "0900000022", tier.Id);
        var category = Category.Create(fixture.A.Id, "Đồ uống");
        var product = new Product(fixture.A.Id, category.Id, productName, "ly");
        var sku = new Sku(product.Id, fixture.A.Id, "AI-CHAT-SKU", "AI-CHAT-BAR", 25000m, costPrice: 10000m);
        var order = Order.CreateDraft(fixture.A.Id, shift.Id, manager.Id, scenario == "empty" ? null : customer.Id);
        order.AddOrUpdateItem(sku, 2m);
        order.ApplyPromotionEvaluation(new PromotionResult(50000m, 0m, 50000m, [], [], []), new Dictionary<Guid, decimal>());
        Assert.True(order.Confirm().IsSuccess);
        order.ProcessPayments([(PaymentMethod.Card, 50000m, "payment-reference")]);
        var invoice = Invoice.Create(order.Id, "HD-CHAT", 50000m, 0m, 50000m,
            buyerName: customerName, buyerTaxCode: "private-tax-code", buyerAddress: "private-address");
        var otherOrder = Order.CreateDraft(fixture.A.Id, shift.Id, manager.Id,
            scenario is "duplicate-orders" or "selected-order" ? customer.Id : other.Id);
        var managerB = fixture.People["managerB"];
        var registerB = new PosRegister(fixture.B.Id, "Quầy chi nhánh B", "AI-CHAT-B", true);
        var shiftB = Shift.Open(fixture.B.Id, registerB.Id, managerB.Id, 0m);
        var crossBranchOrder = Order.CreateDraft(fixture.B.Id, shiftB.Id, managerB.Id, customer.Id);
        db.AddRange(register, shift, tier, customer, other, category, product, sku, order, otherOrder, invoice,
            registerB, shiftB, crossBranchOrder);
        await db.SaveChangesAsync();
        return (customer.Id, order.Id, invoice.Id);
    }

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
        using var groq = new GroqStub((turn, _) => turn switch
        {
            1 => GroqStub.Answer("Xin chào!"),
            2 => GroqStub.Tools(
                GroqStub.Call(0, AiToolNames.SearchProducts, new { keyword = searchKeyword }),
                GroqStub.Call(1, AiToolNames.ListActivePromotions, new { }),
                GroqStub.Call(2, "unknown_0900000000", new { }),
                GroqStub.Call(3, AiToolNames.GetProductDetail, new { productId = "invalid" })),
            4 => GroqStub.Tools(GroqStub.Call(0, AiToolNames.GetRevenueReport, new { from = "2026-01-01", to = "2026-01-02" })),
            5 => GroqStub.Answer("Bạn không có quyền xem báo cáo doanh thu."),
            _ => GroqStub.Answer("Đã tra cứu.")
        });
        await using var api = fixture.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => AddGroqStub(services, groq)));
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
        Assert.False(groq.Requests[0].TryGetProperty("tools", out _));
        Assert.False(groq.Requests[0].TryGetProperty("tool_choice", out _));
        Assert.Equal(new[] { AiToolNames.ListActivePromotions, AiToolNames.SearchProducts }, ToolNames(first).Order());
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
        Assert.Equal(AiToolErrors.ToolNotOffered, ToolResult(turns[6]).GetProperty("errorCode").GetString());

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
            entry.Description!.StartsWith("Status=Failure") && entry.Description.EndsWith("ErrorCode=TOOL_NOT_OFFERED"));
        Assert.Contains(audit, entry => entry.Action == "unknown" && entry.Description!.EndsWith("ErrorCode=TOOL_NOT_FOUND"));

        await using (var scope = api.Services.CreateAsyncScope())
        {
            var names = scope.ServiceProvider.GetRequiredService<IAiToolRegistry>().GetAvailableTools().Select(tool => tool.Name);
            var handlers = scope.ServiceProvider.GetServices<IAiToolHandler>().Select(handler => handler.Name);
            Assert.Equal(22, names.Count());
            Assert.Equal(names.Order(), handlers.Order());
        }

        await fixture.LoginAsync(client, "cashier");
        using var denied = await client.PostAsJsonAsync("/api/v1/ai/ask", new AskAiRequest("Cho tôi xem doanh thu"));
        Assert.Equal(HttpStatusCode.OK, denied.StatusCode);
        var denialTurn = groq.Requests[4].GetProperty("messages")[3];
        var denial = ToolResult(denialTurn);
        Assert.Equal(AiToolErrors.PermissionDenied, denial.GetProperty("errorCode").GetString());
        Assert.Equal("Bạn không có quyền xem báo cáo doanh thu.",
            (await denied.Content.ReadFromJsonAsync<ApiResponse<AskAiResponse>>())?.Data?.Reply);
    }

    [EmployeePostgresTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AskRetrievesGuideAndStockWithBoundedExpansionAndPassesRateLimitThrough(bool rateLimited)
    {
        await using var fixture = new EmployeeApiFactory();
        await fixture.InitializeAsync();
        var skuId = await SeedStoreDataAsync(fixture, "Ca phe sua", "Cà phê sữa lon");
        using var groq = new GroqStub((turn, body) =>
        {
            var messages = body.GetProperty("messages");
            if (turn == 1)
            {
                var prompt = messages[0].GetProperty("content").GetString();
                Assert.Contains("docs/pos_business_logic.md", prompt);
                Assert.Contains("Tiền đầu ca không được âm.", prompt);
                Assert.DoesNotContain("## 10.", prompt);
                Assert.False(body.TryGetProperty("tools", out _));
                return GroqStub.Answer("Bạn cần quyền mở ca và nhập tiền đầu ca không âm.");
            }
            if (turn == 2)
            {
                Assert.Equal(new[] { AiToolNames.SearchProducts }, ToolNames(body));
                Assert.Equal(6, messages.GetArrayLength());
                Assert.Contains("Ca phe sua", messages[3].GetProperty("content").GetString());
                Assert.Contains("Doanh thu", messages[1].GetProperty("content").GetString());
                return GroqStub.Tools(
                    GroqStub.Call(0, AiToolNames.SearchProducts, new { keyword = "Ca phe sua", limit = 1 }),
                    GroqStub.Call(1, AiToolNames.GetInventory, new { skuId }));
            }
            Assert.Equal(new[] { AiToolNames.GetInventory, AiToolNames.SearchProducts }, ToolNames(body).Order());
            var result = ToolResult(messages[7]);
            Assert.Equal(1, result.GetProperty("totalCount").GetInt32());
            Assert.Equal(36m, result.GetProperty("data")[0].GetProperty("qtyOnHand").GetDecimal());
            Assert.Equal(AiToolErrors.ToolNotOffered, ToolResult(messages[8]).GetProperty("errorCode").GetString());
            return rateLimited
                ? new HttpResponseMessage(HttpStatusCode.TooManyRequests)
                  { Headers = { RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(45)) } }
                : GroqStub.Answer("Cà phê sữa loại lon còn 36 lon.");
        });
        await using var api = fixture.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => AddGroqStub(services, groq)));
        using var client = api.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        await fixture.LoginAsync(client, "manager");

        using var guide = await client.PostAsJsonAsync("/api/v1/ai/ask", new AskAiRequest("Làm sao mở ca?"));
        Assert.Equal(HttpStatusCode.OK, guide.StatusCode);
        using var stock = await client.PostAsJsonAsync("/api/v1/ai/ask", new AskAiRequest("Loại lon có hàng không?",
        [
            new("user", "Doanh thu tháng trước?"), new("assistant", "Đã tra doanh thu."),
            new("user", "Ca phe sua con khong?"), new("assistant", "Bạn cần loại lon hay chai?")
        ]));

        if (rateLimited)
        {
            Assert.Equal(HttpStatusCode.TooManyRequests, stock.StatusCode);
            Assert.Equal(TimeSpan.FromSeconds(45), stock.Headers.RetryAfter?.Delta);
            var body = await stock.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("AI_RATE_LIMITED", body.GetProperty("error").GetProperty("code").GetString());
        }
        else
        {
            Assert.Equal(HttpStatusCode.OK, stock.StatusCode);
            Assert.Equal("Cà phê sữa loại lon còn 36 lon.",
                (await stock.Content.ReadFromJsonAsync<ApiResponse<AskAiResponse>>())?.Data?.Reply);
        }

        Assert.Equal(3, groq.Requests.Count);
        await using var db = fixture.Db();
        var audit = await db.Set<AuditLog>().Where(entry => entry.EntityType == "AiTool").ToListAsync();
        Assert.Equal(2, audit.Count);
        Assert.StartsWith("Status=Success", Assert.Single(audit, entry => entry.Action == AiToolNames.SearchProducts).Description);
        Assert.EndsWith("ErrorCode=TOOL_NOT_OFFERED", Assert.Single(audit, entry => entry.Action == AiToolNames.GetInventory).Description);
    }

    [EmployeePostgresTheory]
    [InlineData("own", null)]
    [InlineData("other", AiToolErrors.PermissionDenied)]
    [InlineData("branch", AiToolErrors.NotFound)]
    public async Task AskOrderDetailEnforcesReadOwnAndStore(string orderScope, string? error)
    {
        await using var fixture = new EmployeeApiFactory();
        await fixture.InitializeAsync();
        Guid orderId;
        await using (var db = fixture.Db())
        {
            db.Attach(fixture.Cashier);
            var orders = new Resource("orders");
            var readOwn = new Permission(orders.Id, orders, PermissionAction.ReadOwn);
            db.RolePermissions.Add(new RolePermission(fixture.Cashier.Id, fixture.Cashier, readOwn.Id, readOwn));
            var employee = fixture.People[orderScope switch { "own" => "cashier", "other" => "manager", _ => "cashierB" }];
            var register = new PosRegister(employee.StoreId!.Value, "Quầy kiểm thử", "AI-REGISTER", true);
            var shift = Shift.Open(employee.StoreId.Value, register.Id, employee.Id, 0m);
            var order = Order.CreateDraft(employee.StoreId.Value, shift.Id, employee.Id);
            db.AddRange(register, shift, order);
            await db.SaveChangesAsync();
            orderId = order.Id;
        }

        using var groq = new GroqStub((turn, body) =>
        {
            Assert.Equal(new[] { AiToolNames.GetOrderDetail }, ToolNames(body));
            if (turn == 1)
                return GroqStub.Tools(GroqStub.Call(0, AiToolNames.GetOrderDetail, new { orderId }));

            var result = ToolResult(body.GetProperty("messages")[3]);
            Assert.Equal(error is null, result.GetProperty("success").GetBoolean());
            if (error is null)
                Assert.Equal(orderId, result.GetProperty("data").GetProperty("orderId").GetGuid());
            else
                Assert.Equal(error, result.GetProperty("errorCode").GetString());
            return GroqStub.Answer(error ?? "Đã tìm thấy đơn của bạn.");
        });
        await using var api = fixture.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => AddGroqStub(services, groq)));
        using var client = api.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        await fixture.LoginAsync(client, "cashier");
        using var response = await client.PostAsJsonAsync("/api/v1/ai/ask", new AskAiRequest($"Chi tiết đơn {orderId}"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(error ?? "Đã tìm thấy đơn của bạn.",
            (await response.Content.ReadFromJsonAsync<ApiResponse<AskAiResponse>>())?.Data?.Reply);
        Assert.Equal(2, groq.Requests.Count);
    }

    private static void AddGroqStub(IServiceCollection services, GroqStub groq)
    {
        services.AddSingleton<IOptions<GroqOptions>>(new OptionsWrapper<GroqOptions>(new GroqOptions
        {
            Enabled = true, ApiKey = "test-key", Model = "test-model", BaseUrl = "https://groq.test/"
        }));
        services.AddHttpClient<IAiModelClient, GroqClient>().ConfigurePrimaryHttpMessageHandler(() => groq);
    }

    private static JsonElement ToolResult(JsonElement turn) =>
        JsonSerializer.Deserialize<JsonElement>(turn.GetProperty("content").GetString()!);

    private static string[] ToolNames(JsonElement body) =>
        body.GetProperty("tools").EnumerateArray()
            .Select(tool => tool.GetProperty("function").GetProperty("name").GetString()!).ToArray();

    private static async Task<Guid> SeedStoreDataAsync(EmployeeApiFactory fixture, string searchKeyword, string productName = "Coca 330")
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
        var productA = new Product(fixture.A.Id, categoryA.Id, productName, "lon");
        var productB = new Product(fixture.B.Id, categoryB.Id, $"{productName} {searchKeyword}", "lon");
        var skuA = new Sku(productA.Id, fixture.A.Id, "SKU-A", "BAR-A", 100m, costPrice: 70m);
        var skuB = new Sku(productB.Id, fixture.B.Id, "SKU-B", "BAR-B", 300m);
        db.Categories.AddRange(categoryA, categoryB);
        db.Products.AddRange(productA, productB);
        db.Skus.AddRange(skuA, skuB);
        db.StockEntries.Add(new StockEntry(fixture.A.Id, skuA.Id, 36m));
        db.StockEntries.Add(new StockEntry(fixture.B.Id, skuB.Id, 99m));
        db.Promotions.Add(new Promotion(fixture.B.Id, "Ưu đãi chi nhánh B", PromotionType.CartFixed, 20m,
            createdBy: fixture.People["managerB"].Id));
        await db.SaveChangesAsync();
        return skuA.Id;
    }

    private sealed class GroqStub(Func<int, JsonElement, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<JsonElement> Requests { get; } = [];
        public List<int> BodyBytes { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var bytes = await request.Content!.ReadAsByteArrayAsync(cancellationToken);
            BodyBytes.Add(bytes.Length);
            var body = JsonSerializer.Deserialize<JsonElement>(bytes);
            Requests.Add(body);
            return respond(Requests.Count, body);
        }

        public static HttpResponseMessage Answer(string reply) => Response(reply, null);
        public static HttpResponseMessage Tools(params object[] calls) => Response(null, calls);

        private static HttpResponseMessage Response(string? reply, object[]? calls) =>
            new(HttpStatusCode.OK)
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

        public static object Call(int index, string name, object arguments) =>
            new { id = $"call_{index}", type = "function", function = new { name, arguments = JsonSerializer.Serialize(arguments) } };
    }
}
