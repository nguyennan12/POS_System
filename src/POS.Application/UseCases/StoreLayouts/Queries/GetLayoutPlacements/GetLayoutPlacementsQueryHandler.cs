using POS.Application.Abstractions.Auth;
using POS.Application.Abstractions.Messaging;
using POS.Application.Abstractions.Persistence;
using POS.Domain.Common;

namespace POS.Application.UseCases.StoreLayouts.Queries.GetLayoutPlacements;

public class GetLayoutPlacementsQueryHandler : IQueryHandler<GetLayoutPlacementsQuery, LayoutPlacementsSummaryDto>
{
    private readonly IProductPlacementRepository _productPlacementRepository;
    private readonly IStoreAccessPolicy _storeAccessPolicy;

    public GetLayoutPlacementsQueryHandler(
        IProductPlacementRepository productPlacementRepository,
        IStoreAccessPolicy storeAccessPolicy)
    {
        _productPlacementRepository = productPlacementRepository;
        _storeAccessPolicy = storeAccessPolicy;
    }

    public async Task<Result<LayoutPlacementsSummaryDto>> Handle(GetLayoutPlacementsQuery request, CancellationToken cancellationToken)
    {
        var storeResult = _storeAccessPolicy.EnforceStoreAccess(request.StoreId);
        if (storeResult.IsFailure) return Result<LayoutPlacementsSummaryDto>.Failure(storeResult.Error);
        var storeId = storeResult.Value;

        var summary = await _productPlacementRepository.GetLayoutPlacementsSummaryAsync(storeId, request.LayoutId, cancellationToken);
        if (summary == null)
            return Result<LayoutPlacementsSummaryDto>.Failure(StoreLayoutErrors.NotFound);

        return Result<LayoutPlacementsSummaryDto>.Success(summary);
    }
}
