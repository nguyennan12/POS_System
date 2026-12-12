using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using NSubstitute;
using POS.Application.Abstractions.Auth;
using POS.Application.UseCases.AI.Orders;
using POS.Application.UseCases.Orders.Commands.SetDraftOrderItem;
using POS.Application.UseCases.Orders.Services;
using POS.Application.UseCases.Promotions.Services;
using POS.Contracts.V1.AI;
using POS.Domain.AI.Orders;
using POS.Domain.Employees;
using POS.Domain.Inventory.Stock;
using POS.Domain.Orders;
using POS.Domain.Products;
using POS.Domain.Promotions.Services;
using POS.Domain.Rbac;
using POS.Domain.Stores;
using POS.Infrastructure.Persistence;
using POS.Infrastructure.Persistence.Repositories;
using POS.Infrastructure.Tests.Stores;
namespace POS.Infrastructure.Tests.AI;

public sealed class AiOrderPersistenceTests
{
    [PostgresFact]
    public async Task ExactNameIsResolvedBeforePartialVariants_WithoutCreatingOrderOrChangingStock()
    {
        await using var f = await Database.CreateAsync();
        await using var db = f.Db();
        var sku = await db.Skus.Include(s => s.Product).SingleAsync();
        var name = "Nước giải khát Coca Cola chai 1.5lít";
        sku.Product.Update(sku.Product.CategoryId, name, "chai", null, null, null, sku.Product.Status);
        var alternative = new Product(sku.StoreId, sku.Product.CategoryId,
            "Nước giải khát Coca-Cola Zero chai nhựa 1,5lít", "chai");
        db.AddRange(alternative, new Sku(alternative.Id, sku.StoreId, "ZERO", "ZERO-123", 100));
        await db.SaveChangesAsync();
        var result = await f.Service(db).PrepareAsync(new([new(name, 2)]), default);
        Assert.True(result.IsSuccess);
        var item = Assert.Single(result.Value!.Proposal.Items);
        Assert.Equal(sku.Id, item.SkuId);Assert.Equal("Resolved", item.Resolution);Assert.Equal(2, item.Quantity);
        await using var verify = f.Db();
        Assert.Empty(await verify.Orders.ToListAsync());
        Assert.Equal(10, await verify.StockEntries.Select(e => e.QtyOnHand).SingleAsync());
    }
    [PostgresFact]
    public async Task ConcurrentConfirmation_AndRetry_CreateExactlyOneDraft_WithUnchangedStock()
    {
        await using var f = await Database.CreateAsync();
        var proposal = await f.PrepareAsync();
        await using var first = f.Db(); await using var second = f.Db();
        var results = await Task.WhenAll(f.Service(first).ExecuteAsync(proposal.Id, proposal.Revision, "confirm", null, null, default),
            f.Service(second).ExecuteAsync(proposal.Id, proposal.Revision, "confirm", null, null, default));
        Assert.All(results, r => { Assert.True(r.IsSuccess, r.Error.Code); Assert.NotNull(r.Value!.Order); });
        Assert.Equal(results[0].Value!.Order!.Id, results[1].Value!.Order!.Id);
        await using var retryDb = f.Db();
        var retry = await f.Service(retryDb).ExecuteAsync(proposal.Id, proposal.Revision, "confirm", null, null, default);
        Assert.True(retry.IsSuccess, retry.Error.Code);
        await using var verify = f.Db();
        var order = Assert.Single(await verify.Orders.Include(o => o.Items).ToListAsync());
        Assert.Equal(order.Id, retry.Value!.Order!.Id); Assert.Equal(3, Assert.Single(order.Items).Qty);
        Assert.Equal(300, order.GrandTotal); Assert.Equal("Draft", order.Status.ToString());
        Assert.Equal(10, (await verify.StockEntries.SingleAsync()).QtyOnHand);
        Assert.Equal(order.Id, (await verify.AiOrderProposals.SingleAsync()).CommittedOrderId);
        Assert.Single(await verify.AuditLogs.Where(a => a.Action == "AiOrderConfirmed").ToListAsync());
    }
    [PostgresFact]
    public async Task FailedCommit_RollsBackOrderAndProposal_AndCanRetry()
    {
        await using var f = await Database.CreateAsync();
        var proposal = await f.PrepareAsync();
        await using (var failing = f.Db(new FailOrderSave()))
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                f.Service(failing).ExecuteAsync(proposal.Id, proposal.Revision, "confirm", null, null, default));
        await using (var verify = f.Db())
        {
            Assert.Empty(await verify.Orders.ToListAsync());
            var p = await verify.AiOrderProposals.SingleAsync();
            Assert.Null(p.CommittedOrderId); Assert.Equal(AiOrderProposalStatus.Pending, p.Status);
        }
        await using var retry = f.Db();
        var result = await f.Service(retry).ExecuteAsync(proposal.Id, proposal.Revision, "confirm", null, null, default);
        Assert.NotNull(result.Value!.Order);
    }
    [PostgresFact]
    public async Task SetAndRemoveDraftItems_UseAbsoluteQuantity_AndPreserveProposalOrder()
    {
        await using var f = await Database.CreateAsync();
        await using (var seed = f.Db())
        {
            seed.Promotions.Add(new POS.Domain.Promotions.Promotion(f.User.StoreId!.Value, "Cart discount",
                POS.Domain.Promotions.Enums.PromotionType.CartFixed, 10, validFrom: DateTime.UtcNow.AddDays(-1), createdBy: f.User.EmployeeId!.Value));
            await seed.SaveChangesAsync();
        }
        var p = await f.PrepareAsync();
        Guid orderId;
        await using (var db = f.Db())
            orderId = (await f.Service(db).ExecuteAsync(p.Id, p.Revision, "confirm", null, null, default)).Value!.Order!.Id;
        foreach (var quantity in new[] { 4m, 4m, 0m })
        {
            await using var db = f.Db();
            var handler = new SetDraftOrderItemCommandHandler(new OrderRepository(db), new SkuRepository(db),
                new ShiftRepository(db), new EmployeeRepository(db), new StockEntryRepository(db),
                new VoucherRepository(db), f.Calculation(db), f.User, f.StoreAccess, new UnitOfWork(db));
            var result = await handler.Handle(new(orderId, f.SkuId, quantity), default);
            Assert.True(result.IsSuccess, result.Error.Code);
            Assert.Equal(quantity, result.Value!.Items.Sum(i => i.Qty));
            Assert.Equal(quantity == 0 ? 0 : 10, result.Value.DiscountTotal);
        }
        await using var verify = f.Db();
        Assert.Single(await verify.Orders.ToListAsync());
        Assert.Equal(orderId, (await verify.AiOrderProposals.SingleAsync()).CommittedOrderId);
        Assert.Equal(10, (await verify.StockEntries.SingleAsync()).QtyOnHand);
    }
    private sealed class FailOrderSave : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData e,
            InterceptionResult<int> result, CancellationToken ct = default)
        {
            if (e.Context!.ChangeTracker.Entries<Order>().Any(x => x.State == EntityState.Added))
                throw new InvalidOperationException("Injected order save failure");
            return ValueTask.FromResult(result);
        }
    }
    private sealed class Database : IAsyncDisposable
    {
        private readonly string schema = "ai_order_test_" + Guid.NewGuid().ToString("N");
        private string connection = "";
        public ICurrentUser User { get; } = Substitute.For<ICurrentUser>();
        public IStoreAccessPolicy StoreAccess { get; } = Substitute.For<IStoreAccessPolicy>();
        public Guid SkuId { get; private set; }
        public AppDbContext Db(params IInterceptor[] interceptors) => new(new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(connection).AddInterceptors(interceptors).Options);
        public static async Task<Database> CreateAsync()
        {
            var f = new Database();
            f.connection = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("POS_TEST_POSTGRES"))
                { SearchPath = f.schema, Pooling = false }.ConnectionString;
            await using var admin = new NpgsqlConnection(f.connection); await admin.OpenAsync();
            await using var create = new NpgsqlCommand($"CREATE SCHEMA \"{f.schema}\"", admin); await create.ExecuteNonQueryAsync();
            try
            {
                await using var db = f.Db(); await db.Database.ExecuteSqlRawAsync(db.Database.GenerateCreateScript());
                var store = new Store("Test store"); var role = new Role("Cashier", true);
                var employee = new Employee("Cashier", "test_cashier", "unused", "unused", role.Id, storeId: store.Id);
                employee.setPinLookUpHash(new string('b', 64));
                var register = new PosRegister(store.Id, "Test", "TEST-01");
                var shift = Shift.Open(store.Id, register.Id, employee.Id, 0);
                var category = Category.Create(store.Id, "Drinks");
                var product = new Product(store.Id, category.Id, "Coca", "can");
                var sku = new Sku(product.Id, store.Id, "COCA", "123456", 100) { Product = product };
                f.SkuId = sku.Id;
                db.AddRange(store, role, employee, register, shift, category, product, sku, new StockEntry(store.Id, sku.Id, 10));
                await db.SaveChangesAsync();
                f.User.EmployeeId.Returns(employee.Id); f.User.StoreId.Returns(store.Id); f.User.IsAuthenticated.Returns(true);
                f.StoreAccess.EnforceStoreAccess().Returns(POS.Domain.Common.Result<Guid>.Success(store.Id));
                return f;
            }
            catch { await f.DisposeAsync(); throw; }
        }
        public CartCalculationService Calculation(AppDbContext db) => new(new SkuRepository(db), new PromotionRepository(db),
            new VoucherRepository(db), new CustomerRepository(db), new PromotionEngine());
        public AiOrderProposalService Service(AppDbContext db)
        {
            var skus = new SkuRepository(db); var orders = new OrderRepository(db); var customers = new CustomerRepository(db);
            var preview = new PromotionPreviewService(User, StoreAccess, orders, skus, new PromotionRepository(db),
                new VoucherRepository(db), customers, new PromotionEngine(), NullLogger<PromotionPreviewService>.Instance);
            return new(new AiOrderProposalRepository(db), skus, new StockEntryRepository(db), new ShiftRepository(db),
                new EmployeeRepository(db), customers, orders, preview, Calculation(db), StoreAccess, User,
                new UnitOfWork(db), new AuditLogRepository(db), NullLogger<AiOrderProposalService>.Instance, Permissions());
        }
        private static POS.Application.Abstractions.Persistence.IPermissionRepository Permissions()
        {
            var permissions = Substitute.For<POS.Application.Abstractions.Persistence.IPermissionRepository>();
            permissions.GetPermissionCodesAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(new[] { "orders:create_own" });
            return permissions;
        }
        public async Task<AiOrderProposalResponse> PrepareAsync()
        {
            await using var db = Db(); var result = await Service(db).PrepareAsync(new([new("123456", 2), new("123456", 1)]), default);
            Assert.True(result.IsSuccess, result.Error.Code); return result.Value!.Proposal;
        }
        public async ValueTask DisposeAsync()
        {
            await using var admin = new NpgsqlConnection(connection); await admin.OpenAsync();
            await using var drop = new NpgsqlCommand($"DROP SCHEMA IF EXISTS \"{schema}\" CASCADE", admin); await drop.ExecuteNonQueryAsync();
        }
    }
}
