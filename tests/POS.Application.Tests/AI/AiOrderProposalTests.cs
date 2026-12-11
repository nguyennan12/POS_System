using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using POS.Application.Abstractions.Auth;
using POS.Application.Abstractions.Persistence;
using POS.Application.UseCases.AI.Orders;
using POS.Application.UseCases.Orders.Services;
using POS.Application.UseCases.Promotions;
using POS.Application.UseCases.Promotions.Services;
using POS.Contracts.V1.AI;
using POS.Domain.AI.Orders;
using POS.Domain.Common;
using POS.Domain.Employees;
using POS.Domain.Inventory.Stock;
using POS.Domain.Orders;
using POS.Domain.Products;
using POS.Domain.Promotions;
using POS.Domain.Promotions.Services.Models;

namespace POS.Application.Tests.AI;

public sealed class AiOrderProposalTests
{
    [Fact]
    public async Task ExactProductName_WinsOverAdditionalVariants()
    {
        skus.GetBySkuCodesAsync(Arg.Any<IEnumerable<string>>(), store, Arg.Any<CancellationToken>())
            .Returns(new Dictionary<string, Sku>());
        var catalog = new List<POS.Application.UseCases.Products.PosCatalogDto>
        {
            new(sku.Id, sku.ProductId, "Coca", "COCA", "123", 100, 1, 0, 10, "lon", sku.Product.CategoryId, "Drinks", null),
            new(Guid.NewGuid(), sku.ProductId, "Coca Zero", "ZERO", "456", 100, 1, 0, 10, "lon", sku.Product.CategoryId, "Drinks", null)
        };
        skus.GetPosCatalogAsync(store, null, "Coca", 1, 20, Arg.Any<CancellationToken>(), true).Returns((catalog, 2));
        var result = await service.PrepareAsync(new([new("Coca", 1)]), default);
        Assert.True(result.IsSuccess);
        Assert.Equal(sku.Id, Assert.Single(result.Value!.Proposal.Items).SkuId);
        await orders.DidNotReceive().AddAsync(Arg.Any<Order>(), Arg.Any<CancellationToken>());
    }
    private readonly IAiOrderProposalRepository proposals = Substitute.For<IAiOrderProposalRepository>();
    private readonly ISkuRepository skus = Substitute.For<ISkuRepository>();
    private readonly IStockEntryRepository stock = Substitute.For<IStockEntryRepository>();
    private readonly IShiftRepository shifts = Substitute.For<IShiftRepository>();
    private readonly IEmployeeRepository employees = Substitute.For<IEmployeeRepository>();
    private readonly IOrderRepository orders = Substitute.For<IOrderRepository>();
    private readonly IUnitOfWork uow = Substitute.For<IUnitOfWork>();
    private readonly IPromotionPreviewService preview = Substitute.For<IPromotionPreviewService>();
    private readonly ICartCalculationService calculation = Substitute.For<ICartCalculationService>();
    private readonly ICurrentUser user = Substitute.For<ICurrentUser>();
    private readonly IStoreAccessPolicy stores = Substitute.For<IStoreAccessPolicy>();
    private readonly IAuditLogRepository audit = Substitute.For<IAuditLogRepository>();
    private readonly IPermissionRepository permissions = Substitute.For<IPermissionRepository>();
    private readonly Guid store = Guid.NewGuid();
    private readonly Employee employee;
    private readonly Shift shift;
    private readonly Sku sku;
    private readonly AiOrderProposalService service;
    private AiOrderProposal? saved;
    public AiOrderProposalTests()
    {
        employee = new Employee("Cashier", "cashier", "unused", "unused", Guid.NewGuid(), storeId: store);
        shift = Shift.Open(store, employee.Id, 0);
        var product = new Product(store, Guid.NewGuid(), "Coca", "lon");
        sku = new Sku(product.Id, store, "COCA", "123", 100) { Product = product };
        user.EmployeeId.Returns(employee.Id); user.StoreId.Returns(store); user.IsAuthenticated.Returns(true);
        stores.EnforceStoreAccess().Returns(Result<Guid>.Success(store));
        employees.GetByIdAsync(employee.Id, Arg.Any<CancellationToken>()).Returns(employee);
        permissions.GetPermissionCodesAsync(employee.RoleId, Arg.Any<CancellationToken>()).Returns(new[] { "orders:create_own" });
        shifts.GetOpenShiftAsync(store, null, Arg.Any<CancellationToken>(), employee.Id).Returns(shift);
        skus.GetByBarcodeWithProductAsync("123", store, Arg.Any<CancellationToken>()).Returns(sku);
        skus.GetByIdWithProductAsync(sku.Id, Arg.Any<CancellationToken>()).Returns(sku);
        skus.GetByIdsWithProductAsync(Arg.Any<IEnumerable<Guid>>(), Arg.Any<CancellationToken>()).Returns(new[] { sku });
        stock.GetBySkuIdsAsync(Arg.Any<IEnumerable<Guid>>(), store, Arg.Any<CancellationToken>()).Returns(new Dictionary<Guid, StockEntry> { [sku.Id] = new(store, sku.Id, 10) });
        preview.PreviewCartAsync(Arg.Any<PromotionPreviewCart>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            var total = call.Arg<PromotionPreviewCart>().Items.Sum(i => i.Quantity) * sku.SellPrice;
            return Result<PromotionPreviewResult>.Success(new(total, 0, 0, total, [], []));
        });
        proposals.When(p => p.Add(Arg.Any<AiOrderProposal>())).Do(call => saved = call.Arg<AiOrderProposal>());
        proposals.GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(_ => saved);
        uow.ExecuteSerializableAsync(Arg.Any<Func<CancellationToken, Task<Result<AiOrderOutcome>>>>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<Func<CancellationToken, Task<Result<AiOrderOutcome>>>>()(call.Arg<CancellationToken>()));
        calculation.RecalculateAsync(Arg.Any<Order>(), null, Arg.Any<CancellationToken>(), false).Returns(call =>
        {
            var o = call.Arg<Order>(); var total = o.Items.Sum(i => i.Qty * i.UnitPrice);
            o.ApplyPromotionEvaluation(new PromotionResult(total, 0, total, [], [], []), new Dictionary<Guid, decimal>());
            return Result.Success();
        });
        orders.When(o => o.AddAsync(Arg.Any<Order>(), Arg.Any<CancellationToken>())).Do(call =>
            orders.GetByIdWithDetailsAsync(call.Arg<Order>().Id, Arg.Any<CancellationToken>()).Returns(call.Arg<Order>()));
        service = new(proposals, skus, stock, shifts, employees, Substitute.For<ICustomerRepository>(), orders,
            preview, calculation, stores, user, uow, audit, NullLogger<AiOrderProposalService>.Instance, permissions);
    }
    private async Task<AiOrderProposalResponse> Prepare(params decimal[] quantities)
    {
        var result = await service.PrepareAsync(new(quantities.Select(q => new AiOrderInput("123", q)).ToArray()), default);
        Assert.True(result.IsSuccess, result.Error.Code); return result.Value!.Proposal;
    }
    [Fact]
    public async Task Prepare_DoesNotCreateOrder_AndConfirmRetryReturnsSameDraft()
    {
        var p = await Prepare(2, 1);
        Assert.Equal("Pending", p.Status); Assert.Equal(300, p.Total);
        await orders.DidNotReceive().AddAsync(Arg.Any<Order>(), Arg.Any<CancellationToken>());
        var first = await service.ExecuteAsync(p.Id, p.Revision, "confirm", null, null, default);
        var second = await service.ExecuteAsync(p.Id, p.Revision, "confirm", null, null, default);
        Assert.True(first.IsSuccess); Assert.Null(first.Value!.ErrorCode);
        Assert.Equal(first.Value.Order!.Id, second.Value!.Order!.Id);
        Assert.Equal("Draft", first.Value.Order.Status);
        Assert.Null(first.Value.Order.CustomerId);
        Assert.Equal(3, Assert.Single(first.Value.Order.Items).Qty);
        await orders.Received(1).AddAsync(Arg.Any<Order>(), Arg.Any<CancellationToken>());
        await stock.DidNotReceive().DeductStockAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<decimal>(), Arg.Any<CancellationToken>());
    }
    [Fact]
    public async Task PriceChange_ReturnsUpdatedRevision_WithoutOrder_ThenAllowsNewConfirmation()
    {
        var p = await Prepare(1);
        sku.Update(sku.SkuCode, sku.Barcode, 150, 0, 0, true, null);
        var changed = await service.ExecuteAsync(p.Id, p.Revision, "confirm", null, null, default);
        Assert.Equal("AI_ORDER_PRICE_CHANGED", changed.Value!.ErrorCode);
        Assert.Equal(150, changed.Value.Proposal.Total); Assert.True(changed.Value.Proposal.Revision > p.Revision);
        await orders.DidNotReceive().AddAsync(Arg.Any<Order>(), Arg.Any<CancellationToken>());
        var confirmed = await service.ExecuteAsync(p.Id, changed.Value.Proposal.Revision, "confirm", null, null, default);
        Assert.NotNull(confirmed.Value!.Order);
    }
    [Fact]
    public async Task DuplicateSkuQuantities_UseCombinedStockRequirement()
    {
        var p = await Prepare(6, 6);
        Assert.Equal("NeedsSelection", p.Status);
        Assert.All(p.Items, i => Assert.Equal("InsufficientStock", i.Resolution));
        var result = await service.ExecuteAsync(p.Id, p.Revision, "confirm", null, null, default);
        Assert.Equal("AI_ORDER_NEEDS_SELECTION", result.Value!.ErrorCode);
        await orders.DidNotReceive().AddAsync(Arg.Any<Order>(), Arg.Any<CancellationToken>());
    }
    [Fact]
    public async Task StockChange_IsPersistedAsNeedsSelection()
    {
        var p = await Prepare(2);
        stock.GetBySkuIdsAsync(Arg.Any<IEnumerable<Guid>>(), store, Arg.Any<CancellationToken>()).Returns(new Dictionary<Guid, StockEntry>());
        var result = await service.ExecuteAsync(p.Id, p.Revision, "confirm", null, null, default);
        Assert.Equal("AI_ORDER_STOCK_CHANGED", result.Value!.ErrorCode);
        Assert.Equal("NeedsSelection", result.Value.Proposal.Status);
        Assert.Equal(0, result.Value.Proposal.Items[0].Stock);
    }
    [Fact]
    public async Task StaleRevision_AndForeignOwner_AreRejected()
    {
        var p = await Prepare(1);
        var stale = await service.ExecuteAsync(p.Id, p.Revision - 1, "confirm", null, null, default);
        Assert.Equal("AI_ORDER_REVISION_CONFLICT", stale.Value!.ErrorCode);
        user.EmployeeId.Returns(Guid.NewGuid());
        var foreign = await service.ExecuteAsync(p.Id, p.Revision, "confirm", null, null, default);
        Assert.Equal("AI_ORDER_NOT_FOUND", foreign.Error.Code);
        await orders.DidNotReceive().AddAsync(Arg.Any<Order>(), Arg.Any<CancellationToken>());
    }
    [Fact]
    public async Task Selection_CannotChooseForeignStoreSku()
    {
        var p = await Prepare(1);
        var foreign = new Sku(Guid.NewGuid(), Guid.NewGuid(), "OTHER", "456", 1) { Product = sku.Product };
        skus.GetByIdWithProductAsync(foreign.Id, Arg.Any<CancellationToken>()).Returns(foreign);
        var selected = await service.ExecuteAsync(p.Id, p.Revision, "select", p.Items[0].Id, foreign.Id, default);
        Assert.Equal("AI_ORDER_INVALID_SELECTION", selected.Error.Code);
    }
    [Fact]
    public async Task ClosedShift_BlocksPrepare_AndConfirm()
    {
        var p = await Prepare(1);
        shifts.GetOpenShiftAsync(store, null, Arg.Any<CancellationToken>(), employee.Id).Returns((Shift?)null);
        Assert.Equal("AI_ORDER_SHIFT_REQUIRED", (await service.PrepareAsync(new([new("123", 1)]), default)).Error.Code);
        Assert.Equal("AI_ORDER_SHIFT_REQUIRED", (await service.ExecuteAsync(p.Id, p.Revision, "confirm", null, null, default)).Error.Code);
    }
    [Fact]
    public async Task MultipleOpenShifts_DoNotChooseAnArbitraryRegister()
    {
        shifts.CountOpenShiftsForEmployeeAsync(store, employee.Id, Arg.Any<CancellationToken>()).Returns(2);
        var result = await service.PrepareAsync(new([new("123", 1)]), default);
        Assert.Equal("AI_ORDER_SHIFT_AMBIGUOUS", result.Error.Code);
        Assert.Null(saved);
    }
    [Fact]
    public async Task ExpiredAndRejectedProposals_CannotCommit()
    {
        var p = await Prepare(1);
        saved!.Expire(DateTime.UtcNow.AddHours(1));
        var expired = await service.ExecuteAsync(p.Id, p.Revision, "confirm", null, null, default);
        Assert.Equal("AI_ORDER_EXPIRED", expired.Value!.ErrorCode);
        p = await Prepare(1);
        var rejected = await service.ExecuteAsync(p.Id, p.Revision, "reject", null, null, default);
        var confirm = await service.ExecuteAsync(p.Id, rejected.Value!.Proposal.Revision, "confirm", null, null, default);
        Assert.Equal("AI_ORDER_INVALID_STATE", confirm.Value!.ErrorCode);
    }
    [Theory]
    [InlineData(0)] [InlineData(-1)] [InlineData(1.0001)] [InlineData(1000001)]
    public async Task InvalidQuantity_CannotCreateProposal(decimal quantity)
    {
        var result = await service.PrepareAsync(new([new("123", quantity)]), default);
        Assert.Equal("AI_ORDER_INVALID_INPUT", result.Error.Code); Assert.Null(saved);
    }
    [Fact]
    public async Task CalculationFailure_DoesNotAddOrderOrCommitProposal()
    {
        var p = await Prepare(1);
        calculation.RecalculateAsync(Arg.Any<Order>(), null, Arg.Any<CancellationToken>(), false)
            .Returns(Result.Failure(new Error("CALCULATION_FAILED")));
        var result = await service.ExecuteAsync(p.Id, p.Revision, "confirm", null, null, default);
        Assert.True(result.IsFailure); Assert.Null(saved!.CommittedOrderId);
        await orders.DidNotReceive().AddAsync(Arg.Any<Order>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RevokedPermission_BlocksConfirmationDespiteExistingProposal()
    {
        var p = await Prepare(1);
        permissions.GetPermissionCodesAsync(employee.RoleId, Arg.Any<CancellationToken>()).Returns(Array.Empty<string>());
        var result = await service.ExecuteAsync(p.Id, p.Revision, "confirm", null, null, default);
        Assert.Equal("AI_ORDER_FORBIDDEN", result.Error.Code);
        await orders.DidNotReceive().AddAsync(Arg.Any<Order>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task PromotionChange_RequiresReviewWithoutSavingOrder()
    {
        var p = await Prepare(1);
        preview.PreviewCartAsync(Arg.Any<PromotionPreviewCart>(), Arg.Any<CancellationToken>())
            .Returns(Result<PromotionPreviewResult>.Success(new(100, 10, 0, 90, [], [])));
        var result = await service.ExecuteAsync(p.Id, p.Revision, "confirm", null, null, default);
        Assert.Equal("AI_ORDER_TOTAL_CHANGED", result.Value!.ErrorCode);
        Assert.Equal(90, result.Value.Proposal.Total);
        await orders.DidNotReceive().AddAsync(Arg.Any<Order>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AmbiguousName_DoesNotPickFirstSku_AndExplicitSelectionResolves()
    {
        skus.GetBySkuCodesAsync(Arg.Any<IEnumerable<string>>(), store, Arg.Any<CancellationToken>()).Returns(new Dictionary<string, Sku>());
        var catalog = new List<POS.Application.UseCases.Products.PosCatalogDto>
        {
            new(sku.Id, sku.ProductId, "Coca 330", "COCA", "123", 100, 1, 0, 10, "lon", sku.Product.CategoryId, "Drinks", null),
            new(Guid.NewGuid(), sku.ProductId, "Coca 500", "COCA500", "456", 150, 1, 0, 10, "lon", sku.Product.CategoryId, "Drinks", null)
        };
        skus.GetPosCatalogAsync(store, null, "Coca", 1, 20, Arg.Any<CancellationToken>(), true).Returns((catalog, 2));
        var prepared = await service.PrepareAsync(new([new("Coca", 1)]), default);
        var p = prepared.Value!.Proposal;
        Assert.Equal("NeedsSelection", p.Status); Assert.Null(p.Items[0].SkuId); Assert.Equal(2, p.Items[0].Candidates.Count);
        var selected = await service.ExecuteAsync(p.Id, p.Revision, "select", p.Items[0].Id, sku.Id, default);
        Assert.Equal("Pending", selected.Value!.Proposal.Status);
        Assert.True(selected.Value.Proposal.Revision > p.Revision);
        await orders.DidNotReceive().AddAsync(Arg.Any<Order>(), Arg.Any<CancellationToken>());
    }
}
