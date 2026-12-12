using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using POS.Application.Abstractions.AI;
using POS.Application.Abstractions.Auth;
using POS.Application.Abstractions.Persistence;
using POS.Application.UseCases.AI.Queries.AskAi;
using POS.Application.UseCases.AI.Retrieval;
using POS.Application.UseCases.AI.Tools.Common;
using POS.Domain.Auditing;

namespace POS.Application.Tests.AI;

public sealed class AiOrchestrationAndAuditTests
{
    [Fact]
    public async Task AuditedExecutor_PersistsMetadataOnly_ForSuccessAndFailure_WithoutPiiOrPayload()
    {
        var employeeId = Guid.NewGuid();
        var storeId = Guid.NewGuid();
        var currentUser = Substitute.For<ICurrentUser>();
        currentUser.IsAuthenticated.Returns(true);
        currentUser.EmployeeId.Returns(employeeId);
        currentUser.StoreId.Returns(storeId);

        var capturedLogs = new List<AuditLog>();
        var auditRepo = Substitute.For<IAuditLogRepository>();
        auditRepo
            .AddAsync(Arg.Do<AuditLog>(log => capturedLogs.Add(log)), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);

        var unitOfWork = Substitute.For<IUnitOfWork>();
        unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(1);

        var searchHandler = new DelegateHandler(
            AiToolNames.SearchProducts,
            (_, _) => Task.FromResult(AiToolExecutionResult.Ok(new[] { new { phone = "0909123456" } }, 3)));
        var deniedHandler = new DelegateHandler(
            AiToolNames.GetRevenueReport,
            (_, _) => Task.FromResult(AiToolErrors.Forbidden()));

        var inner = new AiToolExecutor([searchHandler, deniedHandler], NullLogger<AiToolExecutor>.Instance);
        var audited = new AuditedAiToolExecutor(
            inner,
            currentUser,
            auditRepo,
            unitOfWork,
            NullLogger<AuditedAiToolExecutor>.Instance);

        using var argsDoc = JsonDocument.Parse("""{"keyword":"0909123456_secret_keyword"}""");

        var okResult = await audited.ExecuteAsync(
            new AiToolCall("provider-call-1", AiToolNames.SearchProducts, argsDoc.RootElement),
            CancellationToken.None);
        var failResult = await audited.ExecuteAsync(
            new AiToolCall("provider-call-2", AiToolNames.GetRevenueReport, argsDoc.RootElement),
            CancellationToken.None);

        okResult.IsError.Should().BeFalse();
        failResult.IsError.Should().BeTrue();

        capturedLogs.Should().HaveCount(2);

        capturedLogs[0].EntityType.Should().Be("AiTool");
        capturedLogs[0].EntityId.Should().NotBeEmpty();
        capturedLogs[0].EmployeeId.Should().Be(employeeId);
        capturedLogs[0].StoreId.Should().Be(storeId);
        capturedLogs[0].Action.Should().Be(AiToolNames.SearchProducts);
        capturedLogs[0].Description.Should().StartWith("Status=Success; DurationMs=");
        capturedLogs[0].Description.Should().EndWith("; ResultCount=3");
        capturedLogs[0].Description.Should().NotContain("0909123456");
        capturedLogs[0].Description.Should().NotContain("secret_keyword");

        capturedLogs[1].Action.Should().Be(AiToolNames.GetRevenueReport);
        capturedLogs[1].Description.Should().StartWith("Status=Failure; DurationMs=");
        capturedLogs[1].Description.Should().EndWith("; ErrorCode=PERMISSION_DENIED");

        await unitOfWork.Received(2).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AuditedExecutor_DoesNotFailBusinessRead_WhenAuditSaveThrows()
    {
        var currentUser = Substitute.For<ICurrentUser>();
        currentUser.IsAuthenticated.Returns(true);
        currentUser.EmployeeId.Returns(Guid.NewGuid());

        var auditRepo = Substitute.For<IAuditLogRepository>();
        var unitOfWork = Substitute.For<IUnitOfWork>();
        unitOfWork
            .SaveChangesAsync(Arg.Any<CancellationToken>())
            .Returns<Task<int>>(_ => throw new InvalidOperationException("Audit DB transient error"));

        var inner = new AiToolExecutor(
            [new DelegateHandler(AiToolNames.SearchProducts, (_, _) => Task.FromResult(AiToolExecutionResult.EmptyList()))],
            NullLogger<AiToolExecutor>.Instance);
        var audited = new AuditedAiToolExecutor(
            inner,
            currentUser,
            auditRepo,
            unitOfWork,
            NullLogger<AuditedAiToolExecutor>.Instance);

        using var argsDoc = JsonDocument.Parse("{}");
        var result = await audited.ExecuteAsync(
            new AiToolCall("call_1", AiToolNames.SearchProducts, argsDoc.RootElement),
            CancellationToken.None);

        result.IsError.Should().BeFalse();
        result.Result.Success.Should().BeTrue();
    }

    [Fact]
    public async Task AskAiHandler_ExecutesChainedSearchAndInventoryTools_PreservingCallIds_AndReturnsFinalAnswer()
    {
        var skuId = Guid.NewGuid();
        var capturedRequests = new List<AiGenerationRequest>();
        var modelClient = Substitute.For<IAiModelClient>();

        using var round1Args = JsonDocument.Parse("""{"keyword":"Coca 330ml"}""");
        using var round2Args = JsonDocument.Parse($$"""{"skuId":"{{skuId}}"}""");

        var callStep = 0;
        modelClient
            .GenerateAsync(Arg.Any<AiGenerationRequest>(), Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                var req = callInfo.Arg<AiGenerationRequest>();
                capturedRequests.Add(new AiGenerationRequest(req.SystemInstruction, req.Messages.ToArray(), req.Tools));
                callStep++;

                return callStep switch
                {
                    1 => Task.FromResult(AiGenerationResponse.RequiresAction(
                        [new AiToolCall("call_search_1", AiToolNames.SearchProducts, round1Args.RootElement)])),
                    2 => Task.FromResult(AiGenerationResponse.RequiresAction(
                        [new AiToolCall("call_inv_2", AiToolNames.GetInventory, round2Args.RootElement)])),
                    _ => Task.FromResult(AiGenerationResponse.Completed("Coca 330ml hiện còn 36 lon tại cửa hàng."))
                };
            });

        var executor = Substitute.For<IAiToolExecutor>();
        executor
            .ExecuteAsync(Arg.Any<AiToolCall>(), Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                var call = callInfo.Arg<AiToolCall>();
                return call.Name switch
                {
                    AiToolNames.SearchProducts => Task.FromResult(new AiToolResult(
                        call.Id,
                        call.Name,
                        AiToolExecutionResult.Ok(new[] { new { skuId, productName = "Coca 330ml" } }, 1),
                        IsError: false)),
                    AiToolNames.GetInventory => Task.FromResult(new AiToolResult(
                        call.Id,
                        call.Name,
                        AiToolExecutionResult.Ok(new { skuId, qtyOnHand = 36m }, 1),
                        IsError: false)),
                    _ => throw new InvalidOperationException("Unexpected tool")
                };
            });

