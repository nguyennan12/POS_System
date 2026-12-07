using POS.Application.Abstractions.Auth;
using POS.Application.Abstractions.Messaging;

namespace POS.Application.UseCases.StoreLayouts.Queries.GetLayoutPlacements;

public sealed record GetLayoutPlacementsQuery(
    Guid LayoutId,
    Guid? StoreId = null) : IQuery<LayoutPlacementsSummaryDto>, IRequirePermission
{
    public string RequiredPermission => "product_placements:read";
}
