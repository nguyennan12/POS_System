using POS.Application.Abstractions.Auth;
using POS.Application.Abstractions.Messaging;
using POS.Application.Abstractions.Persistence;
using POS.Domain.Common;

namespace POS.Application.UseCases.Products.Queries.GetPosCatalog;

internal sealed class GetPosCatalogQueryHandler(
    ISkuRepository skuRepository,
    IStoreAccessPolicy storeAccessPolicy) : IQueryHandler<GetPosCatalogQuery, PagedPosCatalogList>
{
    public async Task<Result<PagedPosCatalogList>> Handle(
        GetPosCatalogQuery query,
        CancellationToken cancellationToken)
    {
        var storeContext = storeAccessPolicy.EnforceStoreAccess(query.StoreId);
        if (storeContext.IsFailure) return storeContext.Error;

        var pageNumber = Math.Max(1, query.PageNumber);
        var pageSize = Math.Min(200, Math.Max(1, query.PageSize));

        var (items, total) = await skuRepository.GetPosCatalogAsync(
            storeContext.Value,
            query.CategoryId,
            query.Search,
            pageNumber,
            pageSize,
            cancellationToken,
            query.MatchVietnameseWithoutAccents);

        return new PagedPosCatalogList(items, total, pageNumber, pageSize);
    }
}
