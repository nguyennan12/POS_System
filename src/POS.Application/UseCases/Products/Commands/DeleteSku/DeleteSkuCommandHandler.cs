using POS.Application.Abstractions.Auth;
using POS.Application.Abstractions.Caching;
using POS.Application.Abstractions.Messaging;
using POS.Application.Abstractions.Persistence;
using POS.Domain.Common;

namespace POS.Application.UseCases.Products.Commands.DeleteSku;

public class DeleteSkuCommandHandler : ICommandHandler<DeleteSkuCommand>
{
    private readonly ISkuRepository _skuRepository;
    private readonly ICacheService _cacheService;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IStoreAccessPolicy _storeAccessPolicy;

    public DeleteSkuCommandHandler(
        ISkuRepository skuRepository,
        ICacheService cacheService,
        IUnitOfWork unitOfWork,
        IStoreAccessPolicy storeAccessPolicy)
    {
        _skuRepository = skuRepository;
        _cacheService = cacheService;
        _unitOfWork = unitOfWork;
        _storeAccessPolicy = storeAccessPolicy;
    }

    public async Task<Result> Handle(DeleteSkuCommand request, CancellationToken cancellationToken)
    {
        var sku = await _skuRepository.GetByIdWithProductAsync(request.SkuId, cancellationToken);
        if (sku is null)
            return Result.Failure(ProductErrors.SkuNotFound(request.SkuId));

        var storeContext = _storeAccessPolicy.EnforceStoreAccess(sku.StoreId);
        if (storeContext.IsFailure) return storeContext.Error;

        if (await _skuRepository.HasReferencesAsync(sku.Id, cancellationToken))
            return Result.Failure(ProductErrors.SkuInUse);

        var barcode = sku.Barcode;
        var storeId = sku.StoreId;

        _skuRepository.Remove(sku);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        if (!string.IsNullOrWhiteSpace(barcode))
        {
            await _cacheService.RemoveAsync($"sku:barcode:{storeId}:{barcode}", cancellationToken);
        }

        return Result.Success();
    }
}
