using POS.Application.Abstractions.Auth;
using POS.Application.Abstractions.Messaging;
using POS.Application.Abstractions.Persistence;
using POS.Domain.Common;

namespace POS.Application.UseCases.StoreLayouts.Queries.GetProductLocations;

public class GetProductLocationsQueryHandler : IQueryHandler<GetProductLocationsQuery, ProductLocationsDto>
{
    private readonly IProductPlacementRepository _productPlacementRepository;
    private readonly IStoreLayoutRepository _storeLayoutRepository;
    private readonly ISkuRepository _skuRepository;
    private readonly IStoreAccessPolicy _storeAccessPolicy;

    public GetProductLocationsQueryHandler(
        IProductPlacementRepository productPlacementRepository,
        IStoreLayoutRepository storeLayoutRepository,
        ISkuRepository skuRepository,
        IStoreAccessPolicy storeAccessPolicy)
    {
        _productPlacementRepository = productPlacementRepository;
        _storeLayoutRepository = storeLayoutRepository;
        _skuRepository = skuRepository;
        _storeAccessPolicy = storeAccessPolicy;
    }

    public async Task<Result<ProductLocationsDto>> Handle(GetProductLocationsQuery request, CancellationToken cancellationToken)
    {
        var storeResult = _storeAccessPolicy.EnforceStoreAccess(request.StoreId);
        if (storeResult.IsFailure) return Result<ProductLocationsDto>.Failure(storeResult.Error);
        var storeId = storeResult.Value;

        var sku = await _skuRepository.GetByIdAsync(request.SkuId, cancellationToken);
        if (sku == null || !sku.IsActive || sku.StoreId != storeId || sku.Product is null ||
            sku.Product.StoreId != storeId || sku.Product.Status != Domain.Products.Enums.ProductStatus.Active)
        {
            return Result<ProductLocationsDto>.Failure(StoreLayoutErrors.SkuNotInStore);
        }

        if (request.LayoutId.HasValue)
        {
            var layout = await _storeLayoutRepository.GetByIdAsync(request.LayoutId.Value, includeGraph: false, cancellationToken);
            if (layout == null)
                return Result<ProductLocationsDto>.Failure(StoreLayoutErrors.NotFound);

            if (layout.StoreId != storeId)
                return Result<ProductLocationsDto>.Failure(StoreLayoutErrors.StoreMismatch);

            var layoutLocations = await _productPlacementRepository.GetLocationsByLayoutAsync(request.LayoutId.Value, request.SkuId, cancellationToken);
            return Result<ProductLocationsDto>.Success(layoutLocations);
        }

        var locations = await _productPlacementRepository.GetActiveLocationsAsync(storeId, request.SkuId, cancellationToken);
        return Result<ProductLocationsDto>.Success(locations);
    }
}