        var handler = CreateHandler(modelClient, executor);

        var result = await handler.Handle(
            new AskAiQuery("Coca 330ml còn bao nhiêu?", []),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value!.Reply.Should().Be("Coca 330ml hiện còn 36 lon tại cửa hàng.");

        capturedRequests.Should().HaveCount(3);
        capturedRequests[0].Tools!.Select(tool => tool.Name).Should().Equal(AiToolNames.SearchProducts);
        capturedRequests[1].Tools!.Select(tool => tool.Name).Should().Contain(AiToolNames.GetInventory);

        var finalTurnList = capturedRequests[2].Messages;
        finalTurnList.Should().HaveCount(5);
        finalTurnList[1].Role.Should().Be("assistant");
        finalTurnList[1].ToolCalls![0].Id.Should().Be("call_search_1");
        finalTurnList[2].Role.Should().Be("tool");
        finalTurnList[2].ToolCallId.Should().Be("call_search_1");
        finalTurnList[3].Role.Should().Be("assistant");
        finalTurnList[3].ToolCalls![0].Id.Should().Be("call_inv_2");
        finalTurnList[4].Role.Should().Be("tool");
        finalTurnList[4].ToolCallId.Should().Be("call_inv_2");
    }

    [Fact]
    public async Task AskAiHandler_StopsAtFourthRequiresActionRound_WithAiToolLoopLimit()
    {
        using var argsDoc = JsonDocument.Parse("""{"keyword":"test"}""");
        var modelClient = Substitute.For<IAiModelClient>();
        modelClient
            .GenerateAsync(Arg.Any<AiGenerationRequest>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult(AiGenerationResponse.RequiresAction(
                [new AiToolCall($"call_{Guid.NewGuid():N}", AiToolNames.SearchProducts, argsDoc.RootElement)])));

        var toolExecutionCount = 0;
        var executor = Substitute.For<IAiToolExecutor>();
        executor
            .ExecuteAsync(Arg.Any<AiToolCall>(), Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                toolExecutionCount++;
                var call = callInfo.Arg<AiToolCall>();
                return Task.FromResult(new AiToolResult(call.Id, call.Name, AiToolExecutionResult.EmptyList(), false));
            });

