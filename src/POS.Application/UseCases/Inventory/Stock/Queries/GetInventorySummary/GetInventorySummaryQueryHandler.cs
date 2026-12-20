using POS.Application.Abstractions.Auth;
using POS.Application.Abstractions.Messaging;
using POS.Application.Abstractions.Persistence;
using POS.Application.UseCases.Inventory;
using POS.Domain.Common;

namespace POS.Application.UseCases.Inventory.Stock.Queries.GetInventorySummary;

public class GetInventorySummaryQueryHandler(
    IStockEntryRepository stockEntryRepository,
    IStoreAccessPolicy storeAccessPolicy,
    ICurrentUser currentUser) : IQueryHandler<GetInventorySummaryQuery, PagedStockEntryList>
{
    public async Task<Result<PagedStockEntryList>> Handle(
        GetInventorySummaryQuery query,
        CancellationToken cancellationToken)
    {
        Guid? storeId;
        if (currentUser.IsChainOwner)
        {
            storeId = query.StoreId.HasValue && query.StoreId.Value != Guid.Empty
                ? query.StoreId.Value
                : currentUser.StoreId;
        }
        else
        {
            var storeContext = storeAccessPolicy.EnforceStoreAccess(query.StoreId);
            if (storeContext.IsFailure) return storeContext.Error;
            storeId = storeContext.Value;
        }

        var (items, total) = await stockEntryRepository.GetPagedAsync(
            storeId,
            query.SkuId,
            query.CategoryId,
            query.Search,
            query.PageNumber,
            query.PageSize,
            cancellationToken,
            query.OnlyAlerts);

        var dtos = items.Select(e => e.ToDto()).ToList();
        return new PagedStockEntryList(dtos, total, query.PageNumber, query.PageSize);
    }
}
