using System.Text;
using FluentAssertions;
using NSubstitute;
using POS.Application.Abstractions.Auth;
using POS.Application.Abstractions.Excel;
using POS.Application.Abstractions.Persistence;
using POS.Application.UseCases.StoreLayouts;
using POS.Application.UseCases.StoreLayouts.Commands.Placements;
using POS.Application.UseCases.StoreLayouts.Queries.GetLayoutPlacements;
using POS.Application.UseCases.StoreLayouts.Queries.GetProductLocations;
using POS.Domain.Common;
using POS.Domain.Products;
using POS.Domain.Products.Enums;
using POS.Domain.StoreLayouts;
using POS.Domain.StoreLayouts.Enums;
using Xunit;

namespace POS.Application.Tests.StoreLayouts;

public sealed class PlacementManagementTests
{
    private static (StoreLayout Layout, Shelf Shelf, ShelfLevel Level1, ShelfLevel Level2, Guid StoreId, Guid ActorId) CreateActiveLayoutGraph()
    {
        var storeId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var now = DateTime.UtcNow;

        var layout = StoreLayout.Create(storeId, 1, "Active Layout", 12, 10, actorId, now).Value;
        layout.UpdateCells([(0, 0, LayoutCellType.Entrance, 1)], layout.Revision, now);

        var shelf = new Shelf(layout.Id, null, "K01", "Kệ 1", 2, 2, 3, 2, ShelfOrientation.North, now);
        var level1 = shelf.AddLevel(1, "Tầng 1", 1);
        var level2 = shelf.AddLevel(2, "Tầng 2", 2);
        layout.AddShelf(shelf, layout.Revision, now);
        layout.Publish(actorId, layout.Revision, now);

        return (layout, shelf, level1, level2, storeId, actorId);
    }

    private static Sku CreateActiveSku(Guid storeId, string skuCode, string barcode, decimal sellPrice = 25000m, Guid? skuId = null)
    {
        var product = new Product(storeId, Guid.NewGuid(), $"Sản phẩm {skuCode}", "Cái");
        return new Sku(product.Id, storeId, skuCode, barcode, sellPrice, id: skuId)
        {
            Product = product
        };
    }

    [Fact]
    public async Task Assign_Move_SetPrimary_Remove_on_Active_layout_succeeds_and_records_history()
    {
        var (layout, _, level1, level2, storeId, actorId) = CreateActiveLayoutGraph();
        var sku = CreateActiveSku(storeId, "SKU001", "8930001", 32000m);

        var layouts = Substitute.For<IStoreLayoutRepository>();
        layouts.GetByIdAsync(layout.Id, true, Arg.Any<CancellationToken>()).Returns(layout);

        var placements = Substitute.For<IProductPlacementRepository>();
        var histories = new List<ProductPlacementHistory>();
        placements.When(p => p.AddHistory(Arg.Any<ProductPlacementHistory>()))
            .Do(ci => histories.Add(ci.Arg<ProductPlacementHistory>()));

        var skus = Substitute.For<ISkuRepository>();
        skus.GetByIdAsync(sku.Id, Arg.Any<CancellationToken>()).Returns(sku);

        var uow = Substitute.For<IUnitOfWork>();
        var policy = Substitute.For<IStoreAccessPolicy>();
        policy.CanAccessStore(storeId).Returns(true);
        var user = Substitute.For<ICurrentUser>();
        user.EmployeeId.Returns(actorId);

        // 1. Assign on Active layout
        var assignHandler = new AssignProductPlacementCommandHandler(layouts, placements, skus, uow, policy, user);
        var assignRes = await assignHandler.Handle(
            new AssignProductPlacementCommand(layout.Id, level1.Id, sku.Id, false, "Gán mới", layout.Revision),
            default);

        assignRes.IsSuccess.Should().BeTrue();
        assignRes.Value!.LayoutRevision.Should().Be(layout.Revision);
        level1.Placements.Should().ContainSingle(p => p.SkuId == sku.Id);

        // 2. SetPrimary on Active layout
        var placementId = assignRes.Value.Id;
        var primaryHandler = new SetPrimaryPlacementCommandHandler(layouts, placements, uow, policy, user);
        var primaryRes = await primaryHandler.Handle(
            new SetPrimaryPlacementCommand(layout.Id, placementId, layout.Revision),
            default);
        primaryRes.IsSuccess.Should().BeTrue();
        level1.Placements.Single(p => p.Id == placementId).IsPrimary.Should().BeTrue();

        // 3. Move on Active layout
        var moveHandler = new MoveProductPlacementCommandHandler(layouts, placements, uow, policy, user);
        var moveRes = await moveHandler.Handle(
            new MoveProductPlacementCommand(layout.Id, placementId, level2.Id, "Đổi tầng", layout.Revision),
            default);
        moveRes.IsSuccess.Should().BeTrue();
        level1.Placements.Should().BeEmpty();
        level2.Placements.Should().ContainSingle(p => p.Id == placementId);

        // 4. Remove on Active layout
        var removeHandler = new RemoveProductPlacementCommandHandler(layouts, placements, uow, policy, user);
        var removeRes = await removeHandler.Handle(
            new RemoveProductPlacementCommand(layout.Id, placementId, "Hết hàng", layout.Revision),
            default);
        removeRes.IsSuccess.Should().BeTrue();
        level2.Placements.Should().BeEmpty();

        histories.Select(h => h.Action).Should().ContainInOrder(
            PlacementHistoryAction.Assigned,
            PlacementHistoryAction.PrimaryChanged,
            PlacementHistoryAction.Moved,
            PlacementHistoryAction.Removed);
    }

