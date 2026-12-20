using POS.Application.Abstractions.Auth;
using POS.Application.Abstractions.Caching;
using POS.Application.Abstractions.Messaging;
using POS.Application.Abstractions.Persistence;
using POS.Domain.Products;
using POS.Domain.Common;

namespace POS.Application.UseCases.Products.Commands.CreateUnitConversion;

public class CreateUnitConversionCommandHandler : ICommandHandler<CreateUnitConversionCommand, UnitConversionDto>
{
    private readonly ISkuRepository _skuRepository;
    private readonly IUnitConversionRepository _unitConversionRepository;
    private readonly ICacheService _cacheService;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IStoreAccessPolicy _storeAccessPolicy;

    public CreateUnitConversionCommandHandler(
        ISkuRepository skuRepository,
        IUnitConversionRepository unitConversionRepository,
        ICacheService cacheService,
        IUnitOfWork unitOfWork,
        IStoreAccessPolicy storeAccessPolicy)
    {
        _skuRepository = skuRepository;
        _unitConversionRepository = unitConversionRepository;
        _cacheService = cacheService;
        _unitOfWork = unitOfWork;
        _storeAccessPolicy = storeAccessPolicy;
    }

    public async Task<Result<UnitConversionDto>> Handle(CreateUnitConversionCommand request, CancellationToken cancellationToken)
    {
        if (request.ConversionFactor <= 0)
        {
            return Result<UnitConversionDto>.Failure(new Error("ConversionFactor", "Conversion factor must be greater than 0."));
        }

        if (request.SellPrice < 0)
        {
            return Result<UnitConversionDto>.Failure(ProductErrors.InvalidPrice);
        }

        var sku = await _skuRepository.GetByIdWithProductAsync(request.SkuId, cancellationToken);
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

        // Prevent duplicate (SkuId, UnitName) within the same SKU
        if (!await _unitConversionRepository.IsUnitNameUniqueAsync(request.SkuId, trimmedUnitName, null, cancellationToken))
        {
            return Result<UnitConversionDto>.Failure(ProductErrors.UnitConversionDuplicate(trimmedUnitName));
        }

        var unitConversion = new UnitConversion(
            request.SkuId,
            trimmedUnitName,
            request.ConversionFactor,
            request.SellPrice
        );

        await _unitConversionRepository.AddAsync(unitConversion, cancellationToken);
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
