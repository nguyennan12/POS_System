using FluentAssertions;
using POS.Domain.Inventory.Enums;
using POS.Domain.Inventory.StockTake;
using POS.Infrastructure.Persistence.Repositories;
using POS.Infrastructure.Tests.Stores;
using POS.Infrastructure.Tests.Support;

namespace POS.Infrastructure.Tests.Repositories;

public sealed class StockTakeRepositoryTests
{
    [PostgresFact]
    public async Task AddAsync_And_GetByIdWithItemsAsync_ShouldPersistAndRetrieveStockTake()
    {
        await using var f = await PostgresRepositoryFixture.CreateAsync();
        await using var db = f.Db();
        var sku = f.AddSku(db, "TD-01", "Trà Đào", 25000);
        var stockTake = StockTake.Create(f.Store.Id, f.Employee.Id, "Kiểm kê đầu kỳ");
        stockTake.UpdateItem(sku.Id, 50, 45, "Dư 5 ly");
        var repo = new StockTakeRepository(db);
        await repo.AddAsync(stockTake); await db.SaveChangesAsync(); db.ChangeTracker.Clear();
        var found = await repo.GetByIdWithItemsAsync(stockTake.Id);
        found.Should().NotBeNull(); found!.StoreId.Should().Be(f.Store.Id); found.Status.Should().Be(StockTakeStatus.Draft);
        var item = found.Items.Should().ContainSingle().Subject;
        item.SkuId.Should().Be(sku.Id); item.ActualQty.Should().Be(50); item.SystemQty.Should().Be(45); item.DiffQty.Should().Be(5);
        item.Sku.Product.Name.Should().Be("Trà Đào");
    }
    [PostgresFact]
    public async Task GetPagedAsync_ShouldFilterByStoreAndStatus()
    {
        await using var f = await PostgresRepositoryFixture.CreateAsync();
        await using var db = f.Db();
        var sku = f.AddSku(db, "A", "Primary", 100);
        var otherSku = f.AddSku(db, "B", "Other", 100, otherStore: true);
        var draft = StockTake.Create(f.Store.Id, f.Employee.Id); draft.UpdateItem(sku.Id, 10, 10);
        var pending = StockTake.Create(f.Store.Id, f.Employee.Id); pending.UpdateItem(sku.Id, 5, 5); pending.Submit();
        var other = StockTake.Create(f.OtherStore.Id, f.Employee.Id); other.UpdateItem(otherSku.Id, 2, 2); other.Submit();
        db.StockTakes.AddRange(draft, pending, other); await db.SaveChangesAsync(); db.ChangeTracker.Clear();
        var (items, total) = await new StockTakeRepository(db).GetPagedAsync(f.Store.Id, "Pending", null, null, 1, 10);
        total.Should().Be(1); items.Should().ContainSingle().Which.Id.Should().Be(pending.Id);
    }
}
