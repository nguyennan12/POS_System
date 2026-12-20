using POS.Application.Abstractions.Auth;
using POS.Application.Abstractions.Messaging;
using POS.Application.Abstractions.Persistence;
using POS.Application.UseCases.Inventory;
using POS.Domain.Common;

namespace POS.Application.UseCases.Inventory.Stock.Queries.GetStockBatches;

public class GetStockBatchesQueryHandler(
    IStockEntryRepository stockEntryRepository,
    IStoreAccessPolicy storeAccessPolicy,
    ICurrentUser currentUser) : IQueryHandler<GetStockBatchesQuery, PagedStockBatchList>
{
    public async Task<Result<PagedStockBatchList>> Handle(
        GetStockBatchesQuery query,
        CancellationToken cancellationToken)
    {
        if (currentUser.StoreId is null && !currentUser.IsChainOwner)
            return InventoryErrors.StoreRequired;

        Guid? storeId;
        if (query.StoreId.HasValue)
        {
            var access = storeAccessPolicy.EnforceStoreAccess(query.StoreId);
            if (access.IsFailure) return access.Error;
            storeId = access.Value;
        }
        else
        {
            // Chain owner: storeId = null → repository returns all stores
            storeId = currentUser.IsChainOwner ? null : currentUser.StoreId;
        }

        var (items, total) = await stockEntryRepository.GetBatchesAsync(
            storeId, query.SkuId, query.ExpiryBefore, query.PageNumber, query.PageSize, cancellationToken);

        var dtos = items.Select(b => b.ToDto()).ToList();
        return Result<PagedStockBatchList>.Success(
            new PagedStockBatchList(dtos, total, query.PageNumber, query.PageSize));
    }
}
