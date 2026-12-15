using POS.Application.Abstractions.Auth;
using POS.Application.Abstractions.Messaging;

namespace POS.Application.UseCases.Products.Queries.GetPriceListsBySku;

public record GetPriceListsBySkuQuery(Guid SkuId) : IQuery<IReadOnlyList<PriceListDto>>, IRequirePermission
{
    public string RequiredPermission => "skus:read";
}
