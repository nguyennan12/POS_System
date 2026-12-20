using POS.Application.Abstractions.Auth;
using POS.Application.Abstractions.Caching;
using POS.Application.Abstractions.Messaging;
using POS.Application.Abstractions.Persistence;
using POS.Domain.Common;

namespace POS.Application.UseCases.Products.Commands.UpdateUnitConversion;

public class UpdateUnitConversionCommandHandler : ICommandHandler<UpdateUnitConversionCommand, UnitConversionDto>
{
    private readonly IUnitConversionRepository _unitConversionRepository;
    private readonly ISkuRepository _skuRepository;
    private readonly ICacheService _cacheService;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IStoreAccessPolicy _storeAccessPolicy;

    public UpdateUnitConversionCommandHandler(
        IUnitConversionRepository unitConversionRepository,
        ISkuRepository skuRepository,
        ICacheService cacheService,
        IUnitOfWork unitOfWork,
        IStoreAccessPolicy storeAccessPolicy)
    {
        _unitConversionRepository = unitConversionRepository;
        _skuRepository = skuRepository;
        _cacheService = cacheService;
        _unitOfWork = unitOfWork;
        _storeAccessPolicy = storeAccessPolicy;
    }

    public async Task<Result<UnitConversionDto>> Handle(UpdateUnitConversionCommand request, CancellationToken cancellationToken)
    {
        if (request.ConversionFactor <= 0)
        {
            return Result<UnitConversionDto>.Failure(new Error("ConversionFactor", "Conversion factor must be greater than 0."));
        }

        if (request.SellPrice < 0)
        {
            return Result<UnitConversionDto>.Failure(ProductErrors.InvalidPrice);
        }

        var unitConversion = await _unitConversionRepository.GetByIdAsync(request.Id, cancellationToken);
        if (unitConversion == null)
        {
            return Result<UnitConversionDto>.Failure(new Error("UnitConversion.NotFound", "Unit conversion not found."));
        }

        if (request.SkuId.HasValue && unitConversion.SkuId != request.SkuId.Value)
        {
            return Result<UnitConversionDto>.Failure(new Error("UnitConversion.NotFound", "Unit conversion not found for this SKU."));
        }

        var sku = await _skuRepository.GetByIdWithProductAsync(unitConversion.SkuId, cancellationToken);
        if (sku == null)
        {
            return Result<UnitConversionDto>.Failure(new Error("Sku.NotFound", "SKU not found."));
        }

        var storeContext = _storeAccessPolicy.EnforceStoreAccess(sku.StoreId);
        if (storeContext.IsFailure) return storeContext.Error;

        var trimmedUnitName = request.UnitName.Trim();
        if (sku.Product != null && string.Equals(trimmedUnitName, sku.Product.BaseUnit.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return Result<UnitConversionDto>.Failure(ProductErrors.UnitConversionMatchesBaseUnit(trimmedUnitName));
        }

        // Prevent duplicate (SkuId, UnitName) — exclude self from uniqueness check
        if (!await _unitConversionRepository.IsUnitNameUniqueAsync(unitConversion.SkuId, trimmedUnitName, request.Id, cancellationToken))
        {
            return Result<UnitConversionDto>.Failure(ProductErrors.UnitConversionDuplicate(trimmedUnitName));
        }

        unitConversion.Update(
            trimmedUnitName,
            request.ConversionFactor,
            request.SellPrice
        );

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        if (!string.IsNullOrWhiteSpace(sku.Barcode))
        {
            await _cacheService.RemoveAsync($"sku:barcode:{sku.StoreId}:{sku.Barcode}", cancellationToken);
        }

        return new UnitConversionDto(
            unitConversion.Id,
            unitConversion.SkuId,
            unitConversion.UnitName,
            unitConversion.ConversionFactor,
            unitConversion.SellPrice
        );
    }
}
