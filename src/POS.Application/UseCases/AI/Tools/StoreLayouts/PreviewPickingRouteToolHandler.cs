using System.Text.Json;
using MediatR;
using POS.Application.Abstractions.AI;
using POS.Application.UseCases.AI.Tools.Common;
using POS.Application.UseCases.StoreLayouts;
using POS.Application.UseCases.StoreLayouts.Queries.PreviewPickingRoute;
using static POS.Application.UseCases.AI.Tools.Common.AiToolArgumentReader;

namespace POS.Application.UseCases.AI.Tools.StoreLayouts;

public sealed class PreviewPickingRouteToolHandler(ISender sender) : IAiToolHandler
{
    private const int MaxItems = 50;
    private static readonly HashSet<string> AllowedProperties = ["items"];
    private static readonly HashSet<string> AllowedItemProperties = ["skuId", "quantity"];

    public string Name => AiToolNames.PreviewPickingRoute;

    public async Task<AiToolExecutionResult> ExecuteAsync(
        JsonElement arguments,
        CancellationToken cancellationToken)
    {
        if (!EnsureAllowedProperties(arguments, AllowedProperties, out var error))
            return error!;

        if (!arguments.TryGetProperty("items", out var itemsElement) ||
            itemsElement.ValueKind != JsonValueKind.Array ||
            itemsElement.GetArrayLength() is 0 or > MaxItems)
        {
            return AiToolErrors.InvalidArgument($"items phải có từ 1 đến {MaxItems} phần tử.");
        }

        var items = new List<PickingRouteItemDto>(itemsElement.GetArrayLength());
        foreach (var itemElement in itemsElement.EnumerateArray())
        {
            if (!EnsureAllowedProperties(itemElement, AllowedItemProperties, out error) ||
                !TryReadRequiredGuid(itemElement, "skuId", out var skuId, out error))
                return error!;

            if (!itemElement.TryGetProperty("quantity", out var quantityElement) ||
                quantityElement.ValueKind != JsonValueKind.Number ||
                !quantityElement.TryGetDecimal(out var quantity) || quantity <= 0)
            {
                return AiToolErrors.InvalidArgument("quantity phải là số thập phân lớn hơn 0.");
            }

            items.Add(new PickingRouteItemDto(skuId, quantity));
        }

        var result = await sender.Send(new PreviewPickingRouteQuery(items), cancellationToken);
        if (result.IsFailure && result.Error.Code == "NO_ACTIVE_LAYOUT")
            return AiToolExecutionResult.Fail("NO_ACTIVE_LAYOUT", "Cửa hàng chưa có sơ đồ mặt bằng đang hoạt động.");
        return result.IsSuccess
            ? AiToolExecutionResult.Ok(result.Value!, result.Value!.OrderedStops.Count)
            : AiToolErrors.FromDomainError(result.Error);
    }
}
