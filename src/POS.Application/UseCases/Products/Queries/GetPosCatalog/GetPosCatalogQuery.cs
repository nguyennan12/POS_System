using POS.Application.Abstractions.Auth;
using POS.Application.Abstractions.Messaging;

namespace POS.Application.UseCases.Products.Queries.GetPosCatalog;

public record GetPosCatalogQuery(
    Guid? CategoryId,
    string? Search,
    int PageNumber,
    int PageSize,
    Guid? StoreId = null,
    bool MatchVietnameseWithoutAccents = false
) : IQuery<PagedPosCatalogList>, IRequirePermission
{
    public string RequiredPermission => "products:read";
}
