using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using POS.Domain.StoreLayouts;
using POS.Domain.StoreLayouts.Enums;
using POS.Infrastructure.Persistence.Repositories;
using POS.Infrastructure.Tests.Stores;
using POS.Infrastructure.Tests.Support;

namespace POS.Infrastructure.Tests.Repositories;

public class StoreLayoutRepositoryTests
{
    [PostgresFact]
    [Trait("Category", "PostgreSQL")]
    public async Task Demo_sized_graph_loads_completely_without_cross_joining_collections()
    {
        await using var fixture = await PostgresRepositoryFixture.CreateAsync();
        var now = DateTime.UtcNow;
        var layout = StoreLayout.Create(fixture.Store.Id, 1, "Demo map", 26, 22, fixture.Employee.Id, now).Value;
        Assert.NotNull(layout);
        for (var i = 0; i < 4; i++)
            Assert.True(layout.AddZone(new StoreZone(layout.Id, $"Z{i}", $"Zone {i}", "#F59E0B", i % 2 * 13, i / 2 * 11, 13, 11, now), layout.Revision, now).IsSuccess);
        await using (var db = fixture.Db())
        {
            var skuNumber = 0;
            for (var i = 0; i < 13; i++)
            {
                var shelf = new Shelf(layout.Id, layout.Zones.ElementAt(i % 4).Id, $"K{i}", $"Shelf {i}",
                    2 + i % 4 * 6, 3 + i / 4 * 5, 2, 2, ShelfOrientation.North, now);
                var levels = Enumerable.Range(1, 3).Select(n => shelf.AddLevel(n, $"Level {n}", n)).ToArray();
                for (var j = 0; j < (i < 3 ? 30 : 29); j++)
                {
                    var sku = fixture.AddSku(db, $"LAYOUT-{skuNumber++}", $"Product {skuNumber}", 10000);
                    var level = levels[j % 3];
                    level.AddPlacement(new ProductPlacement(level.Id, sku.Id, true, null, fixture.Employee.Id, now));
                }
                Assert.True(layout.AddShelf(shelf, layout.Revision, now).IsSuccess);
            }
            Assert.Equal(380, skuNumber);
            Assert.True(layout.UpdateCells([(0, 0, LayoutCellType.Entrance, 1)], layout.Revision, now).IsSuccess);
            Assert.True(layout.Publish(fixture.Employee.Id, layout.Revision, now).IsSuccess);
            db.StoreLayouts.Add(layout);
            await db.SaveChangesAsync();
        }

        foreach (var mode in new[] { "by-id", "active", "update" })
        {
            var commands = new CaptureCommands();
            await using var db = fixture.Db(commands);
            var repository = new StoreLayoutRepository(db);
            var loaded = mode switch
            {
                "active" => await repository.GetActiveByStoreAsync(fixture.Store.Id, includeGraph: true),
                "update" => await repository.GetForUpdateAsync(layout.Id),
                _ => await repository.GetByIdAsync(layout.Id, includeGraph: true)
            };
            Assert.NotNull(loaded);
            Assert.Equal(572, loaded.Cells.Count);
            Assert.Equal(4, loaded.Zones.Count);
            Assert.Equal(13, loaded.Shelves.Count);
            Assert.Equal(39, loaded.Shelves.Sum(s => s.Levels.Count));
            Assert.Equal(380, loaded.Shelves.SelectMany(s => s.Levels).Sum(l => l.Placements.Count));
            // One SELECT per collection/root instead of cells x zones x placements.
            Assert.Equal(6, commands.Sql.Count);
            Assert.DoesNotContain(commands.Sql, sql => sql.Contains("store_layout_cells") && sql.Contains("product_placements"));
            if (mode == "update")
            {
                var placement = loaded.Shelves.First().Levels.First().Placements.First();
                placement.UpdateNote("Updated through tracked graph", fixture.Employee.Id, now.AddMinutes(1));
                await db.SaveChangesAsync();
                await using var check = fixture.Db();
                var saved = await new StoreLayoutRepository(check).GetByIdAsync(layout.Id, includeGraph: true);
                Assert.Contains(saved!.Shelves.SelectMany(s => s.Levels).SelectMany(l => l.Placements), p => p.Id == placement.Id && p.Note == "Updated through tracked graph");
            }
        }
        // Route preview must reuse the loaded graph, regardless of the number of requested SKUs.
        Guid[] ids;
        await using (var lookup = fixture.Db())
            ids = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToArrayAsync(
                lookup.Skus.Select(s => s.Id).Take(50));
        foreach (var size in new[] { 1, 3, 10, 50 })
        {
            var commands = new CaptureCommands();
            await using var db = fixture.Db(commands);
            var policy = NSubstitute.Substitute.For<POS.Application.Abstractions.Auth.IStoreAccessPolicy>();
            NSubstitute.SubstituteExtensions.Returns(policy.EnforceStoreAccess(null),
                POS.Domain.Common.Result<Guid>.Success(fixture.Store.Id));
            var handler = new POS.Application.UseCases.StoreLayouts.Queries.PreviewPickingRoute.PreviewPickingRouteQueryHandler(
                new StoreLayoutRepository(db), new ProductPlacementRepository(db), new SkuRepository(db),
                new POS.Application.UseCases.StoreLayouts.Services.BreadthFirstPathFindingService(), policy);
            var result = await handler.Handle(new(ids.Take(size).Select(id =>
                new POS.Application.UseCases.StoreLayouts.PickingRouteItemDto(id, 1)).ToList()), default);
            Assert.True(result.IsSuccess);
            Assert.InRange(commands.Sql.Count, 1, 8);
        }
    }

    private sealed class CaptureCommands : DbCommandInterceptor
    {
        public List<string> Sql { get; } = [];
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            Sql.Add(command.CommandText);
            return ValueTask.FromResult(result);
        }
    }
}