    [Fact]
    public async Task Assign_on_Archived_layout_fails_with_LayoutArchived()
    {
        var (layout, _, level1, _, storeId, actorId) = CreateActiveLayoutGraph();
        layout.Archive(actorId, DateTime.UtcNow);
        var sku = CreateActiveSku(storeId, "SKU001", "8930001");

        var layouts = Substitute.For<IStoreLayoutRepository>();
        layouts.GetByIdAsync(layout.Id, true, Arg.Any<CancellationToken>()).Returns(layout);
        var policy = Substitute.For<IStoreAccessPolicy>();
        policy.CanAccessStore(storeId).Returns(true);

        var handler = new AssignProductPlacementCommandHandler(
            layouts,
            Substitute.For<IProductPlacementRepository>(),
            Substitute.For<ISkuRepository>(),
            Substitute.For<IUnitOfWork>(),
            policy,
            Substitute.For<ICurrentUser>());

        var result = await handler.Handle(
            new AssignProductPlacementCommand(layout.Id, level1.Id, sku.Id, true, null, layout.Revision),
            default);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("STORE_LAYOUT_ARCHIVED");
    }

    [Fact]
    public async Task BulkAssign_assigns_valid_items_and_reports_duplicate_failures_per_item()
    {
        var (layout, _, level1, level2, storeId, actorId) = CreateActiveLayoutGraph();
        var sku1 = CreateActiveSku(storeId, "SKU001", "8930001");
        var sku2 = CreateActiveSku(storeId, "SKU002", "8930002");

        var layouts = Substitute.For<IStoreLayoutRepository>();
        layouts.GetByIdAsync(layout.Id, true, Arg.Any<CancellationToken>()).Returns(layout);

        var skus = Substitute.For<ISkuRepository>();
        skus.GetByIdsWithProductAsync(Arg.Any<IEnumerable<Guid>>(), Arg.Any<CancellationToken>())
            .Returns([sku1, sku2]);

        var policy = Substitute.For<IStoreAccessPolicy>();
        policy.CanAccessStore(storeId).Returns(true);
        var user = Substitute.For<ICurrentUser>();
        user.EmployeeId.Returns(actorId);

        var handler = new BulkAssignProductPlacementsCommandHandler(
            layouts,
            Substitute.For<IProductPlacementRepository>(),
            skus,
            Substitute.For<IUnitOfWork>(),
            policy,
            user);

        var cmd = new BulkAssignProductPlacementsCommand(
            layout.Id,
            layout.Revision,
            [
                new BulkAssignPlacementItem(level1.Id, sku1.Id, true, "Hàng mới"),
                new BulkAssignPlacementItem(level1.Id, sku1.Id, false, "Trùng trên tầng 1"),
                new BulkAssignPlacementItem(level2.Id, sku2.Id, true, null)
            ]);

        var res = await handler.Handle(cmd, default);

        res.IsSuccess.Should().BeTrue();
        res.Value!.TotalCount.Should().Be(3);
        res.Value.SuccessCount.Should().Be(2);
        res.Value.FailureCount.Should().Be(1);
        res.Value.Results[1].Success.Should().BeFalse();
        res.Value.Results[1].ErrorMessage.Should().Contain("đã có trên tầng kệ này");
    }

