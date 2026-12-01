using System.Text.Json;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using POS.Application.Abstractions.AI;
using POS.Application.Abstractions.Persistence;
using POS.Application.UseCases.AI.Queries.AskAi;
using POS.Application.UseCases.AI.Tools.Common;
using POS.Domain.Customers;

namespace POS.Application.Tests.AI;

public sealed class CustomerLoyaltyConversationTests
{
    [Fact]
    public async Task AskUsesCustomerIdFromSearchToReadLoyaltyPoints()
    {
        var host = new AiToolTestHost("customers:read");
        var repository = Substitute.For<ICustomerRepository>();
        var customer = new Customer("Khách thử nghiệm", "0900000001", Guid.NewGuid(), email: "sample@example.test");
        repository.GetPagedAsync(customer.Phone, null, null, null, 1, 10, Arg.Any<CancellationToken>(), host.StoreId)
            .Returns((new List<CustomerWithPoints> { new(customer, 15m) }, 1));
        repository.HasOrdersAtStoreAsync(customer.Id, host.StoreId, Arg.Any<CancellationToken>()).Returns(true);
        repository.GetEntityByIdAsync(customer.Id, Arg.Any<CancellationToken>()).Returns(customer);
        repository.GetLoyaltyAccountWithTierAsync(customer.Id, Arg.Any<CancellationToken>())
            .Returns(new LoyaltyAccount(customer.Id, 15m));
        var ai = Substitute.For<IAiModelClient>();
        ai.GenerateAsync(Arg.Any<AiGenerationRequest>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            var request = call.Arg<AiGenerationRequest>();
            if (request.Messages.Count == 1)
                return Task.FromResult(AiGenerationResponse.RequiresAction([
                    new AiToolCall("customer", AiToolNames.SearchCustomers, JsonSerializer.SerializeToElement(new { phone = customer.Phone }))
                ]));

            var toolResult = request.Messages[^1];
            using var json = JsonDocument.Parse(toolResult.Content!);
            var data = json.RootElement.GetProperty("data");
            if (request.Messages.Count == 3)
            {
                Assert.Equal("customer", toolResult.ToolCallId);
                Assert.DoesNotContain("sample@example.test", data.GetRawText());
                var id = Assert.Single(data.EnumerateArray()).GetProperty("customerId").GetGuid();
                return Task.FromResult(AiGenerationResponse.RequiresAction([
                    new AiToolCall("loyalty", AiToolNames.GetCustomerLoyalty, JsonSerializer.SerializeToElement(new { customerId = id }))
                ]));
            }
            Assert.Equal("loyalty", toolResult.ToolCallId);
            Assert.Equal(15m, data.GetProperty("pointsBalance").GetDecimal());
            return Task.FromResult(AiGenerationResponse.Completed("Khách có 15 điểm."));
        });
        using var provider = host.CreateServices()
            .AddSingleton(ai)
            .AddSingleton(repository)
            .AddSingleton(Substitute.For<IAuditLogRepository>())
            .AddSingleton(Substitute.For<IUnitOfWork>())
            .BuildServiceProvider();
        using var scope = provider.CreateScope();

        var result = await scope.ServiceProvider.GetRequiredService<ISender>().Send(new AskAiQuery("Khách có bao nhiêu điểm?", []));
        Assert.Equal("Khách có 15 điểm.", result.Value!.Reply);
        await ai.Received(3).GenerateAsync(Arg.Any<AiGenerationRequest>(), Arg.Any<CancellationToken>());
    }
}
