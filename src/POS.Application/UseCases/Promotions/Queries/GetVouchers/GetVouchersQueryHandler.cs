using MediatR;
using POS.Application.Abstractions.Auth;
using POS.Application.Abstractions.Persistence;
using POS.Domain.Common;
using POS.Domain.Promotions.Errors;

namespace POS.Application.UseCases.Promotions.Queries.GetVouchers;

public class GetVouchersQueryHandler(
    IVoucherRepository voucherRepository,
    IPromotionRepository promotionRepository,
    IStoreAccessPolicy storeAccessPolicy,
    ICurrentUser currentUser)
    : IRequestHandler<GetVouchersQuery, Result<PagedVoucherList>>
{
    public async Task<Result<PagedVoucherList>> Handle(GetVouchersQuery request, CancellationToken cancellationToken)
    {
        Guid? storeId = null;
        if (request.PromotionId.HasValue)
        {
            var promotion = await promotionRepository.GetByIdAsync(request.PromotionId.Value, cancellationToken);
            if (promotion is null)
            {
                return PromotionErrors.NotFound;
            }
            if (promotion.StoreId != Guid.Empty)
            {
                var storeContext = storeAccessPolicy.EnforceStoreAccess(promotion.StoreId);
                if (storeContext.IsFailure) return storeContext.Error;
            }
        }
        else if (!currentUser.IsChainOwner)
        {
            var storeContext = storeAccessPolicy.EnforceStoreAccess(null);
            if (storeContext.IsFailure) return storeContext.Error;
            storeId = storeContext.Value;
        }

        var (items, totalCount) = request.PromotionId.HasValue
            ? await voucherRepository.GetPagedByPromotionIdAsync(
                request.PromotionId.Value,
                request.Code,
                request.IsActive,
                request.PageNumber,
                request.PageSize,
                cancellationToken)
            : await voucherRepository.GetPagedAsync(
                request.Code,
                request.IsActive,
                request.PageNumber,
                request.PageSize,
                cancellationToken,
                storeId);

        var dtos = items.Select(v => new VoucherDto(
            v.Id,
            v.PromotionId,
            v.Promotion?.Name,
            v.Code,
            v.MaxUses,
            v.UsedCount,
            v.PerCustomerLimit,
            v.ExpiresAt.HasValue ? new DateTimeOffset(DateTime.SpecifyKind(v.ExpiresAt.Value, DateTimeKind.Utc)) : null,
            v.IsActive
        )).ToList();

        return new PagedVoucherList(dtos, totalCount, request.PageNumber, request.PageSize);
    }
}