    [Fact]
    public async Task PlacementImport_preview_and_import_csv_validates_per_row_and_commits_valid_rows()
    {
        var (layout, _, level1, level2, storeId, actorId) = CreateActiveLayoutGraph();
        var sku1 = CreateActiveSku(storeId, "SKU001", "8930001");
        var sku2 = CreateActiveSku(storeId, "SKU002", "8930002");

        var layouts = Substitute.For<IStoreLayoutRepository>();
        layouts.GetByIdAsync(layout.Id, true, Arg.Any<CancellationToken>()).Returns(layout);

        var skus = Substitute.For<ISkuRepository>();
        skus.GetByStoreIdAsync(storeId, Arg.Any<CancellationToken>()).Returns([sku1, sku2]);

        var policy = Substitute.For<IStoreAccessPolicy>();
        policy.CanAccessStore(storeId).Returns(true);
        var user = Substitute.For<ICurrentUser>();
        user.EmployeeId.Returns(actorId);

        var csvContent = new StringBuilder()
            .AppendLine("Barcode hoặc SKU,Mã kệ,Số tầng,Vị trí chính,Ghi chú")
            .AppendLine("8930001,K01,1,true,Mặt trước")
            .AppendLine("MISSING_SKU,K01,1,false,Không tồn tại")
            .AppendLine("SKU002,K99,1,true,Sai mã kệ")
            .AppendLine("SKU002,K01,2,true,Hợp lệ dòng 5")
            .ToString();
        var bytes = Encoding.UTF8.GetBytes(csvContent);

        var previewHandler = new PreviewPlacementImportCommandHandler(layouts, skus, policy, Substitute.For<IExcelReader>());
        var previewRes = await previewHandler.Handle(new PreviewPlacementImportCommand(layout.Id, "placements.csv", bytes), default);

        previewRes.IsSuccess.Should().BeTrue();
        previewRes.Value!.TotalRows.Should().Be(4);
        previewRes.Value.ValidRowsCount.Should().Be(2);
        previewRes.Value.ErrorRowsCount.Should().Be(2);

        var importHandler = new ImportProductPlacementsCommandHandler(
            layouts,
            Substitute.For<IProductPlacementRepository>(),
            skus,
            Substitute.For<IUnitOfWork>(),
            policy,
            user,
            Substitute.For<IExcelReader>());

        var importRes = await importHandler.Handle(new ImportProductPlacementsCommand(layout.Id, layout.Revision, "placements.csv", bytes), default);

        importRes.IsSuccess.Should().BeTrue();
        importRes.Value!.SuccessCount.Should().Be(2);
        importRes.Value.FailureCount.Should().Be(2);
        level1.Placements.Should().ContainSingle(p => p.SkuId == sku1.Id && p.IsPrimary);
        level2.Placements.Should().ContainSingle(p => p.SkuId == sku2.Id && p.IsPrimary);
    }

