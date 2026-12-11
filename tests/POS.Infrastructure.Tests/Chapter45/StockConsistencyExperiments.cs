using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using POS.Application.Abstractions.Auth;
using POS.Application.UseCases.Inventory.StockTake.Commands.ApproveStockTake;
using POS.Domain.Inventory.Stock;
using POS.Domain.Inventory.StockTake;
using POS.Domain.Rbac;
using POS.Infrastructure.Persistence.Repositories;
using POS.Infrastructure.Tests.Stores;
using POS.Infrastructure.Tests.Support;

namespace POS.Infrastructure.Tests.Chapter45;

public sealed class PostgresTheoryAttribute : TheoryAttribute
{
    public PostgresTheoryAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("POS_TEST_POSTGRES")))
            Skip = "Requires POS_TEST_POSTGRES for an isolated test database.";
    }
}

public sealed class StockConsistencyExperiments
{
    [PostgresFact]
    public async Task Reconcile_RejectsChangedRevisionEvenWhenQuantityReturnsToOriginal()
    {
        await using var f = await PostgresRepositoryFixture.CreateAsync();
        await using var db = f.Db();
        var sku = f.AddSku(db, "REV", "Revision", 100);
        var entry = new StockEntry(f.Store.Id, sku.Id, 10);
        db.AddRange(entry, new StockBatch(f.Store.Id, sku.Id, "LOT", 10));
        await db.SaveChangesAsync();
        var countedRevision = entry.Revision;
        entry.AdjustStock(9); entry.AdjustStock(10);
        await db.SaveChangesAsync();
        var result = await new UnitOfWork(db).ExecuteSerializableAsync(async ct =>
        {
            await new StockEntryRepository(db).AdjustStockWithBatchesAsync(sku.Id, f.Store.Id,
                10, 8, Guid.NewGuid(), ct, countedRevision);
            await db.SaveChangesAsync(ct);
            return POS.Domain.Common.Result<bool>.Success(true);
        });
        Assert.True(result.IsFailure);
        Assert.Equal("Inventory.StockTakeStale", result.Error.Code);
        await using var verify = f.Db();
        Assert.Equal(10, await verify.StockEntries.Select(e => e.QtyOnHand).SingleAsync());
        Assert.Equal(10, await verify.StockBatches.SumAsync(b => b.Qty));
    }
    [PostgresTheory]
    [InlineData(15, false)]
    [InlineData(0, false)]
    [InlineData(15, true)]
    public async Task Reconcile_ChangesBothBalances_AndRejectsStaleCount(int actual, bool stale)
    {
        await using var f = await PostgresRepositoryFixture.CreateAsync();
        await using var db = f.Db();
        var sku = f.AddSku(db, "COUNT", "Count", 100);
        db.AddRange(new StockEntry(f.Store.Id, sku.Id, 10), new StockBatch(f.Store.Id, sku.Id, "OLD", 10));
        await db.SaveChangesAsync();
        var result = await new UnitOfWork(db).ExecuteSerializableAsync(async ct =>
        {
            await new StockEntryRepository(db).AdjustStockWithBatchesAsync(sku.Id, f.Store.Id,
                stale ? 9 : 10, actual, Guid.NewGuid(), ct);
            await db.SaveChangesAsync(ct);
            return POS.Domain.Common.Result<bool>.Success(true);
        });
        Assert.Equal(!stale, result.IsSuccess);
        await using var verify = f.Db();
        var total = await verify.StockEntries.Select(e => e.QtyOnHand).SingleAsync();
        Assert.Equal(stale ? 10 : actual, total);
        Assert.Equal(total, await verify.StockBatches.SumAsync(b => b.Qty));
    }
    private static void Record(string name,object data)
    {
        var folder=Environment.GetEnvironmentVariable("CHAPTER45_OUTPUT");
        if(folder is not null){Directory.CreateDirectory(folder);File.WriteAllText(Path.Combine(folder,name+".json"),JsonSerializer.Serialize(data,new JsonSerializerOptions{WriteIndented=true}));}
    }
    [PostgresFact]
    public async Task Fefo_SpansBatches_UsesExpiryThenReceived_NullExpiryLast()
    {
        await using var f=await PostgresRepositoryFixture.CreateAsync();await using var db=f.Db();
        var sku=f.AddSku(db,"FEFO","FEFO",100);var entry=new StockEntry(f.Store.Id,sku.Id,10);
        var a=new StockBatch(f.Store.Id,sku.Id,"A",2,new DateOnly(2030,1,1));
        var b=new StockBatch(f.Store.Id,sku.Id,"B",3,new DateOnly(2030,1,1));
        typeof(StockBatch).GetProperty("ReceivedAt")!.SetValue(a,DateTime.UtcNow.AddDays(-2));
        typeof(StockBatch).GetProperty("ReceivedAt")!.SetValue(b,DateTime.UtcNow.AddDays(-1));
        var c=new StockBatch(f.Store.Id,sku.Id,"C",5,null);db.AddRange(entry,a,b,c);await db.SaveChangesAsync();
        var repo=new StockEntryRepository(db);var uow=new UnitOfWork(db);
        await uow.ExecuteSerializableAsync(async ct=>{await repo.DeductStockWithBatchesAsync(sku.Id,f.Store.Id,4,ct);await uow.SaveChangesAsync(ct);return POS.Domain.Common.Result<bool>.Success(true);});
        await using var verify=f.Db();var batches=await verify.StockBatches.OrderBy(x=>x.BatchNo).Select(x=>new{x.BatchNo,x.Qty}).ToArrayAsync();
        var total=await verify.StockEntries.Select(x=>x.QtyOnHand).SingleAsync();Record("fefo",new{before=10,issued=4,total,batches});
        Assert.Equal(6,total);Assert.Equal(new decimal[]{0,1,5},batches.Select(x=>x.Qty));
    }
    [PostgresFact]
    public async Task Observe_ExpiredBatchIsConsumedBeforeFutureBatch()
    {
        await using var f=await PostgresRepositoryFixture.CreateAsync();await using var db=f.Db();var sku=f.AddSku(db,"EXP","Expiry",100);
        db.AddRange(new StockEntry(f.Store.Id,sku.Id,6),new StockBatch(f.Store.Id,sku.Id,"EXPIRED",3,DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1))),new StockBatch(f.Store.Id,sku.Id,"FUTURE",3,new DateOnly(2030,1,1)));
        await db.SaveChangesAsync();await new UnitOfWork(db).ExecuteSerializableAsync(async ct=>{await new StockEntryRepository(db).DeductStockWithBatchesAsync(sku.Id,f.Store.Id,1,ct);await db.SaveChangesAsync(ct);return POS.Domain.Common.Result<bool>.Success(true);});
        await using var verify=f.Db();var actual=await verify.StockBatches.OrderBy(x=>x.BatchNo).Select(x=>new{x.BatchNo,x.Qty}).ToArrayAsync();Record("expired-batch-observation",actual);
        Assert.Equal(2,actual.Single(x=>x.BatchNo=="EXPIRED").Qty); // Records current behavior, not an expiry-blocking guarantee.
    }
    [PostgresTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StockTakeApproval_ShouldPreserveTotalAndBatchInvariant(bool legacy)
    {
        await using var f=await PostgresRepositoryFixture.CreateAsync();await using var db=f.Db();var sku=f.AddSku(db,"TAKE","Stocktake",100);
        var role=new Role("StoreManager",true);db.Add(role);
        var manager=await db.Employees.SingleAsync(x=>x.Id==f.Employee.Id);
        manager.UpdateProfile("Manager",role.Id,f.Store.Id,false);
        db.AddRange(new StockEntry(f.Store.Id,sku.Id,10),new StockBatch(f.Store.Id,sku.Id,"LOT",10));
        var take=StockTake.Create(f.Store.Id,f.Employee.Id);take.UpdateItem(sku.Id,8,10,systemRevision:legacy ? null : 0);take.Submit();db.Add(take);await db.SaveChangesAsync();db.ChangeTracker.Clear();
        var user=Substitute.For<ICurrentUser>();user.EmployeeId.Returns(f.Employee.Id);user.StoreId.Returns(f.Store.Id);
        var handler=new ApproveStockTakeCommandHandler(new StockTakeRepository(db),new StockEntryRepository(db),new StockTransactionRepository(db),new EmployeeRepository(db),new UnitOfWork(db),user);
        var result=await handler.Handle(new(take.Id),default);
        if (legacy)
        {
            Assert.True(result.IsFailure);Assert.Equal("Inventory.StockTakeStale", result.Error.Code);
            await using var unchanged = f.Db();
            Assert.Equal(10, await unchanged.StockEntries.Select(e => e.QtyOnHand).SingleAsync());
            Assert.Equal(10, await unchanged.StockBatches.SumAsync(b => b.Qty));
            Assert.Equal(POS.Domain.Inventory.Enums.StockTakeStatus.Pending, await unchanged.StockTakes.Select(t => t.Status).SingleAsync());
            Assert.Empty(await unchanged.StockTransactions.ToListAsync());
            return;
        }
        Record("stocktake-handler-result",new{result.IsSuccess,error=result.IsFailure?result.Error.Code:null});
        Assert.True(result.IsSuccess,result.IsFailure?result.Error.Code:"success");
        await using var verify=f.Db();var total=await verify.StockEntries.Select(x=>x.QtyOnHand).SingleAsync();var batchTotal=await verify.StockBatches.SumAsync(x=>x.Qty);
        var ledger=await verify.StockTransactions.Select(x=>new{x.Qty,x.Type}).ToArrayAsync();Record("stocktake-invariant",new{before=10,actualCount=8,total,batchTotal,ledger});
        Assert.Equal(total,batchTotal);
    }
    [PostgresFact]
    public async Task BatchShortage_ShouldNotLeaveTotalAndBatchDivergent()
    {
        await using var f=await PostgresRepositoryFixture.CreateAsync();await using var db=f.Db();var sku=f.AddSku(db,"SHORT","Short batch",100);
        db.AddRange(new StockEntry(f.Store.Id,sku.Id,10),new StockBatch(f.Store.Id,sku.Id,"LOT",2));await db.SaveChangesAsync();
        var uow=new UnitOfWork(db);var repo=new StockEntryRepository(db);
        var result = await uow.ExecuteSerializableAsync(async ct=>{await repo.DeductStockWithBatchesAsync(sku.Id,f.Store.Id,5,ct);await uow.SaveChangesAsync(ct);return POS.Domain.Common.Result<bool>.Success(true);});
        Assert.True(result.IsFailure);Assert.Equal("Inventory.BatchMismatch", result.Error.Code);
        await using var verify=f.Db();var total=await verify.StockEntries.Select(x=>x.QtyOnHand).SingleAsync();var batchTotal=await verify.StockBatches.SumAsync(x=>x.Qty);
        Record("batch-shortage-invariant",new{beforeTotal=10,beforeBatches=2,requested=5,total,batchTotal});Assert.Equal(10,total);Assert.Equal(2,batchTotal);
    }
}
