using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using POS.Contracts.V1.Common;
using POS.Contracts.V1.Inventory;
using POS.Contracts.V1.Products;
using POS.Contracts.V1.StoreLayouts;
using POS.WinUI.Core.ApiClients;
using POS.WinUI.Core.Services;
using POS.WinUI.ViewModels.SmartStore;
using POS.WinUI.ViewModels.SmartStore.Models;

namespace POS.WinUI.Tests.SmartStore;

public sealed class SmartStoreViewModelTests
{
    private static readonly Guid StoreId = Guid.NewGuid();
    private static readonly Guid LayoutId = Guid.NewGuid();

    private static SessionService CreateSession(params string[] permissions)
    {
        var session = new SessionService();
        session.SetSession(
            "token",
            "refresh",
            Guid.NewGuid().ToString(),
            "Manager",
            "Cashier",
            StoreId.ToString(),
            "Store 1",
            isChainOwner: false,
            permissions: permissions);
        return session;
    }

    private static StoreLayoutDetailModel CreateSampleLayout(string status = "Active")
    {
        var layout = new StoreLayoutDetailModel
        {
            Id = LayoutId,
            StoreId = StoreId,
            VersionNumber = 1,
            Name = "Mặt bằng chính",
            GridWidth = 10,
            GridHeight = 8,
            Status = status,
            Revision = 5
        };

        for (int y = 0; y < layout.GridHeight; y++)
        {
            for (int x = 0; x < layout.GridWidth; x++)
            {
                layout.Cells.Add(new StoreLayoutCellModel
                {
                    Id = Guid.NewGuid(),
                    X = x,
                    Y = y,
                    CellType = (x == 0 && y == 0) ? "Entrance" : (x == 1 && y == 1 ? "Blocked" : "Walkway"),
                    TraversalCost = 1
                });
            }
        }

        var shelf = new ShelfModel
        {
            Id = Guid.NewGuid(),
            LayoutId = LayoutId,
            Code = "K01",
            Name = "Kệ 1",
            PositionX = 2,
            PositionY = 1,
            Width = 3,
            Height = 2,
            Orientation = "North",
            Status = "Active"
        };
        shelf.Levels.Add(new ShelfLevelModel
        {
            Id = Guid.NewGuid(),
            ShelfId = shelf.Id,
            LevelNumber = 1,
            Label = "Tầng 1",
            SortOrder = 1
        });
        shelf.Levels.Add(new ShelfLevelModel
        {
            Id = Guid.NewGuid(),
            ShelfId = shelf.Id,
            LevelNumber = 2,
            Label = "Ngăn trên",
            SortOrder = 2
        });
        layout.Shelves.Add(shelf);

        layout.Zones.Add(new StoreZoneModel
        {
            Id = Guid.NewGuid(),
            LayoutId = LayoutId,
            Code = "Z1",
            Name = "Đồ uống",
            Color = "#3B82F6",
            PositionX = 0,
            PositionY = 0,
            Width = 6,
            Height = 4
        });

        return layout;
    }

    [Fact]
    public void ShelfLevel_and_Shelf_display_labels_avoid_duplicate_and_show_width_by_height()
    {
        var level1 = new ShelfLevelModel { LevelNumber = 1, Label = "Tầng 1" };
        var level2 = new ShelfLevelModel { LevelNumber = 2, Label = "Ngăn mát" };
        var shelf = new ShelfModel { Width = 3, Height = 2 };
        var zone = new StoreZoneModel { Width = 6, Height = 4 };
        var shelfItem = new ShelfPlacementDisplayItem(Guid.NewGuid(), Guid.NewGuid(), "SKU1", "SP 1", "123", true, null, 1, "Tầng 1");

        Assert.Equal("Tầng 1", level1.DisplayTitle);
        Assert.Equal("Tầng 2 - Ngăn mát", level2.DisplayTitle);
        Assert.Equal("3m × 2m (6 ô)", shelf.SizeDisplay);
        Assert.Equal("6m × 4m (24 ô)", zone.SizeDisplay);
        Assert.Equal("Tầng 1", shelfItem.DisplayLevel);
    }

