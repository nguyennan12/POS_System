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
using POS.Application.UseCases.AI.Tools.Common;
using POS.Application.UseCases.AI.Tools.Orders;
using POS.Application.UseCases.AI.Tools.StoreLayouts;
using POS.Contracts.V1.Chatbot;
using POS.Contracts.V1.Common;
using POS.Domain.Products;
using POS.Domain.Rbac;
using POS.Domain.Rbac.Enums;
using POS.Domain.StoreLayouts;
using POS.Domain.StoreLayouts.Enums;
using POS.Infrastructure.AI.Groq;
namespace POS.Api.Tests.AI;

public sealed class AiLayoutApiTests
{
    [EmployeePostgresTheory]
    [InlineData(false)] [InlineData(true)]
    public async Task LayoutToolsResolveCurrentStore_RejectForeignSkus_EnforcePermission_AndAudit(bool route)
    {
        await using var f = new EmployeeApiFactory(); await f.InitializeAsync();
        Guid ownSku, otherSku;
        await using (var db = f.Db())
        {
            db.Attach(f.Manager);
            foreach (var code in new[] { "store_layouts", "product_placements" })
            {
                var resource = new Resource(code); var p = new Permission(resource.Id, resource, PermissionAction.Read);
                db.RolePermissions.Add(new(f.Manager.Id, f.Manager, p.Id, p));
            }
            ownSku = SeedLayout(db, f.A.Id, f.People["manager"].Id, "PUBLIC-SHELF");
            otherSku = SeedLayout(db, f.B.Id, f.People["managerB"].Id, "PRIVATE-SHELF");
            await db.SaveChangesAsync();
        }
        var toolName = route ? AiToolNames.PreviewPickingRoute : AiToolNames.GetProductLocations;
        var requestedSku = ownSku; var expectedSuccess = true; var toolResults = 0; string? expectedError = null;
        var model = Substitute.For<IAiModelClient>();
        model.GenerateAsync(Arg.Any<AiGenerationRequest>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            var request = call.Arg<AiGenerationRequest>();
            Assert.Contains(request.Tools!, t => t.Name == toolName);
            if (request.Messages.Last().Role == "tool")
            {
                var json = JsonSerializer.Deserialize<JsonElement>(request.Messages.Last().Content!);
                Assert.Equal(expectedSuccess, json.GetProperty("success").GetBoolean());
                if (expectedError is not null) Assert.Equal(expectedError, json.GetProperty("errorCode").GetString());
                Assert.DoesNotContain("PRIVATE-SHELF", json.GetRawText());
                if (expectedSuccess)
                {
                    var data = json.GetProperty("data");
                    Assert.Single(data.GetProperty(route ? "orderedStops" : "locations").EnumerateArray());
                    Assert.Contains("PUBLIC-SHELF", data.GetRawText());
                }
                toolResults++; return AiGenerationResponse.Completed("Đã kiểm tra vị trí và quyền truy cập.");
            }
            var arguments = route ? JsonSerializer.SerializeToElement(new { items = new[] { new { skuId = requestedSku, quantity = 1 } } })
                : JsonSerializer.SerializeToElement(new { skuId = requestedSku });
            return AiGenerationResponse.RequiresAction([new("layout-1", toolName, arguments)]);
        });
        await using var api = f.WithWebHostBuilder(builder => builder.ConfigureTestServices(s =>
        {
            s.AddStoreLayoutAiTools(); s.AddAiOrderTool(); s.AddSingleton(model);
            s.AddSingleton<IOptions<GroqOptions>>(new OptionsWrapper<GroqOptions>(new() { Enabled = true }));
        }));
        using var client = api.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        await f.LoginAsync(client, "manager");
        using (var scope = api.Services.CreateScope())
        {
            var definitions = scope.ServiceProvider.GetRequiredService<IAiToolRegistry>().GetAvailableTools();
            var handlers = scope.ServiceProvider.GetServices<IAiToolHandler>().Select(h => h.Name).ToArray();
            Assert.Equal(25, definitions.Count); Assert.Equal(25, handlers.Length);
            Assert.Equal(definitions.Select(d => d.Name).Order(), handlers.Order());
            Assert.DoesNotContain(definitions, t => t.Name is "confirm_order" or "checkout" or "adjust_inventory");
        }
        var question = route ? "Chỉ đường lấy hàng Coca" : "Coca ở kệ nào?";
        using var own = await client.PostAsJsonAsync("/api/v1/ai/ask", new AskAiRequest(question));
        Assert.Equal(HttpStatusCode.OK, own.StatusCode);
        requestedSku = otherSku; expectedSuccess = false; expectedError = "INVALID_ARGUMENTS";
        using var foreign = await client.PostAsJsonAsync("/api/v1/ai/ask", new AskAiRequest(question));
        Assert.Equal(HttpStatusCode.OK, foreign.StatusCode);
        requestedSku = ownSku;
        if (route)
        {
            await using var change = f.Db();
            var layout = await change.StoreLayouts.SingleAsync(l => l.StoreId == f.A.Id);
            layout.Archive(f.People["manager"].Id, DateTime.UtcNow); await change.SaveChangesAsync();
            expectedError = "NO_ACTIVE_LAYOUT";
            using var absent = await client.PostAsJsonAsync("/api/v1/ai/ask", new AskAiRequest(question));
            Assert.Equal(HttpStatusCode.OK, absent.StatusCode);
        }
        expectedError = "PERMISSION_DENIED";
        await f.LoginAsync(client, "cashier"); // Same store, no layout/placement permission.
        using var denied = await client.PostAsJsonAsync("/api/v1/ai/ask", new AskAiRequest(question));
        Assert.Equal(HttpStatusCode.OK, denied.StatusCode); Assert.Equal(route ? 4 : 3, toolResults);
        await using var verify = f.Db();
        var audit = await verify.AuditLogs.Where(a => a.EntityType == "AiTool" && a.Action == toolName).ToListAsync();
        Assert.Equal(route ? 4 : 3, audit.Count); Assert.All(audit, a => Assert.Equal(f.A.Id, a.StoreId));
        Assert.Empty(await verify.Orders.ToListAsync());
    }
    private static Guid SeedLayout(POS.Infrastructure.Persistence.AppDbContext db, Guid store, Guid actor, string shelfCode)
    {
        var now = DateTime.UtcNow;
        var category = Category.Create(store, "Drinks"); var product = new Product(store, category.Id, "Coca", "lon");
        var sku = new Sku(product.Id, store, shelfCode, "BAR-" + shelfCode, 100);
        var layout = StoreLayout.Create(store, 1, "Layout", 6, 6, actor, now).Value!;
        Assert.True(layout.UpdateCells([(0, 0, LayoutCellType.Entrance, 1)], layout.Revision, now).IsSuccess);
        var zone = new StoreZone(layout.Id, "Z1", "Drinks", "#33AA33", 1, 1, 4, 4, now);
        Assert.True(layout.AddZone(zone, layout.Revision, now).IsSuccess);
        var shelf = new Shelf(layout.Id, zone.Id, shelfCode, shelfCode, 2, 2, 1, 1, ShelfOrientation.North, now);
        var level = shelf.AddLevel(1, "Level 1", 1);
        level.AddPlacement(new ProductPlacement(level.Id, sku.Id, true, null, actor, now));
        Assert.True(layout.AddShelf(shelf, layout.Revision, now).IsSuccess);
        Assert.True(layout.Publish(actor, layout.Revision, now).IsSuccess);
        db.AddRange(category, product, sku, layout); return sku.Id;
    }
}
