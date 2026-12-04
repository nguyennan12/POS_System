using Microsoft.EntityFrameworkCore;
using POS.Domain.Rbac;
using POS.Domain.Rbac.Enums;
using POS.Infrastructure.Persistence.Migrations;
using POS.Infrastructure.Tests.Stores;
namespace POS.Infrastructure.Tests.Support;

public sealed class LayoutPermissionMigrationTests
{
    [PostgresFact]
    public async Task BackfillIsIdempotentAndOnlyGrantsDefinedSystemRolePermissions()
    {
        await using var f = await PostgresRepositoryFixture.CreateAsync(); await using var db = f.Db();
        var owner = new Role("Owner", true); var manager = new Role("StoreManager", true);
        var custom = new Role("Owner", storeId: f.Store.Id);
        var resource = new Resource("orders"); var permission = new Permission(resource.Id, resource, PermissionAction.CreateOwn);
        db.AddRange(owner, manager, custom, resource, permission, new RolePermission(custom.Id, custom, permission.Id, permission));
        await db.SaveChangesAsync();
        await db.Database.ExecuteSqlRawAsync(AddStoreLayoutPermissionDefaults.SeedSql);
        await db.Database.ExecuteSqlRawAsync(AddStoreLayoutPermissionDefaults.SeedSql);
        var expectedRead = new[] { "picking_orders:read", "product_placements:read", "store_layouts:read" };
        var cashier = await db.Roles.SingleAsync(r => r.Name == "Cashier");
        var reads = await db.RolePermissions.Where(rp => rp.RoleId == cashier.Id).Select(rp => rp.Permission.Code).OrderBy(c => c).ToArrayAsync();
        Assert.Equal(expectedRead, reads);
        Assert.Equal(8, await db.RolePermissions.CountAsync(rp => rp.RoleId == owner.Id));
        Assert.Equal(8, await db.RolePermissions.CountAsync(rp => rp.RoleId == manager.Id));
        Assert.Equal("orders:create_own", Assert.Single(await db.RolePermissions.Where(rp => rp.RoleId == custom.Id).Select(rp => rp.Permission.Code).ToListAsync()));
        Assert.Equal(8, await db.Permissions.CountAsync(p => p.Resource.Code != "orders"));
    }
}
