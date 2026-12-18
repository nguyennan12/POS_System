using Microsoft.EntityFrameworkCore;
using POS.Domain.Rbac;
using POS.Infrastructure.Persistence.Migrations;
using POS.Infrastructure.Tests.Stores;

namespace POS.Infrastructure.Tests.Support;

public sealed class PaymentPermissionMigrationTests
{
    [PostgresFact]
    public async Task Backfill_restores_payment_defaults_once_and_preserves_custom_roles()
    {
        await using var fixture = await PostgresRepositoryFixture.CreateAsync();
        await using var db = fixture.Db();
        var owner = new Role("Owner", true);
        var manager = new Role("StoreManager", true);
        var custom = new Role("Cashier", storeId: fixture.Store.Id);
        db.AddRange(owner, manager, custom);
        await db.SaveChangesAsync();
        await db.Database.ExecuteSqlRawAsync(AddCashierPaymentPermissionDefaults.SeedSql);
        await db.Database.ExecuteSqlRawAsync(AddCashierPaymentPermissionDefaults.SeedSql);
        var systemRoles = await db.Roles.Where(r => r.IsSystemRole && r.StoreId == null).ToListAsync();
        foreach (var role in systemRoles)
        {
            var codes = await db.RolePermissions.Where(p => p.RoleId == role.Id)
                .Select(p => p.Permission.Code).OrderBy(p => p).ToArrayAsync();
            Assert.Equal(new[] { "payments:create_own", "payments:read" }, codes);
        }
        Assert.False(await db.RolePermissions.AnyAsync(p => p.RoleId == custom.Id));
        Assert.Equal(2, await db.Permissions.CountAsync());
    }
}
