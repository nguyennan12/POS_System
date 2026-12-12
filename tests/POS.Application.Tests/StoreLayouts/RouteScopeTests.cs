using NSubstitute;
using POS.Application.Abstractions.Auth;
using POS.Application.Abstractions.Persistence;
using POS.Application.Abstractions.StoreLayouts;
using POS.Application.UseCases.StoreLayouts;
using POS.Application.UseCases.StoreLayouts.Queries.PreviewPickingRoute;
using POS.Domain.Common;
using POS.Domain.Products;
using POS.Domain.StoreLayouts;
namespace POS.Application.Tests.StoreLayouts;

public sealed class RouteScopeTests
{
    [Theory]
    [InlineData(true)] [InlineData(false)]
    public async Task RouteRejectsForeignLayoutOrSkuBeforeReadingLocations(bool foreignLayout)
    {
        var store = Guid.NewGuid(); var foreign = Guid.NewGuid(); var skuId = Guid.NewGuid();
        var layout = StoreLayout.Create(foreignLayout ? foreign : store, 1, "Layout", 4, 4, Guid.NewGuid(), DateTime.UtcNow).Value!;
        var layouts = Substitute.For<IStoreLayoutRepository>();
        layouts.GetByIdAsync(layout.Id, true, Arg.Any<CancellationToken>()).Returns(layout);
        var skus = Substitute.For<ISkuRepository>();
        var product = new Product(foreign, Guid.NewGuid(), "Private product", "piece");
        skus.GetByIdsWithProductAsync(Arg.Any<IEnumerable<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new[] { new Sku(product.Id, foreign, "PRIVATE", "PRIVATE", 10, id: skuId) { Product = product } });
        var placements = Substitute.For<IProductPlacementRepository>();
        var path = Substitute.For<IPathFindingService>(); var stores = Substitute.For<IStoreAccessPolicy>();
        stores.EnforceStoreAccess(null).Returns(Result<Guid>.Success(store));
        var result = await new PreviewPickingRouteQueryHandler(layouts, placements, skus, path, stores)
            .Handle(new([new(skuId, 1)], LayoutId: layout.Id), default);
        Assert.True(result.IsFailure);
        Assert.Equal(foreignLayout ? "STORE_LAYOUT_STORE_MISMATCH" : "SKU_NOT_IN_STORE", result.Error.Code);
        await placements.DidNotReceive().GetLocationsByLayoutAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }
    [Fact]
    public async Task RouteRejectsInvalidItemsBeforeLoadingLayout()
    {
        var layouts = Substitute.For<IStoreLayoutRepository>();
        var handler = new PreviewPickingRouteQueryHandler(layouts, Substitute.For<IProductPlacementRepository>(),
            Substitute.For<ISkuRepository>(), Substitute.For<IPathFindingService>(), Substitute.For<IStoreAccessPolicy>());
        var result = await handler.Handle(new([new(Guid.NewGuid(), 0)]), default);
        Assert.Equal("PICKING_INVALID_ITEMS", result.Error.Code);
        await layouts.DidNotReceive().GetActiveByStoreAsync(Arg.Any<Guid>(), Arg.Any<bool>(), Arg.Any<CancellationToken>());
    }
}
