using POS.Application.Abstractions.Auth;
using POS.Application.Abstractions.Messaging;
using POS.Application.Abstractions.Persistence;
using POS.Application.Abstractions.StoreLayouts;
using POS.Domain.Common;

namespace POS.Application.UseCases.StoreLayouts.Queries.PreviewPickingRoute;

public class PreviewPickingRouteQueryHandler : IQueryHandler<PreviewPickingRouteQuery, PickingRoutePreviewDto>
{
    private readonly IStoreLayoutRepository _storeLayoutRepository;
    private readonly IProductPlacementRepository _productPlacementRepository;
    private readonly ISkuRepository _skuRepository;
    private readonly IPathFindingService _pathFindingService;
    private readonly IStoreAccessPolicy _storeAccessPolicy;

    public PreviewPickingRouteQueryHandler(
        IStoreLayoutRepository storeLayoutRepository,
        IProductPlacementRepository productPlacementRepository,
        ISkuRepository skuRepository,
        IPathFindingService pathFindingService,
        IStoreAccessPolicy storeAccessPolicy)
    {
        _storeLayoutRepository = storeLayoutRepository;
        _productPlacementRepository = productPlacementRepository;
        _skuRepository = skuRepository;
        _pathFindingService = pathFindingService;
        _storeAccessPolicy = storeAccessPolicy;
    }

    public async Task<Result<PickingRoutePreviewDto>> Handle(PreviewPickingRouteQuery request, CancellationToken cancellationToken)
    {
        if (request.Items is null || request.Items.Count is < 1 or > 50 ||
            request.Items.Any(i => i.SkuId == Guid.Empty || i.Quantity <= 0 || i.Quantity > 1000000 || decimal.Round(i.Quantity, 3) != i.Quantity))
            return new Error(ErrorType.Validation, "PICKING_INVALID_ITEMS", "Cần 1–50 SKU với số lượng hợp lệ.");
        var storeResult = _storeAccessPolicy.EnforceStoreAccess(request.StoreId);
        if (storeResult.IsFailure) return Result<PickingRoutePreviewDto>.Failure(storeResult.Error);
        var storeId = storeResult.Value;

        Domain.StoreLayouts.StoreLayout? targetLayout;
        if (request.LayoutId.HasValue)
        {
            targetLayout = await _storeLayoutRepository.GetByIdAsync(request.LayoutId.Value, includeGraph: true, cancellationToken);
            if (targetLayout == null)
            {
                return Result<PickingRoutePreviewDto>.Failure(new Error(ErrorType.NotFound, "LAYOUT_NOT_FOUND", "Không tìm thấy sơ đồ mặt bằng yêu cầu."));
            }
        }
        else
        {
            targetLayout = await _storeLayoutRepository.GetActiveByStoreAsync(storeId, includeGraph: true, cancellationToken);
            if (targetLayout == null)
            {
                return Result<PickingRoutePreviewDto>.Failure(new Error(ErrorType.NotFound, "NO_ACTIVE_LAYOUT", "Cửa hàng chưa có sơ đồ mặt bằng đang hoạt động."));
            }
        }

        if (targetLayout.StoreId != storeId)
            return StoreLayoutErrors.StoreMismatch;

        var candidates = new List<(Guid SkuId, decimal Quantity, string SkuCode, string ProductName, IReadOnlyList<ProductLocationDto> Locations)>();
        var skuMap = (await _skuRepository.GetByIdsWithProductAsync(
            request.Items.Select(i => i.SkuId), cancellationToken)).ToDictionary(s => s.Id);

        foreach (var item in request.Items)
        {
            skuMap.TryGetValue(item.SkuId, out var sku);
            if (sku is null || !sku.IsActive || sku.StoreId != storeId || sku.Product is null ||
                sku.Product.StoreId != storeId || sku.Product.Status != Domain.Products.Enums.ProductStatus.Active)
                return StoreLayoutErrors.SkuNotInStore;
            var skuCode = sku?.SkuCode ?? "UNKNOWN";
            var productName = sku?.Product?.Name ?? skuCode;

            var locations = new List<ProductLocationDto>();
            foreach (var shelf in targetLayout.Shelves.Where(s => s.Status == Domain.StoreLayouts.Enums.ShelfStatus.Active))
            {
                var zone = targetLayout.Zones.FirstOrDefault(z => z.Id == shelf.ZoneId);
                var pickX = Math.Max(0, shelf.PositionX);
                var pickY = Math.Max(0, shelf.PositionY + shelf.Height);
                if (pickY >= targetLayout.GridHeight) pickY = Math.Max(0, shelf.PositionY - 1);
                foreach (var level in shelf.Levels)
                {
                    var placement = level.Placements.FirstOrDefault(p => p.SkuId == item.SkuId);
                    if (placement is not null)
                        locations.Add(new ProductLocationDto(zone?.Id ?? Guid.Empty, zone?.Name ?? "Khu vực chung",
                            shelf.Id, shelf.Code, shelf.Name, level.Id, level.LevelNumber, placement.IsPrimary, pickX, pickY));
                }
            }

            candidates.Add((item.SkuId, item.Quantity, skuCode, productName,
                locations.OrderByDescending(l => l.IsPrimary).ThenBy(l => l.ShelfCode).ThenBy(l => l.LevelNumber).ToList()));
        }

        var detailDto = StoreLayoutMapper.ToDetailDto(targetLayout);
        var routePreview = _pathFindingService.CalculatePickingRoute(detailDto, request.StartCell, candidates);

        return Result<PickingRoutePreviewDto>.Success(routePreview);
    }
}
