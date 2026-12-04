using Microsoft.Extensions.DependencyInjection;
using POS.Application.Abstractions.AI;
using POS.Application.UseCases.AI.Tools.Common;
namespace POS.Application.UseCases.AI.Tools.StoreLayouts;

public static class StoreLayoutAiToolRegistration
{
    public static IServiceCollection AddStoreLayoutAiTools(this IServiceCollection services)
    {
        foreach (var definition in Definitions()) services.AddSingleton(definition);
        services.AddScoped<IAiToolHandler, GetProductLocationsToolHandler>();
        services.AddScoped<IAiToolHandler, PreviewPickingRouteToolHandler>();
        return services;
    }
    public static IReadOnlyList<AiToolDefinition> Definitions() =>
    [
        AiToolSchemaFactory.CreateFunctionDefinition(AiToolNames.GetProductLocations,
            "Tra vị trí zone/kệ/tầng của SKU trên layout đang hoạt động tại chi nhánh hiện tại. Chỉ đọc, không sửa vị trí hoặc tồn kho.",
            new { type = "object", additionalProperties = false, required = new[] { "skuId" },
                properties = new { skuId = new { type = "string", format = "uuid" } } }),
        AiToolSchemaFactory.CreateFunctionDefinition(AiToolNames.PreviewPickingRoute,
            "Xem tuyến lấy danh sách SKU trên bản đồ đang hoạt động tại chi nhánh hiện tại. Không tạo picking order, không giữ hoặc trừ tồn.",
            new { type = "object", additionalProperties = false, required = new[] { "items" },
                properties = new { items = new { type = "array", minItems = 1, maxItems = 50,
                    items = new { type = "object", additionalProperties = false, required = new[] { "skuId", "quantity" },
                        properties = new { skuId = new { type = "string", format = "uuid" },
                            quantity = new { type = "number", minimum = 0.001, maximum = 1000000 } } } } } })
    ];
}
