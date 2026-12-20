using POS.Application.Abstractions.Auth;
using POS.Application.Abstractions.Caching;
using POS.Application.Abstractions.Messaging;
using POS.Application.Abstractions.Persistence;
using POS.Domain.Common;
using POS.Domain.Products.Enums;

namespace POS.Application.UseCases.Products.Commands.UpdateProduct;

public class UpdateProductCommandHandler : ICommandHandler<UpdateProductCommand, Guid>
{
    private readonly IProductRepository _productRepository;
    private readonly ICategoryRepository _categoryRepository;
    private readonly ICacheService _cacheService;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IStoreAccessPolicy _storeAccessPolicy;

    public UpdateProductCommandHandler(
        IProductRepository productRepository,
        ICategoryRepository categoryRepository,
        ICacheService cacheService,
        IUnitOfWork unitOfWork,
        IStoreAccessPolicy storeAccessPolicy)
    {
        _productRepository = productRepository;
        _categoryRepository = categoryRepository;
        _cacheService = cacheService;
        _unitOfWork = unitOfWork;
        _storeAccessPolicy = storeAccessPolicy;
    }

    public async Task<Result<Guid>> Handle(UpdateProductCommand request, CancellationToken cancellationToken)
    {
        var product = await _productRepository.GetByIdWithSkusByIdAsync(request.Id, cancellationToken);
        if (product == null)
        {
            return Result<Guid>.Failure(ProductErrors.ProductNotFound(request.Id));
        }

        var storeContext = _storeAccessPolicy.EnforceStoreAccess(product.StoreId);
        if (storeContext.IsFailure) return storeContext.Error;
        var storeId = storeContext.Value;

        // Validate CategoryId belongs to this store
        if (product.CategoryId != request.CategoryId)
        {
            var category = await _categoryRepository.GetByIdAsync(request.CategoryId, cancellationToken);
            if (category is null || category.StoreId != storeId)
            {
                return Result<Guid>.Failure(ProductErrors.CategoryNotFound(request.CategoryId));
            }
        }

        if (!Enum.TryParse<ProductStatus>(request.Status, true, out var parsedStatus) ||
            !Enum.IsDefined(parsedStatus))
        {
            return Result<Guid>.Failure(ProductErrors.InvalidStatus);
        }

        product.Update(
            request.CategoryId,
            request.Name,
            request.BaseUnit,
            request.Description,
            request.Brand,
            request.ImageUrl,
            parsedStatus
        );

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        // Xóa cache quét barcode của tất cả SKU thuộc sản phẩm này
        if (product.Skus is { Count: > 0 })
        {
            var keys = product.Skus
                .Where(s => !string.IsNullOrWhiteSpace(s.Barcode))
                .Select(s => $"sku:barcode:{storeId}:{s.Barcode}")
                .ToArray();
            if (keys.Length > 0)
            {
                await _cacheService.RemoveRangeAsync(keys, cancellationToken);
            }
        }

        return product.Id;
    }
}
