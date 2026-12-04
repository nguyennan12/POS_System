using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;
using POS.Domain.Employees;
using POS.Domain.Orders;
using POS.Domain.Orders.Enums;
using POS.Domain.Products;
using POS.Domain.Promotions.Services.Models;
using POS.Domain.Rbac;
using POS.Domain.Stores;
using POS.Infrastructure.Persistence;

namespace POS.Infrastructure.Tests.Support;

// Real PostgreSQL model, including FKs/jsonb, isolated to a fresh schema per test.
internal sealed class PostgresRepositoryFixture : IAsyncDisposable
{
    private readonly string schema = "repository_test_" + Guid.NewGuid().ToString("N");
    private string connection = "";
    public Store Store { get; } = new("Primary");
    public Store OtherStore { get; } = new("Other");
    public Employee Employee { get; private set; } = null!;
    public Shift Shift { get; private set; } = null!;
    public Category Category { get; private set; } = null!;
    public Category OtherCategory { get; private set; } = null!;
    public AppDbContext Db(params IInterceptor[] interceptors) => new(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(connection).AddInterceptors(interceptors).Options);
    public static async Task<PostgresRepositoryFixture> CreateAsync()
    {
        var f = new PostgresRepositoryFixture();
        f.connection = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("POS_TEST_POSTGRES"))
            { SearchPath = f.schema, Pooling = false }.ConnectionString;
        await using var admin = new NpgsqlConnection(f.connection); await admin.OpenAsync();
        await using var create = new NpgsqlCommand($"CREATE SCHEMA \"{f.schema}\"", admin); await create.ExecuteNonQueryAsync();
        try
        {
            await using var db = f.Db(); await db.Database.ExecuteSqlRawAsync(db.Database.GenerateCreateScript());
            var role = new Role("Cashier", true);
            f.Employee = new("Cashier", "repository_cashier", "unused", "unused", role.Id, storeId: f.Store.Id);
            f.Employee.setPinLookUpHash(new string('d', 64));
            var register = new PosRegister(f.Store.Id, "Test register", "TEST-01");
            f.Shift = Shift.Open(f.Store.Id, register.Id, f.Employee.Id, 0);
            f.Category = Category.Create(f.Store.Id, "Drinks");
            f.OtherCategory = Category.Create(f.OtherStore.Id, "Other drinks");
            db.AddRange(f.Store, f.OtherStore, role, f.Employee, register, f.Shift, f.Category, f.OtherCategory);
            await db.SaveChangesAsync(); return f;
        }
        catch { await f.DisposeAsync(); throw; }
    }
    public Sku AddSku(AppDbContext db, string code, string name, decimal price, decimal cost = 0, bool otherStore = false)
    {
        var store = otherStore ? OtherStore.Id : Store.Id;
        var category = otherStore ? OtherCategory.Id : Category.Id;
        var product = new Product(store, category, name, "piece");
        var sku = new Sku(product.Id, store, code, "BAR-" + code, price, cost) { Product = product };
        db.AddRange(product, sku); return sku;
    }
    public Order PaidOrder(AppDbContext db, Sku sku, decimal qty, DateTime paidAt, decimal discount = 0, decimal taxRate = 0)
    {
        var order = Order.CreateDraft(Store.Id, Shift.Id, Employee.Id);
        order.AddOrUpdateItem(sku, qty);
        var subtotal = sku.SellPrice * qty;
        var discounts = discount > 0 ? new List<CartItemDiscountResult> { new(sku.Id, subtotal, discount, subtotal - discount) } : [];
        order.ApplyPromotionEvaluation(new PromotionResult(subtotal, discount, subtotal - discount, [], discounts, []),
            new Dictionary<Guid, decimal> { [sku.Id] = taxRate });
        Assert.True(order.Confirm().IsSuccess);
        order.ProcessPayments([(PaymentMethod.Cash, order.GrandTotal, null)]);
        typeof(Order).GetProperty(nameof(Order.PaidAt))!.SetValue(order, paidAt);
        db.Orders.Add(order); return order;
    }
    public async ValueTask DisposeAsync()
    {
        await using var admin = new NpgsqlConnection(connection); await admin.OpenAsync();
        await using var drop = new NpgsqlCommand($"DROP SCHEMA IF EXISTS \"{schema}\" CASCADE", admin); await drop.ExecuteNonQueryAsync();
    }
}
