using System.Text.Json;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using POS.Application.Abstractions.AI;
using POS.Application.UseCases.AI.Orders;
using POS.Application.UseCases.AI.Tools.Common;
using POS.Contracts.V1.AI;
namespace POS.Application.UseCases.AI.Tools.Orders;

public sealed class PrepareOrderDraftToolHandler(ISender sender) : IAiToolHandler
{
    public const string ToolName = "prepare_order_draft";
    public string Name => ToolName;
    public static AiToolDefinition Definition => AiToolSchemaFactory.CreateFunctionDefinition(ToolName,
        "Chuẩn bị đề xuất từ tên/mã hàng và số lượng. Mặc định khách lẻ: bỏ customerId, không hỏi ID. Chỉ gắn khách khi đã có UUID xác thực. Người dùng xác nhận trên thẻ mới tạo đơn.",
        new
        {
            type = "object", additionalProperties = false, required = new[] { "items" },
            properties = new
            {
                items = new { type = "array", minItems = 1, maxItems = 50, items = new {
                    type = "object", additionalProperties = false, required = new[] { "query", "quantity" },
                    properties = new { query = new { type = "string", minLength = 1, maxLength = 100,
                        description = "Tên/mã hàng cùng quy cách; không chép số lượng mua vào đầu query. Ví dụ: lốc 6 lon Coca." },
                        quantity = new { type = "number", minimum = 0.001, maximum = 1000000 } } } },
                customerId = new { type = "string", format = "uuid", description = "Không bắt buộc. Khách lẻ: bỏ thuộc tính này; không yêu cầu người dùng cung cấp UUID." }, note = new { type = "string", maxLength = 500 }
            }
        });
    public async Task<AiToolExecutionResult> ExecuteAsync(JsonElement arguments, CancellationToken ct)
    {
        if (!AiToolArgumentReader.EnsureAllowedProperties(arguments, new HashSet<string> { "items", "customerId", "note" }, out var error)) return error!;
        if (!arguments.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
            return AiToolErrors.InvalidArgument("Cần danh sách mặt hàng.");
        if (items.GetArrayLength() is < 1 or > 50)
            return AiToolErrors.InvalidArgument("Cần 1–50 mặt hàng.");
        foreach (var item in items.EnumerateArray())
        {
            if (!AiToolArgumentReader.EnsureAllowedProperties(item, new HashSet<string> { "query", "quantity" }, out error) ||
                !AiToolArgumentReader.TryReadRequiredString(item, "query", 1, 100, out _, out error)) return error!;
            if (!item.TryGetProperty("quantity", out var qty) || qty.ValueKind != JsonValueKind.Number ||
                !qty.TryGetDecimal(out var value) || value <= 0 || value > 1000000 || decimal.Round(value, 3) != value)
                return AiToolErrors.InvalidArgument("Số lượng bắt buộc là số dương, tối đa 3 chữ số thập phân.");
        }
        if (!AiToolArgumentReader.TryReadOptionalGuid(arguments, "customerId", out _, out error) ||
            !AiToolArgumentReader.TryReadOptionalString(arguments, "note", 500, out _, out error)) return error!;
        PrepareAiOrderRequest? request;
        try { request = arguments.Deserialize<PrepareAiOrderRequest>(new JsonSerializerOptions { PropertyNameCaseInsensitive = true }); }
        catch (JsonException) { return AiToolErrors.InvalidArgument("Danh sách mặt hàng không hợp lệ."); }
        if (request is null) return AiToolErrors.InvalidArgument("Cần danh sách mặt hàng.");
        request = request with { Items = request.Items.Select(i => i with
            { Query = AiOrderInputNormalizer.NormalizeQuery(i.Query, i.Quantity) }).ToArray() };
        var result = await sender.Send(new PrepareAiOrderProposalCommand(request), ct);
        return result.IsFailure ? AiToolExecutionResult.Fail(result.Error.Code, result.Error.Message ?? "Không thể chuẩn bị đơn.")
            : AiToolExecutionResult.Ok(result.Value!.Proposal, result.Value.Proposal.Items.Count);
    }
}

public static class AiOrderToolRegistration
{
    public static IServiceCollection AddAiOrderTool(this IServiceCollection services)
    {
        services.AddSingleton(PrepareOrderDraftToolHandler.Definition);
        services.AddScoped<IAiToolHandler, PrepareOrderDraftToolHandler>();
        return services;
    }
}
