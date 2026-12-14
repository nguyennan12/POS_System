using POS.Application.Abstractions.Auth;
using POS.Application.Abstractions.Messaging;
using POS.Application.Abstractions.Persistence;
using POS.Domain.Common;

namespace POS.Application.UseCases.Products.Queries.GetPriceListsBySku;

internal sealed class GetPriceListsBySkuQueryHandler(
    ISkuRepository skuRepository,
    IPriceListRepository priceListRepository,
    ICurrentUser currentUser) : IQueryHandler<GetPriceListsBySkuQuery, IReadOnlyList<PriceListDto>>
{
    public async Task<Result<IReadOnlyList<PriceListDto>>> Handle(
        GetPriceListsBySkuQuery query,
        CancellationToken cancellationToken)
    {
        var sku = await skuRepository.GetByIdWithProductAsync(query.SkuId, cancellationToken);
        if (sku is null)
            return ProductErrors.SkuNotFound(query.SkuId);

        if (currentUser.StoreId is { } userStore && sku.StoreId != userStore)
            return ProductErrors.SkuNotFound(query.SkuId);

        var storeId = currentUser.StoreId ?? sku.StoreId;
        var items = await priceListRepository.GetBySkuIdAsync(query.SkuId, storeId, cancellationToken);

        IReadOnlyList<PriceListDto> result = items
            .Select(p => new PriceListDto(
                p.Id,
                p.StoreId,
                p.SkuId,
                p.Price,
                p.ValidFrom,
                p.ValidTo,
                p.CustomerGroup,
                p.CreatedBy,
                p.CreatedAt))
            .ToList();

        return Result<IReadOnlyList<PriceListDto>>.Success(result);
    }
}