    [Fact]
    public async Task GetProductLocations_with_layoutId_queries_specific_layout_not_only_active()
    {
        var storeId = Guid.NewGuid();
        var draftLayout = StoreLayout.Create(storeId, 2, "Draft", 10, 10, Guid.NewGuid(), DateTime.UtcNow).Value;
        var sku = CreateActiveSku(storeId, "SKU001", "8930001");

        var layouts = Substitute.For<IStoreLayoutRepository>();
        layouts.GetByIdAsync(draftLayout.Id, false, Arg.Any<CancellationToken>()).Returns(draftLayout);

        var placements = Substitute.For<IProductPlacementRepository>();
        var expectedDto = new ProductLocationsDto(sku.Id, draftLayout.Id, 2, true,
            [new ProductLocationDto(Guid.Empty, "Chung", Guid.NewGuid(), "K01", "Kệ 1", Guid.NewGuid(), 1, true, 2, 4, Guid.NewGuid())]);
        placements.GetLocationsByLayoutAsync(draftLayout.Id, sku.Id, Arg.Any<CancellationToken>()).Returns(expectedDto);

        var skus = Substitute.For<ISkuRepository>();
        skus.GetByIdAsync(sku.Id, Arg.Any<CancellationToken>()).Returns(sku);

        var policy = Substitute.For<IStoreAccessPolicy>();
        policy.EnforceStoreAccess(null).Returns(Result<Guid>.Success(storeId));

        var handler = new GetProductLocationsQueryHandler(placements, layouts, skus, policy);
        var res = await handler.Handle(new GetProductLocationsQuery(sku.Id, null, draftLayout.Id), default);

        res.IsSuccess.Should().BeTrue();
        res.Value!.LayoutId.Should().Be(draftLayout.Id);
        await placements.Received(1).GetLocationsByLayoutAsync(draftLayout.Id, sku.Id, Arg.Any<CancellationToken>());
        await placements.DidNotReceive().GetActiveLocationsAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetLayoutPlacements_returns_aggregated_summary_for_layout()
    {
        var storeId = Guid.NewGuid();
        var layoutId = Guid.NewGuid();
        var dto = new LayoutPlacementsSummaryDto(
            layoutId,
            2,
            [
                new LayoutPlacementSummaryItemDto(Guid.NewGuid(), Guid.NewGuid(), "SKU-001", "Sản phẩm 1", "8931", Guid.NewGuid(), "K01", "Kệ 1", Guid.NewGuid(), 1, true),
                new LayoutPlacementSummaryItemDto(Guid.NewGuid(), Guid.NewGuid(), "SKU-002", "Sản phẩm 2", "8932", Guid.NewGuid(), "K02", "Kệ 2", Guid.NewGuid(), 2, false)
            ]);

        var placements = Substitute.For<IProductPlacementRepository>();
        placements.GetLayoutPlacementsSummaryAsync(storeId, layoutId, Arg.Any<CancellationToken>()).Returns(dto);

        var policy = Substitute.For<IStoreAccessPolicy>();
        policy.EnforceStoreAccess(null).Returns(Result<Guid>.Success(storeId));

        var handler = new GetLayoutPlacementsQueryHandler(placements, policy);
        var res = await handler.Handle(new GetLayoutPlacementsQuery(layoutId), default);

        res.IsSuccess.Should().BeTrue();
        res.Value!.TotalCount.Should().Be(2);
        res.Value.Items.Should().HaveCount(2);
    }

    [Fact]
    public async Task Scale_BulkAssign_and_Import_handle_300_skus_across_30_shelves_correctly()
    {
        var storeId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var now = DateTime.UtcNow;

        var layout = StoreLayout.Create(storeId, 1, "Scale Warehouse", 40, 30, actorId, now).Value;
        var levels = new List<(Shelf Shelf, ShelfLevel Level1, ShelfLevel Level2)>();

        for (int i = 0; i < 30; i++)
        {
            int col = i % 10;
            int row = i / 10;
            var shelf = new Shelf(layout.Id, null, $"K{i + 1:D2}", $"Kệ {i + 1}", col * 4, row * 4, 2, 2, ShelfOrientation.North, now);
            var lvl1 = shelf.AddLevel(1, "Tầng 1", 1);
            var lvl2 = shelf.AddLevel(2, "Tầng 2", 2);
            layout.AddShelf(shelf, layout.Revision, now);
            levels.Add((shelf, lvl1, lvl2));
        }
        layout.Publish(actorId, layout.Revision, now);

        var allSkus = Enumerable.Range(1, 300)
            .Select(i => CreateActiveSku(storeId, $"SKU-{i:D4}", $"8930000{i:D4}", 10000m + i * 100))
            .ToList();

        var layouts = Substitute.For<IStoreLayoutRepository>();
        layouts.GetByIdAsync(layout.Id, true, Arg.Any<CancellationToken>()).Returns(layout);

        var skusRepo = Substitute.For<ISkuRepository>();
        skusRepo.GetByIdsWithProductAsync(Arg.Any<IEnumerable<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(allSkus);
        skusRepo.GetByStoreIdAsync(storeId, Arg.Any<CancellationToken>()).Returns(allSkus);

        var policy = Substitute.For<IStoreAccessPolicy>();
        policy.CanAccessStore(storeId).Returns(true);
        var user = Substitute.For<ICurrentUser>();
        user.EmployeeId.Returns(actorId);

        // 1. Bulk assign 150 SKUs onto Level 1 across 30 shelves (5 per shelf)
        var bulkItems = allSkus.Take(150)
            .Select((s, idx) => new BulkAssignPlacementItem(levels[idx % 30].Level1.Id, s.Id, true, $"Lô {idx}"))
            .ToList();

        var bulkHandler = new BulkAssignProductPlacementsCommandHandler(
            layouts, Substitute.For<IProductPlacementRepository>(), skusRepo, Substitute.For<IUnitOfWork>(), policy, user);
        var swBulk = System.Diagnostics.Stopwatch.StartNew();
        var bulkRes = await bulkHandler.Handle(new BulkAssignProductPlacementsCommand(layout.Id, layout.Revision, bulkItems), default);
        swBulk.Stop();

        bulkRes.IsSuccess.Should().BeTrue();
        bulkRes.Value!.SuccessCount.Should().Be(150);
        bulkRes.Value.FailureCount.Should().Be(0);
        swBulk.ElapsedMilliseconds.Should().BeLessThan(2000);

        // 2. CSV Import remaining 150 SKUs onto Level 2 across 30 shelves + 1 duplicate row from batch 1
        var csv = new StringBuilder();
        csv.AppendLine("Barcode hoặc SKU,Mã kệ,Số tầng,Vị trí chính,Ghi chú");
        for (int i = 150; i < 300; i++)
        {
            var s = allSkus[i];
            var shelfCode = levels[i % 30].Shelf.Code;
            csv.AppendLine($"{s.Barcode},{shelfCode},2,true,Import {i}");
        }
        // Duplicate existing item from step 1
        csv.AppendLine($"{allSkus[0].Barcode},{levels[0].Shelf.Code},1,false,Trùng");

        var csvBytes = Encoding.UTF8.GetBytes(csv.ToString());
        var importHandler = new ImportProductPlacementsCommandHandler(
            layouts, Substitute.For<IProductPlacementRepository>(), skusRepo, Substitute.For<IUnitOfWork>(), policy, user, Substitute.For<IExcelReader>());

        var swImport = System.Diagnostics.Stopwatch.StartNew();
        var importRes = await importHandler.Handle(new ImportProductPlacementsCommand(layout.Id, layout.Revision, "scale_300.csv", csvBytes), default);
        swImport.Stop();

        importRes.IsSuccess.Should().BeTrue();
        importRes.Value!.TotalRows.Should().Be(151);
        importRes.Value.SuccessCount.Should().Be(150);
        importRes.Value.FailureCount.Should().Be(1);
        swImport.ElapsedMilliseconds.Should().BeLessThan(2000);
    }
}
