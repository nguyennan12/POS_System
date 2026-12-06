using System.Text.Json;
using MediatR;
using POS.Application.Abstractions.AI;
using POS.Application.UseCases.AI.Tools.Common;
using POS.Application.UseCases.StoreLayouts.Queries.GetProductLocations;
using static POS.Application.UseCases.AI.Tools.Common.AiToolArgumentReader;

namespace POS.Application.UseCases.AI.Tools.StoreLayouts;

public sealed class GetProductLocationsToolHandler(ISender sender) : IAiToolHandler
{
    private static readonly HashSet<string> AllowedProperties = ["skuId"];

    public string Name => AiToolNames.GetProductLocations;

    public async Task<AiToolExecutionResult> ExecuteAsync(
        JsonElement arguments,
        CancellationToken cancellationToken)
    {
        if (!EnsureAllowedProperties(arguments, AllowedProperties, out var error) ||
            !TryReadRequiredGuid(arguments, "skuId", out var skuId, out error))
            return error!;

        var result = await sender.Send(new GetProductLocationsQuery(skuId), cancellationToken);
        return result.IsSuccess
            ? AiToolExecutionResult.Ok(result.Value!, result.Value!.Locations.Count)
            : AiToolErrors.FromDomainError(result.Error);
    }
}
