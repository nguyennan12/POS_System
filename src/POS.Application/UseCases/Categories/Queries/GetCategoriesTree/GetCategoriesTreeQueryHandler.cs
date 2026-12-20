using POS.Application.Abstractions.Auth;
using POS.Application.Abstractions.Messaging;
using POS.Application.Abstractions.Persistence;
using POS.Application.UseCases.Categories.Dtos;
using POS.Application.UseCases.Categories.Errors;
using POS.Domain.Common;
using POS.Domain.Products;

namespace POS.Application.UseCases.Categories.Queries.GetCategoriesTree;

internal sealed class GetCategoriesTreeQueryHandler : IQueryHandler<GetCategoriesTreeQuery, List<CategoryDto>>
{
    private readonly ICategoryRepository _categoryRepository;
    private readonly IStoreAccessPolicy _storeAccessPolicy;

    public GetCategoriesTreeQueryHandler(
        ICategoryRepository categoryRepository,
        IStoreAccessPolicy storeAccessPolicy)
    {
        _categoryRepository = categoryRepository;
        _storeAccessPolicy = storeAccessPolicy;
    }

    public async Task<Result<List<CategoryDto>>> Handle(GetCategoriesTreeQuery request, CancellationToken cancellationToken)
    {
        var storeContext = _storeAccessPolicy.EnforceStoreAccess(request.StoreId);
        if (storeContext.IsFailure) return storeContext.Error;

        var categories = await _categoryRepository.GetAllByStoreIdAsync(storeContext.Value, cancellationToken);

        var visited = new HashSet<Guid>();
        var responseList = BuildTree(categories, null, visited);
        
        return responseList;
    }

    private List<CategoryDto> BuildTree(List<Category> allCategories, Guid? parentId, HashSet<Guid> visited)
    {
        return allCategories
            .Where(c => c.ParentId == parentId && visited.Add(c.Id))
            .OrderBy(c => c.DisplayOrder)
            .Select(c => new CategoryDto(
                c.Id,
                c.ParentId,
                c.Name,
                c.DisplayOrder,
                c.ImageUrl,
                c.IsVisible,
                c.CreatedAt,
                BuildTree(allCategories, c.Id, visited)
            ))
            .ToList();
    }
}
