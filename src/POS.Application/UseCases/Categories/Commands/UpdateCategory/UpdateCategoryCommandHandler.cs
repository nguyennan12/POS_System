using POS.Application.Abstractions.Auth;
using POS.Application.Abstractions.Messaging;
using POS.Application.Abstractions.Persistence;
using POS.Application.UseCases.Categories.Dtos;
using POS.Domain.Common;
using POS.Application.UseCases.Categories.Errors;

namespace POS.Application.UseCases.Categories.Commands.UpdateCategory;

public sealed class UpdateCategoryCommandHandler : ICommandHandler<UpdateCategoryCommand, CategoryDto>
{
    private readonly ICategoryRepository _categoryRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IStoreAccessPolicy _storeAccessPolicy;

    public UpdateCategoryCommandHandler(
        ICategoryRepository categoryRepository,
        IUnitOfWork unitOfWork,
        IStoreAccessPolicy storeAccessPolicy)
    {
        _categoryRepository = categoryRepository;
        _unitOfWork = unitOfWork;
        _storeAccessPolicy = storeAccessPolicy;
    }

    public async Task<Result<CategoryDto>> Handle(UpdateCategoryCommand request, CancellationToken cancellationToken)
    {
        var category = await _categoryRepository.GetByIdAsync(request.Id, cancellationToken);
        if (category is null)
        {
            return Result<CategoryDto>.Failure(CategoryErrors.NotFound);
        }

        var storeContext = _storeAccessPolicy.EnforceStoreAccess(category.StoreId);
        if (storeContext.IsFailure) return storeContext.Error;

        if (request.ParentId.HasValue)
        {
            if (request.ParentId.Value == request.Id)
            {
                return Result<CategoryDto>.Failure(new Error(ErrorType.Validation, "Category.InvalidParent", "Danh mục không thể tự làm danh mục cha của chính nó."));
            }

            var parent = await _categoryRepository.GetByIdAsync(request.ParentId.Value, cancellationToken);
            if (parent is null || parent.StoreId != category.StoreId)
            {
                return Result<CategoryDto>.Failure(CategoryErrors.NotFound);
            }

            // Kiểm tra vòng lặp gián tiếp (A -> B -> ... -> A)
            var storeCategories = await _categoryRepository.GetAllByStoreIdAsync(category.StoreId, cancellationToken);
            var parentById = storeCategories.ToDictionary(c => c.Id, c => c.ParentId);
            var visited = new HashSet<Guid> { request.Id };
            Guid? cursor = request.ParentId;
            while (cursor.HasValue)
            {
                if (!visited.Add(cursor.Value))
                {
                    return Result<CategoryDto>.Failure(new Error(ErrorType.Validation, "Category.CircularParent", "Không thể chọn danh mục con/cháu làm danh mục cha (tạo vòng lặp)."));
                }
                cursor = parentById.TryGetValue(cursor.Value, out var nextParent) ? nextParent : null;
            }
        }

        category.Update(
            request.Name,
            request.ParentId,
            request.DisplayOrder,
            request.ImageUrl,
            request.IsVisible);

        _categoryRepository.Update(category);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return new CategoryDto(
            category.Id,
            category.ParentId,
            category.Name,
            category.DisplayOrder,
            category.ImageUrl,
            category.IsVisible,
            category.CreatedAt,
            null);
    }
}
