using System.Diagnostics;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using POS.Application.Abstractions.AI;
using POS.Application.Abstractions.Messaging;
using POS.Application.UseCases.AI.Prompts;
using POS.Application.UseCases.AI.Retrieval;
using POS.Application.UseCases.AI.Tools.Common;
using POS.Domain.Common;

namespace POS.Application.UseCases.AI.Queries.AskAi;

public sealed class AskAiQueryHandler(
    IAiModelClient aiModelClient,
    AiToolRetriever retriever,
    IAiToolExecutor toolExecutor,
    ILogger<AskAiQueryHandler> logger) : IQueryHandler<AskAiQuery, AskAiResult>
{
    private const int MaxToolCallRounds = 3;

    private static readonly JsonSerializerOptions ToolResultSerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public async Task<Result<AskAiResult>> Handle(AskAiQuery query, CancellationToken cancellationToken)
    {
        var start = Stopwatch.GetTimestamp();
        var modelCalls = 0;
        var schemasSent = 0;
        var usageTurns = 0;
        long? inputTokens = null;
        long? outputTokens = null;
        var outcome = "UNEXPECTED";

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (AiRequestPolicy.ImmediateReply(query.Message) is { } policyReply)
            {
                outcome = "POLICY_BOUNDARY";
                return Result<AskAiResult>.Success(new AskAiResult(policyReply, null, 0));
            }
            var windowStart = AiChatContext.GetWindowStart(query.History, query.HistoryMessageLimit);
            var history = query.History.Skip(windowStart).ToArray();
            // The short window needs no additional model call or legacy rolling summary.
            string? summary = null;
            var retrieval = retriever.Retrieve(query.Message, history, summary);
            if (retrieval.Tools.Count == 0 && retrieval.Guide.Length == 0 && !retrieval.IsGreeting)
            {
                outcome = retrieval.IsGuidance ? "GUIDANCE_GAP" : "CLARIFICATION";
                return Reply(retrieval.IsGuidance
                    ? "Tài liệu POS hiện chưa có đủ hướng dẫn cho thao tác này. Bạn đang ở màn hình nào?"
                    : "Bạn muốn tra cứu gì trong POS? Cho tôi thêm tên sản phẩm, mã đơn hoặc mục bạn cần xem nhé.");
            }

            var conversation = new List<AiConversationTurn>();
            if (!retrieval.IsGreeting)
            {
                if (!string.IsNullOrWhiteSpace(summary))
                    conversation.Add(AiConversationTurn.Assistant("Tóm tắt hội thoại trước:\n" + summary));
                conversation.AddRange(history);
            }
            conversation.Add(AiConversationTurn.User(query.Message.Trim()));
            var instruction = AiSystemPrompt.Build(DateTimeOffset.UtcNow, retrieval.Guide, retrieval.IsGuidance);
            var candidates = retrieval.Tools.ToDictionary(tool => tool.Name, StringComparer.Ordinal);
            // Human SKU codes/barcodes are not UUIDs. Resolve them before offering UUID-only tools.
            var deferredSkuTools = new List<string>();
            if (candidates.ContainsKey(AiToolNames.SearchProducts) &&
                !System.Text.RegularExpressions.Regex.IsMatch(query.Message,
                    @"\b[0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}\b"))
            {
                foreach (var name in new[] { AiToolNames.GetInventory, AiToolNames.GetProductDetail })
                    if (candidates.Remove(name)) deferredSkuTools.Add(name);
            }
            var customerOrders = retrieval.CustomerOrderLookup ? new CustomerOrderLookup(retrieval) : null;
            var roundLimit = customerOrders is null ? MaxToolCallRounds : customerOrders.RoundLimit;

            for (var round = 0; ; round++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var offered = candidates.Values.ToArray();
                var offeredNames = offered.Select(tool => tool.Name).ToHashSet(StringComparer.Ordinal);
                modelCalls++;
                schemasSent += offered.Length;
                var turnStart = Stopwatch.GetTimestamp();
                var turnOutcome = "UNEXPECTED";
                AiGenerationResponse? response = null;
                try
                {
                    response = await aiModelClient.GenerateAsync(
                        new AiGenerationRequest(instruction, conversation.ToArray(), offered),
                        cancellationToken);
                    turnOutcome = response.Status.ToString();
                }
                catch (AiModelException exception)
                {
                    turnOutcome = exception.Code;
                    throw;
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    turnOutcome = "CANCELED";
                    throw;
                }
                finally
                {
                    logger.LogInformation(
                        "AI model turn {ModelCall} sent {SchemaCount} schemas in {ElapsedMs} ms. InputTokens={InputTokens} OutputTokens={OutputTokens} ResultCode={ResultCode}",
                        modelCalls, offered.Length, (long)Stopwatch.GetElapsedTime(turnStart).TotalMilliseconds,
                        response?.InputTokens, response?.OutputTokens, turnOutcome);
                }

                if (response.InputTokens.HasValue || response.OutputTokens.HasValue)
                    usageTurns++;
                if (response.InputTokens is int input)
                    inputTokens = (inputTokens ?? 0) + input;
                if (response.OutputTokens is int output)
                    outputTokens = (outputTokens ?? 0) + output;

                if (response.Status == AiModelStatus.Completed)
                {
                    if (string.IsNullOrWhiteSpace(response.Text))
                        throw CreateInvalidResponseException();

                    outcome = "OK";
                    return Reply(response.Text);
                }

                if (response.Status != AiModelStatus.RequiresAction ||
                    response.ToolCalls is not { Count: > 0 } toolCalls ||
                    toolCalls.Any(c => c is null || string.IsNullOrWhiteSpace(c.Id) || string.IsNullOrWhiteSpace(c.Name)))
                    throw CreateInvalidResponseException();

                if (round >= roundLimit)
                {
                    outcome = AiToolErrors.AiToolLoopLimit;
                    return Result<AskAiResult>.Failure(new Error(
                        ErrorType.Invalid, outcome,
                        "Yêu cầu cần quá nhiều bước tra cứu liên tiếp. Vui lòng thu hẹp câu hỏi."));
                }

                conversation.Add(AiConversationTurn.AssistantToolCalls(response.Text, toolCalls));

                // A shared scoped DbContext requires sequential execution. Each call is checked
                // against the exact schemas sent on this round, even when the next round can expand.
                foreach (var call in toolCalls)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (offeredNames.Contains(call.Name) && call.Name == "prepare_order_draft" &&
                        AiRequestPolicy.CheckPackaging(query.Message, call.Arguments) is { } clarification)
                    {
                        outcome = "PACKAGING_CLARIFICATION";
                        return Reply(clarification);
                    }
                    var toolResult = offeredNames.Contains(call.Name) && (customerOrders?.CanExecute(call) ?? true)
                        ? await toolExecutor.ExecuteAsync(call, cancellationToken)
                        : await toolExecutor.RejectAsync(call, cancellationToken);
                    var projected = customerOrders?.Project(toolResult.Result) ?? toolResult.Result;
                    var serializedResult = JsonSerializer.Serialize(projected, ToolResultSerializerOptions);
                    conversation.Add(AiConversationTurn.Tool(toolResult.CallId, call.Name, serializedResult));
                    if (call.Name == AiToolNames.GetStockAlerts && !toolResult.IsError &&
                        toolResult.Result.Data is IReadOnlyList<Tools.Inventory.StockAlertToolItemDto> alerts)
                    {
                        outcome = "AUTHORITATIVE_STOCK_ALERTS";
                        var lines = alerts.Select(a => $"- {a.ProductName} ({a.SkuCode}): tồn {a.QtyOnHand:0.###}, " +
                            $"ngưỡng {a.MinStock:0.###}; " + (a.AlertType == "MinStock"
                                ? "tồn ≤ ngưỡng tối thiểu" : "cảnh báo hạn sử dụng"));
                        return Reply(alerts.Count == 0 ? "Không có cảnh báo kho trong phạm vi tra cứu."
                            : "Các cảnh báo kho trả về từ POS:\n" + string.Join("\n", lines));
                    }
                    if (call.Name == AiToolNames.SearchProducts && !toolResult.IsError &&
                        (toolResult.Result.TotalCount ?? toolResult.Result.ResultCount) == 1)
                        foreach (var name in deferredSkuTools) Offer(name);

                    // Return the authoritative typed card immediately. A subsequent provider failure
                    // must not hide a proposal that was already saved. No model can commit it.
                    if (call.Name == "prepare_order_draft" && !toolResult.IsError &&
                        toolResult.Result.Data is POS.Contracts.V1.AI.AiOrderProposalResponse proposal)
                    {
                        outcome = "OK";
                        return Result<AskAiResult>.Success(new AskAiResult(
                            "Đã chuẩn bị đề xuất. Kiểm tra sản phẩm, giá và tổng tiền rồi bấm Xác nhận. Đề xuất không giữ hàng.",
                            summary, 0, proposal));
                    }

                    if (customerOrders?.NextTool(call.Name, toolResult.Result) is { } nextTool)
                    {
                        candidates.Clear();
                        Offer(nextTool);
                    }

                    if (retrieval.ExpandInventory && toolResult is { IsError: false, Result: { Success: true, TotalCount: 1 } }
                        && call.Name == AiToolNames.SearchProducts)
                        Offer(AiToolNames.GetInventory);
                }
            }

            Result<AskAiResult> Reply(string text) =>
                Result<AskAiResult>.Success(new AskAiResult(text, summary, 0));

            void Offer(string name)
            {
                if (candidates.Count < AiToolRetriever.MaxTools && retriever.Find(name) is { } definition)
                    candidates.TryAdd(name, definition);
            }
        }
        catch (AiModelException exception)
        {
            outcome = exception.Code;
            throw;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            outcome = "CANCELED";
            throw;
        }
        finally
        {
            logger.LogInformation(
                "AI ask used {ModelCalls} model calls and sent {SchemasSent} schemas in {ElapsedMs} ms. UsageTurns={UsageTurns} InputTokens={InputTokens} OutputTokens={OutputTokens} ResultCode={ResultCode}",
                modelCalls, schemasSent, (long)Stopwatch.GetElapsedTime(start).TotalMilliseconds,
                usageTurns, inputTokens, outputTokens, outcome);
        }
    }

    private static AiModelException CreateInvalidResponseException() =>
        new("AI_INVALID_RESPONSE", "Dịch vụ AI trả về kết quả không hợp lệ. Vui lòng thử lại.", 502);
}