    [Fact]
    public async Task LookupBarcode_reads_real_sell_price_from_catalog_never_zero_from_stock()
    {
        var skuId = Guid.NewGuid();
        var prodId = Guid.NewGuid();
        var handler = new FakeHttpHandler(req =>
        {
            var path = req.RequestUri!.AbsolutePath;
            if (path.EndsWith("/products/pos-catalog"))
            {
                var item = new PosCatalogItemResponse(skuId, prodId, "Sữa tươi 1L", "MILK-01", "893111", 34500m, 25000m, 8m, 12m, "Hộp", Guid.NewGuid(), "Sữa", null);
                return OkJson(new PagedResponse<PosCatalogItemResponse>([item], 1, 20, 1));
            }
            if (path.Contains("/product-placements/by-sku/"))
            {
                return OkJson(new ProductLocationsResponse(skuId, LayoutId, 1, false, []));
            }
            if (path.Contains("/product-placements/shelves/"))
            {
                return OkJson(new ShelfContentsResponse(Guid.NewGuid(), "K01", "Kệ 1", []));
            }
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://localhost/") };
        var session = CreateSession("product_placements:manage");
        var vm = new ProductPlacementViewModel(
            new ProductPlacementApiClient(http, session),
            new InventoryApiClient(http, session),
            new ProductApiClient(http, session),
            session);

        vm.Initialize(CreateSampleLayout("Active"));
        vm.BarcodeInput = "893111";
        await vm.LookupBarcodeCommand.ExecuteAsync(null);

        Assert.Equal(skuId, vm.ScannedSkuId);
        Assert.Equal(34500m, vm.ScannedSellPrice);
        Assert.Equal(12m, vm.ScannedStockQty);
        Assert.False(vm.HasLookupCandidates);
    }

    [Fact]
    public async Task LookupBarcode_does_not_auto_select_first_result_when_query_is_partial_or_name()
    {
        var sku1 = Guid.NewGuid();
        var sku2 = Guid.NewGuid();
        var handler = new FakeHttpHandler(req =>
        {
            var path = req.RequestUri!.AbsolutePath;
            if (path.EndsWith("/products/pos-catalog"))
            {
                var items = new[]
                {
                    new PosCatalogItemResponse(sku1, Guid.NewGuid(), "Trà xanh 0 độ", "TEA-01", "8932001", 10000m, 7000m, 8m, 5m, "Chai", Guid.NewGuid(), "Nước", null),
                    new PosCatalogItemResponse(sku2, Guid.NewGuid(), "Trà đào cam sả", "TEA-02", "8932002", 15000m, 9000m, 8m, 8m, "Chai", Guid.NewGuid(), "Nước", null)
                };
                return OkJson(new PagedResponse<PosCatalogItemResponse>(items, 1, 20, 2));
            }
            if (path.Contains("/product-placements/shelves/"))
                return OkJson(new ShelfContentsResponse(Guid.NewGuid(), "K01", "Kệ 1", []));
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://localhost/") };
        var session = CreateSession("product_placements:manage");
        var vm = new ProductPlacementViewModel(
            new ProductPlacementApiClient(http, session),
            new InventoryApiClient(http, session),
            new ProductApiClient(http, session),
            session);

        vm.Initialize(CreateSampleLayout("Active"));
        vm.BarcodeInput = "Trà";
        await vm.LookupBarcodeCommand.ExecuteAsync(null);

        Assert.Null(vm.ScannedSkuId);
        Assert.True(vm.HasLookupCandidates);
        Assert.Equal(2, vm.LookupCandidates.Count);
    }

    [Fact]
    public async Task Active_layout_allows_placement_editing_only_with_manage_permission_and_batch_assign_clears_succeeded()
    {
        var sku1 = Guid.NewGuid();
        var sku2 = Guid.NewGuid();
        string? lastLocationsUrl = null;

        var handler = new FakeHttpHandler(req =>
        {
            var path = req.RequestUri!.AbsolutePath;
            if (path.EndsWith("/products/pos-catalog"))
            {
                var q = req.RequestUri.Query;
                var item = q.Contains("SKU1")
                    ? new PosCatalogItemResponse(sku1, Guid.NewGuid(), "SP 1", "SKU1", "B1", 12000m, 8000m, 8m, 3m, "Cái", Guid.NewGuid(), "Cat", null)
                    : new PosCatalogItemResponse(sku2, Guid.NewGuid(), "SP 2", "SKU2", "B2", 18000m, 10000m, 8m, 4m, "Cái", Guid.NewGuid(), "Cat", null);
                return OkJson(new PagedResponse<PosCatalogItemResponse>([item], 1, 20, 1));
            }
            if (path.Contains("/product-placements/by-sku/"))
            {
                lastLocationsUrl = req.RequestUri.PathAndQuery;
                return OkJson(new ProductLocationsResponse(sku1, LayoutId, 1, false, []));
            }
            if (path.EndsWith("/product-placements/bulk-assign"))
            {
                return OkJson(new BulkAssignProductPlacementsResponse(
                    LayoutId,
                    6,
                    2,
                    1,
                    1,
                    [
                        new BulkAssignPlacementItemResultResponse(0, sku1, Guid.NewGuid(), true, Guid.NewGuid(), null),
                        new BulkAssignPlacementItemResultResponse(1, sku2, Guid.NewGuid(), false, null, "SKU2 đã tồn tại")
                    ]));
            }
            if (path.Contains("/product-placements/shelves/"))
                return OkJson(new ShelfContentsResponse(Guid.NewGuid(), "K01", "Kệ 1", []));
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://localhost/") };

        // Without manage permission -> read-only
        var readOnlySession = CreateSession("product_placements:read");
        var readOnlyVm = new ProductPlacementViewModel(
            new ProductPlacementApiClient(http, readOnlySession),
            new InventoryApiClient(http, readOnlySession),
            new ProductApiClient(http, readOnlySession),
            readOnlySession);
        readOnlyVm.Initialize(CreateSampleLayout("Active"));
        Assert.False(readOnlyVm.CanEdit);

        // With manage permission on Active layout -> editable
        var editSession = CreateSession("product_placements:manage");
        var vm = new ProductPlacementViewModel(
            new ProductPlacementApiClient(http, editSession),
            new InventoryApiClient(http, editSession),
            new ProductApiClient(http, editSession),
            editSession);
        vm.Initialize(CreateSampleLayout("Active"));
        Assert.True(vm.CanEdit);
        Assert.True(vm.IsActiveEditBannerVisible);

        // Verify GetBySku passes layoutId
        vm.BarcodeInput = "SKU1";
        await vm.LookupBarcodeCommand.ExecuteAsync(null);
        Assert.NotNull(lastLocationsUrl);
        Assert.Contains($"layoutId={LayoutId}", lastLocationsUrl);

        // Batch scan queue
        vm.SwitchPlacementTabCommand.Execute("Batch");
        vm.BatchScanInput = "SKU1";
        await vm.AddToBatchQueueCommand.ExecuteAsync(null);
        vm.BatchScanInput = "SKU2";
        await vm.AddToBatchQueueCommand.ExecuteAsync(null);
        Assert.Equal(2, vm.PendingBatchItems.Count);

        await vm.ConfirmBatchAssignCommand.ExecuteAsync(null);
        Assert.Equal(6, vm.LayoutRevision);
        var remaining = Assert.Single(vm.PendingBatchItems);
        Assert.Equal(sku2, remaining.SkuId);
        Assert.Equal("SKU2 đã tồn tại", remaining.ErrorMessage);
    }

    [Fact]
    public void LayoutEditor_validates_collisions_bounds_empty_spot_and_reachability()
    {
        using var http = new HttpClient(new FakeHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.OK))) { BaseAddress = new Uri("http://localhost/") };
        var session = CreateSession("store_layouts:manage");
        var editor = new LayoutEditorViewModel(new StoreLayoutApiClient(http, session));
        var layout = CreateSampleLayout("Draft");
        editor.Initialize(layout);

        // Collision with existing shelf K01 at (2,1)-(5,3)
        var (okOverlap, errOverlap) = editor.ValidateShelfPlacement(3, 2, 2, 2, null);
        Assert.False(okOverlap);
        Assert.Contains("chồng", errOverlap);

        // Collision with blocked cell at (1,1)
        var (okBlocked, errBlocked) = editor.ValidateShelfPlacement(1, 1, 1, 1, null);
        Assert.False(okBlocked);
        Assert.Contains("ô cấm", errBlocked);

        // Out of bounds
        var (okBounds, errBounds) = editor.ValidateShelfPlacement(9, 7, 3, 2, null);
        Assert.False(okBounds);
        Assert.Contains("ngoài lưới", errBounds);

        // Auto spot skips (0,0) Entrance, (1,1) Blocked, and (2,1..4,2) K01
        var spot = editor.FindFirstValidShelfPosition(2, 2);
        Assert.NotNull(spot);
        var (spotValid, _) = editor.ValidateShelfPlacement(spot!.Value.X, spot.Value.Y, 2, 2, null);
        Assert.True(spotValid);

        // Reachability: block all cells around (8,6) and check unreachable
        foreach (var c in layout.Cells.Where(c => (c.X == 7 && c.Y >= 6) || (c.Y == 5 && c.X >= 7)))
        {
            c.CellType = "Blocked";
        }
        Assert.Equal(false, editor.IsShelfReachableFromEntrance(8, 6, 2, 2, null));
        Assert.Equal(true, editor.IsShelfReachableFromEntrance(2, 1, 3, 2, layout.Shelves[0].Id));
    }

    [Fact]
    public async Task PickingRouteViewModel_sends_custom_start_cell_when_enabled()
    {
        PreviewPickingRouteRequest? captured = null;
        var handler = new FakeHttpHandler(req =>
        {
            if (req.RequestUri!.AbsolutePath.EndsWith("/route-preview"))
            {
                captured = req.Content!.ReadFromJsonAsync<PreviewPickingRouteRequest>().Result;
                return OkJson(new PickingRoutePreviewResponse(LayoutId, 1, new LayoutPointResponse(4, 5), [], [], [], [], "OK"));
            }
            if (req.RequestUri.AbsolutePath.Contains("/product-placements/shelves/"))
                return OkJson(new ShelfContentsResponse(Guid.NewGuid(), "K01", "Kệ 1", []));
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://localhost/") };
        var session = CreateSession();
        var vm = new PickingRouteViewModel(
            new StoreLayoutApiClient(http, session),
            new InventoryApiClient(http, session),
            new ProductApiClient(http, session),
            new ProductPlacementApiClient(http, session));

        vm.Initialize(CreateSampleLayout("Active"));
        vm.SelectedItems.Add(new PickingRouteItemModel { SkuId = Guid.NewGuid(), SkuCode = "S1", ProductName = "P1", Quantity = 1 });
        vm.SelectStartCellFromMapCommand.Execute(new CanvasCellVisual { X = 4, Y = 5, CellType = "Walkway" });

        await vm.CalculateRouteCommand.ExecuteAsync(null);

        Assert.NotNull(captured);
        Assert.NotNull(captured!.StartCell);
        Assert.Equal(4, captured.StartCell!.X);
        Assert.Equal(5, captured.StartCell.Y);
    }

    [Fact]
    public async Task PickingRouteViewModel_loads_30_shelves_and_300_skus_via_single_aggregated_request()
    {
        int aggregatedCalls = 0;
        int perShelfCalls = 0;

        var layout = CreateSampleLayout("Active");
        layout.Shelves.Clear();
        for (int i = 0; i < 30; i++)
        {
            layout.Shelves.Add(new ShelfModel
            {
                Id = Guid.NewGuid(),
                LayoutId = LayoutId,
                Code = $"K{i + 1:D2}",
                Name = $"Kệ {i + 1}",
                PositionX = (i % 10) * 3,
                PositionY = (i / 10) * 3,
                Width = 2,
                Height = 2
            });
        }

        var items = Enumerable.Range(1, 300)
            .Select(i =>
            {
                var shelf = layout.Shelves[i % 30];
                return new LayoutPlacementSummaryItemResponse(
                    Guid.NewGuid(),
                    Guid.NewGuid(),
                    $"SKU-{i:D4}",
                    $"Hàng hóa {i}",
                    $"893{i:D6}",
                    shelf.Id,
                    shelf.Code,
                    shelf.Name,
                    Guid.NewGuid(),
                    (i % 2) + 1,
                    true);
            })
            .ToList();

        var handler = new FakeHttpHandler(req =>
        {
            var path = req.RequestUri!.AbsolutePath;
            if (path.EndsWith($"/product-placements/layouts/{LayoutId}"))
            {
                aggregatedCalls++;
                return OkJson(new LayoutPlacementsSummaryResponse(LayoutId, items.Count, items));
            }
            if (path.Contains("/product-placements/shelves/"))
            {
                perShelfCalls++;
                return OkJson(new ShelfContentsResponse(Guid.NewGuid(), "K01", "Kệ 1", []));
            }
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://localhost/") };
        var session = CreateSession();
        var vm = new PickingRouteViewModel(
            new StoreLayoutApiClient(http, session),
            new InventoryApiClient(http, session),
            new ProductApiClient(http, session),
            new ProductPlacementApiClient(http, session));

        var sw = System.Diagnostics.Stopwatch.StartNew();
        await vm.LoadPlacedProductsAsync(layout);
        sw.Stop();

        Assert.Equal(1, aggregatedCalls);
        Assert.Equal(0, perShelfCalls);
        Assert.Equal(300, vm.AvailablePlacedProducts.Count);
        Assert.True(sw.ElapsedMilliseconds < 2000);
    }

    [Fact]
    public async Task ProductPlacementViewModel_filters_30_shelves_and_300_shelf_skus_cleanly()
    {
        var layout = CreateSampleLayout("Active");
        layout.Shelves.Clear();
        for (int i = 0; i < 30; i++)
        {
            var s = new ShelfModel
            {
                Id = Guid.NewGuid(),
                LayoutId = LayoutId,
                Code = $"K{i + 1:D2}",
                Name = i == 19 ? "Kệ Sữa Đặc Biệt" : $"Kệ hàng {i + 1}",
                PositionX = 1,
                PositionY = 1,
                Width = 2,
                Height = 2
            };
            s.Levels.Add(new ShelfLevelModel { Id = Guid.NewGuid(), ShelfId = s.Id, LevelNumber = 1, SortOrder = 1 });
            s.Levels.Add(new ShelfLevelModel { Id = Guid.NewGuid(), ShelfId = s.Id, LevelNumber = 2, SortOrder = 2 });
            layout.Shelves.Add(s);
        }

        var lvl1Skus = Enumerable.Range(1, 150)
            .Select(i => new ShelfSkuContentResponse(Guid.NewGuid(), Guid.NewGuid(), $"MILK-{i:D3}", $"Sữa tươi {i}", $"8931{i:D4}", true, null))
            .ToList();
        var lvl2Skus = Enumerable.Range(151, 150)
            .Select(i => new ShelfSkuContentResponse(Guid.NewGuid(), Guid.NewGuid(), $"DRINK-{i:D3}", $"Nước ngọt {i}", $"8932{i:D4}", false, null))
            .ToList();

        var handler = new FakeHttpHandler(req =>
        {
            if (req.RequestUri!.AbsolutePath.Contains("/product-placements/shelves/"))
            {
                return OkJson(new ShelfContentsResponse(
                    layout.Shelves[0].Id,
                    "K01",
                    "Kệ hàng 1",
                    [
                        new ShelfLevelContentsResponse(layout.Shelves[0].Levels[0].Id, 1, "Tầng 1", lvl1Skus),
                        new ShelfLevelContentsResponse(layout.Shelves[0].Levels[1].Id, 2, "Tầng 2", lvl2Skus)
                    ]));
            }
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://localhost/") };
        var session = CreateSession("product_placements:manage");
        var vm = new ProductPlacementViewModel(
            new ProductPlacementApiClient(http, session),
            new InventoryApiClient(http, session),
            new ProductApiClient(http, session),
            session);

        vm.Initialize(layout);
        await vm.LoadShelfContentsAsync(layout.Shelves[0].Id);

        Assert.Equal(30, vm.AvailableShelves.Count);
        Assert.Equal(300, vm.ShelfPlacements.Count);

        // Filter shelf dropdown among 30 shelves
        vm.ShelfSearchText = "Đặc Biệt";
        var matchedShelf = Assert.Single(vm.AvailableShelves);
        Assert.Equal("K20", matchedShelf.Code);

        // Filter 300 SKUs on shelf by level + keyword
        vm.SelectedLevelFilter = vm.LevelFilterOptions.First(o => o.LevelNumber == 2);
        Assert.Equal(150, vm.ShelfPlacements.Count);

        vm.ShelfContentSearchText = "DRINK-299";
        var matchedSku = Assert.Single(vm.ShelfPlacements);
        Assert.Equal("DRINK-299", matchedSku.SkuCode);
    }

    private static HttpResponseMessage OkJson<T>(T data)
        => new(HttpStatusCode.OK) { Content = JsonContent.Create(ApiResponse<T>.Ok(data)) };

    private sealed class FakeHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(respond(request));
    }
}
