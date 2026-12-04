using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NSubstitute;
using POS.Api.Tests.Employees;
using POS.Application.Abstractions.AI;
using POS.Application.UseCases.AI.Tools.Orders;
using POS.Contracts.V1.AI;
using POS.Contracts.V1.Chatbot;
using POS.Contracts.V1.Common;
using POS.Contracts.V1.Orders;
using POS.Domain.Employees;
using POS.Domain.Inventory.Stock;
using POS.Domain.Products;
using POS.Domain.Rbac;
using POS.Domain.Rbac.Enums;
using POS.Domain.Stores;
using POS.Infrastructure.AI.Groq;
namespace POS.Api.Tests.AI;

public sealed class AiOrderApiTests
{
    [EmployeePostgresTheory]
    [InlineData(false, "Lấy 2 Coca")]
    [InlineData(true, "tạo cho tui đơn hàng khách lẻ 2 Coca 330ml")]
    public async Task TypedChatProposal_ExplicitConfirm_IdempotentRetry_AndScope(bool priceChange, string message)
    {
        await using var fixture = new EmployeeApiFactory(); await fixture.InitializeAsync();
        Guid skuId;
        await using (var seed = fixture.Db())
        {
            var resource = new Resource("orders");
            var permission = new Permission(resource.Id, resource, PermissionAction.CreateOwn);
            seed.Attach(fixture.Manager);
            seed.RolePermissions.Add(new(fixture.Manager.Id, fixture.Manager, permission.Id, permission));
            var payments = new Resource("payments");
            var payPermission = new Permission(payments.Id, payments, PermissionAction.CreateOwn);
            seed.RolePermissions.Add(new(fixture.Manager.Id, fixture.Manager, payPermission.Id, payPermission));
            var register = new PosRegister(fixture.A.Id, "AI test", "AI-01");
            var shift = Shift.Open(fixture.A.Id, register.Id, fixture.People["manager"].Id, 0);
            var category = Category.Create(fixture.A.Id, "Drinks");
            var product = new Product(fixture.A.Id, category.Id, "Nước giải khát Coca-Cola lon 330 ml", "lon");
            var sku = new Sku(product.Id, fixture.A.Id, "AI-SKU", "AI-BAR", 100); skuId = sku.Id;
            seed.AddRange(register, shift, category, product, sku, new StockEntry(fixture.A.Id, sku.Id, 10));
            await seed.SaveChangesAsync();
        }
        var model = Substitute.For<IAiModelClient>();
        model.GenerateAsync(Arg.Any<AiGenerationRequest>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            Assert.Equal(PrepareOrderDraftToolHandler.ToolName, Assert.Single(call.Arg<AiGenerationRequest>().Tools!).Name);
            return AiGenerationResponse.RequiresAction([new("prepare-1", PrepareOrderDraftToolHandler.ToolName,
                JsonSerializer.SerializeToElement(new { items = new[] { new { query = "Coca 330ml", quantity = 2 } } }))]);
        });
        await using var api = fixture.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            if (!services.Any(s => s.ServiceType == typeof(AiToolDefinition))) services.AddAiOrderTool();
            services.AddSingleton(model);
            services.AddSingleton<IOptions<GroqOptions>>(new OptionsWrapper<GroqOptions>(new() { Enabled = true }));
        }));
        using var client = api.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        await fixture.LoginAsync(client, "manager");
        using var asked = await client.PostAsJsonAsync("/api/v1/ai/ask", new AskAiRequest(message));
        Assert.Equal(HttpStatusCode.OK, asked.StatusCode);
        var proposal = (await asked.Content.ReadFromJsonAsync<ApiResponse<AskAiResponse>>())!.Data!.OrderProposal!;
        Assert.NotNull(proposal); Assert.Equal("Pending", proposal.Status);
        using var candidates = await client.GetAsync($"/api/v1/ai/order-proposals/{proposal.Id}/candidates?search=330%20ml%20coca");
        Assert.Equal(HttpStatusCode.OK, candidates.StatusCode);
        Assert.Equal(skuId, Assert.Single((await candidates.Content.ReadFromJsonAsync<ApiResponse<AiOrderCandidate[]>>())!.Data!).SkuId);
        using var wrongSize = await client.GetAsync($"/api/v1/ai/order-proposals/{proposal.Id}/candidates?search=Coca%20355ml");
        Assert.Empty((await wrongSize.Content.ReadFromJsonAsync<ApiResponse<AiOrderCandidate[]>>())!.Data!);
        await using (var check = fixture.Db()) Assert.Empty(await check.Orders.ToListAsync());
        if (priceChange)
        {
            await using var change = fixture.Db(); var sku = await change.Skus.SingleAsync(s => s.Id == skuId);
            sku.Update(sku.SkuCode, sku.Barcode, 120, 0, 0, true, null); await change.SaveChangesAsync();
            using var conflict = await client.PostAsJsonAsync($"/api/v1/ai/order-proposals/{proposal.Id}/confirm", new AiOrderRevisionRequest(proposal.Revision));
            Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
            var error = (await conflict.Content.ReadFromJsonAsync<ApiResponse<object>>())!.Error!;
            Assert.Equal("AI_ORDER_PRICE_CHANGED", error.Code); Assert.Equal(proposal.Id, error.ProposalId);
            proposal = error.UpdatedProposal!;
        }
        using var committed = await client.PostAsJsonAsync($"/api/v1/ai/order-proposals/{proposal.Id}/confirm", new AiOrderRevisionRequest(proposal.Revision));
        Assert.Equal(HttpStatusCode.OK, committed.StatusCode);
        var order = (await committed.Content.ReadFromJsonAsync<ApiResponse<OrderDetailResponse>>())!.Data!;
        Assert.Equal("Draft", order.Status); Assert.Equal(skuId, Assert.Single(order.Items).SkuId);
        using var retry = await client.PostAsJsonAsync($"/api/v1/ai/order-proposals/{proposal.Id}/confirm", new AiOrderRevisionRequest(1));
        Assert.Equal(order.Id, (await retry.Content.ReadFromJsonAsync<ApiResponse<OrderDetailResponse>>())!.Data!.Id);
        await fixture.LoginAsync(client, "managerB");
        using var foreign = await client.GetAsync($"/api/v1/ai/order-proposals/{proposal.Id}");
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        if (!priceChange)
        {
            await fixture.LoginAsync(client, "manager");
            using var paid = await client.PostAsJsonAsync($"/api/v1/orders/{order.Id}/checkout",
                new CheckoutOrderRequest([new PaymentSplitRequest("Cash", order.GrandTotal)]));
            Assert.Equal(HttpStatusCode.OK, paid.StatusCode);
            var receipt = (await paid.Content.ReadFromJsonAsync<ApiResponse<CheckoutResponse>>())!.Data!;
            Assert.Equal(order.Id, receipt.OrderId); Assert.Equal("Paid", receipt.Status);
        }
        await using var verify = fixture.Db(); Assert.Single(await verify.Orders.ToListAsync());
        Assert.Null((await verify.Orders.SingleAsync()).CustomerId);
        Assert.Equal(priceChange ? 10 : 8, (await verify.StockEntries.SingleAsync()).QtyOnHand);
        if (!priceChange) Assert.Single(await verify.Invoices.ToListAsync());
    }
}
