using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;
using POS.Domain.Common;
using POS.Domain.Stores;
using POS.Infrastructure.Persistence.Repositories;
using POS.Infrastructure.Tests.Stores;
namespace POS.Infrastructure.Tests.Support;

public sealed class UnitOfWorkConflictTests
{
    [PostgresFact]
    public Task SerializableConflictRollsBackAndReturnsReloadableFailure() => AssertRollback("40001");
    [PostgresFact]
    public Task DeadlockRollsBackAndReturnsReloadableFailure() => AssertRollback("40P01");
    private static async Task AssertRollback(string sqlState)
    {
        await using var f = await PostgresRepositoryFixture.CreateAsync();
        await using var db = f.Db(new AbortOnSave(sqlState)); var uow = new UnitOfWork(db);
        var added = new Store("Must roll back");
        var result = await uow.ExecuteSerializableAsync<int>(async ct =>
        {
            db.Stores.Add(added); await uow.SaveChangesAsync(ct); return Result<int>.Success(1);
        });
        Assert.True(result.IsFailure); Assert.Equal("Persistence.ConcurrentModification", result.Error.Code);
        Assert.Empty(db.ChangeTracker.Entries());
        await using var verify = f.Db(); Assert.False(await verify.Stores.AnyAsync(s => s.Id == added.Id));
    }
    private sealed class AbortOnSave(string sqlState) : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData e,
            InterceptionResult<int> result, CancellationToken ct = default) =>
            throw new DbUpdateException("Simulated transaction conflict", new PostgresException("Test conflict", "ERROR", "ERROR", sqlState));
    }
}
