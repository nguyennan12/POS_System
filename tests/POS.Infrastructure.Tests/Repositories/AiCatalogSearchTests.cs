using POS.Infrastructure.Persistence.Repositories;
using POS.Infrastructure.Tests.Stores;
using POS.Infrastructure.Tests.Support;

namespace POS.Infrastructure.Tests.Repositories;

public sealed class AiCatalogSearchTests
{
    [PostgresFact]
    public async Task DecimalSizes_SearchNamesWithoutDroppingOrConfusingVolume()
    {
        await using var fixture = await PostgresRepositoryFixture.CreateAsync();
        await using var db = fixture.Db();
        var target = fixture.AddSku(db, "C15", "Nước giải khát Coca Cola chai 1.5lít", 15900);
        fixture.AddSku(db, "C115", "Coca Cola chai 11.5lít", 100);
        fixture.AddSku(db, "C5", "Coca Cola chai 5lít", 100);
        fixture.AddSku(db, "FOREIGN15", target.Product.Name, 100, otherStore: true);
        await db.SaveChangesAsync();
        var repository = new SkuRepository(db);
        foreach (var text in new[] { target.Product.Name, "Coca 1.5lít", "coca 1,5 lit", "Coca 1.5 l" })
        {
            var found = await repository.GetPosCatalogAsync(fixture.Store.Id, null, text, 1, 20,
                matchVietnameseWithoutAccents: true);
            Assert.Equal(target.Id, Assert.Single(found.Items).SkuId);
        }
        Assert.Empty((await repository.GetPosCatalogAsync(fixture.Store.Id, null, "Coca 330ml", 1, 20,
            matchVietnameseWithoutAccents: true)).Items);
    }
    [PostgresFact]
    public async Task AiSearch_MatchesAllWordsAcrossNameAndBrand_WithoutChangingSizeOrStore()
    {
        await using var fixture = await PostgresRepositoryFixture.CreateAsync();
        await using var db = fixture.Db();
        var coca = fixture.AddSku(db, "C330", "Nước giải khát Coca-Cola lon 330ml", 100);
        fixture.AddSku(db, "C320", "Nước giải khát Coca Cola lon 320ml", 100);
        fixture.AddSku(db, "C3300", "Coca-Cola 3300ml", 100);
        fixture.AddSku(db, "OTHER", "Coca Cola 330ml", 100, otherStore: true);
        var milk = fixture.AddSku(db, "V180", "Sữa tươi tiệt trùng có đường hộp 180ml", 100);
        milk.Product.Update(fixture.Category.Id, milk.Product.Name, "hộp", null, "VINAMILK", null, milk.Product.Status);
        var milk2 = fixture.AddSku(db, "V220", "Sữa tươi Vinamilk ít đường 220ml", 100);
        var inactive = fixture.AddSku(db, "INACTIVE", "Coca Cola 330ml", 100);
        inactive.Update(inactive.SkuCode, inactive.Barcode, 100, 0, 0, false, null);
        await db.SaveChangesAsync();
        var repository = new SkuRepository(db);
        foreach (var term in new[] { "Coca 330ml", "330 ml coca", "côca 330ML", "coc 330ml" })
        {
            var found = await repository.GetPosCatalogAsync(fixture.Store.Id, null, term, 1, 20,
                matchVietnameseWithoutAccents: true);
            Assert.Equal(coca.Id, Assert.Single(found.Items).SkuId);
        }
        foreach (var term in new[] { "sữa Vinamilk", "vinamilk sua", "SỮA VINAMILK", "sua vina" })
        {
            var found = await repository.GetPosCatalogAsync(fixture.Store.Id, null, term, 1, 20,
                matchVietnameseWithoutAccents: true);
            Assert.Equal(2, found.TotalCount);
            Assert.Equal(new[] { milk.Id, milk2.Id }.Order(), found.Items.Select(item => item.SkuId).Order());
        }
        foreach (var term in new[] { "Coca 355ml", "sữa%Vinamilk", "[", "%" })
            Assert.Empty((await repository.GetPosCatalogAsync(fixture.Store.Id, null, term, 1, 20,
                matchVietnameseWithoutAccents: true)).Items);
        Assert.Equal(milk.Id, Assert.Single((await repository.GetPosCatalogAsync(fixture.Store.Id, null,
            "sua vina 180 ml", 1, 20, matchVietnameseWithoutAccents: true)).Items).SkuId);
        // Existing POS catalog callers retain their contiguous literal search.
        Assert.Empty((await repository.GetPosCatalogAsync(fixture.Store.Id, null, "Coca 330ml", 1, 20)).Items);
    }
}