        var handler = CreateHandler(modelClient, executor);

        var result = await handler.Handle(new AskAiQuery("Tìm sản phẩm", []), CancellationToken.None);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be(AiToolErrors.AiToolLoopLimit);
        toolExecutionCount.Should().Be(3); // Chỉ thực thi tối đa 3 vòng; vòng thứ 4 bị chặn trước khi gọi tool
    }

    [Theory]
    [InlineData(4)] [InlineData(6)]
    public async Task AskAiHandler_UsesOnlyRecentHistory_WithoutSummaryModelCall(int limit)
    {
        var history = Enumerable.Range(0, 10).SelectMany(i => new[]
        {
            AiConversationTurn.User($"Tìm Coca lượt {i}"), AiConversationTurn.Assistant($"Đã xử lý lượt {i}")
        }).ToArray();
        var model = Substitute.For<IAiModelClient>();
        model.GenerateAsync(Arg.Any<AiGenerationRequest>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            var r = call.Arg<AiGenerationRequest>();
            Assert.Equal(limit + 1, r.Messages.Count);
            Assert.Equal("Tìm Coca 330ml", r.Messages.Last().Content);
            Assert.DoesNotContain(r.Messages, t => t.Content?.Contains("legacy-summary-marker") == true);
            Assert.Equal(new[] { AiToolNames.SearchProducts }, r.Tools!.Select(t => t.Name));
            return AiGenerationResponse.Completed("Đã tìm.");
        });
        var result = await CreateHandler(model, Substitute.For<IAiToolExecutor>()).Handle(
            new("Tìm Coca 330ml", history, "legacy-summary-marker", limit), default);
        Assert.True(result.IsSuccess); Assert.Null(result.Value!.Summary); Assert.Equal(0, result.Value.SummarizedHistoryCount);
        await model.Received(1).GenerateAsync(Arg.Any<AiGenerationRequest>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("Tạo đơn 2 Coca")]
    [InlineData("Tạo đơn khách lẻ 2 Coca")]
    [InlineData("tạo cho tui đơn hàng khách lẻ 1 gói mì samyang")]
    [InlineData("Tạo giúp mình một đơn hàng khách lẻ gồm 1 gói mì Samyang")]
    [InlineData("Lập cho tôi đơn hàng 2 Coca")]
    [InlineData("Lên giúp em đơn 1 sữa Vinamilk")]
    [InlineData("Cho tui mua 1 gói mì Samyang")]
    [InlineData("Lấy cho tôi 10 gói mì Samyang")]
    [InlineData("Bán cho mình 1 chai nước suối")]
    [InlineData("Cho lấy một chai Coca 1.5 lít")]
    [InlineData("Mình mua bốn hộp sữa")]
    public async Task PrepareOrder_SendsOnlyItsSchema_AndReturnsCardWithoutAnExtraModelCall(string message)
    {
        var definition = POS.Application.UseCases.AI.Tools.Orders.PrepareOrderDraftToolHandler.Definition;
        var registry = new AiToolRegistry([definition]);
        var model = Substitute.For<IAiModelClient>();
        model.GenerateAsync(Arg.Any<AiGenerationRequest>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            Assert.Equal("prepare_order_draft", Assert.Single(call.Arg<AiGenerationRequest>().Tools!).Name);
            return AiGenerationResponse.RequiresAction([new("prepare-1", "prepare_order_draft",
                JsonSerializer.SerializeToElement(new { items = new[] { new { query = "Coca", quantity = 2 } } }))]);
        });
        var proposal = new POS.Contracts.V1.AI.AiOrderProposalResponse(Guid.NewGuid(), "Pending", 1,
            DateTime.UtcNow.AddMinutes(10), [], 0, 0, 0, 0, null);
        var executor = Substitute.For<IAiToolExecutor>();
        executor.ExecuteAsync(Arg.Any<AiToolCall>(), Arg.Any<CancellationToken>()).Returns(call =>
            new AiToolResult(call.Arg<AiToolCall>().Id, "prepare_order_draft", AiToolExecutionResult.Ok(proposal, 1), false));
        var handler = new AskAiQueryHandler(model, new AiToolRetriever(registry, new AiGuideRetriever()), executor,
            NullLogger<AskAiQueryHandler>.Instance);
        var result = await handler.Handle(new(message, []), default);
        Assert.Equal(proposal, result.Value!.OrderProposal);
        await model.Received(1).GenerateAsync(Arg.Any<AiGenerationRequest>(), Arg.Any<CancellationToken>());
        await executor.Received(1).ExecuteAsync(Arg.Any<AiToolCall>(), Arg.Any<CancellationToken>());
    }

    private static AskAiQueryHandler CreateHandler(IAiModelClient modelClient, IAiToolExecutor executor) =>
        new(modelClient, new AiToolRetriever(new AiToolRegistry(), new AiGuideRetriever()), executor,
            NullLogger<AskAiQueryHandler>.Instance);

    [Theory]
    [InlineData("Không tạo đơn khách lẻ, chỉ tìm mì Samyang")]
    [InlineData("Đừng tạo cho tui đơn hàng, chỉ xem thông tin khách")]
    [InlineData("Không mua 2 chai, chỉ tìm sản phẩm Coca")]
    public async Task DeclinedCreation_DoesNotOfferTheProposalTool(string message)
    {
        var definition = POS.Application.UseCases.AI.Tools.Orders.PrepareOrderDraftToolHandler.Definition;
        var model = Substitute.For<IAiModelClient>();
        model.GenerateAsync(Arg.Any<AiGenerationRequest>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            Assert.DoesNotContain(call.Arg<AiGenerationRequest>().Tools!, tool => tool.Name == definition.Name);
            return AiGenerationResponse.Completed("Chưa tạo đề xuất.");
        });
        var handler = new AskAiQueryHandler(model, new AiToolRetriever(new AiToolRegistry([definition]), new AiGuideRetriever()),
            Substitute.For<IAiToolExecutor>(), NullLogger<AskAiQueryHandler>.Instance);
        Assert.True((await handler.Handle(new(message, []), default)).IsSuccess);
    }

    private sealed class DelegateHandler(
        string name,
        Func<JsonElement, CancellationToken, Task<AiToolExecutionResult>> execute) : IAiToolHandler
    {
        public string Name { get; } = name;

        public Task<AiToolExecutionResult> ExecuteAsync(JsonElement arguments, CancellationToken cancellationToken) =>
            execute(arguments, cancellationToken);
    }
}
