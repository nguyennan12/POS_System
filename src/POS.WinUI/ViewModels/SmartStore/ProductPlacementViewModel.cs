using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using POS.Contracts.V1.StoreLayouts;
using POS.WinUI.Core.ApiClients;
using POS.WinUI.Core.Services;
using POS.WinUI.ViewModels.SmartStore.Models;

namespace POS.WinUI.ViewModels.SmartStore;

public partial class ProductPlacementViewModel : ObservableObject
{
    private readonly ProductPlacementApiClient _placementClient;
    private readonly InventoryApiClient _inventoryClient;
    private readonly ProductApiClient _productClient;
    private readonly SessionService _session;

    private readonly List<ShelfModel> _allShelves = [];
    private readonly List<ShelfPlacementDisplayItem> _allShelfPlacements = [];
    private readonly Dictionary<Guid, string> _levelDisplayMap = [];

    [ObservableProperty] private Guid _layoutId;
    [ObservableProperty] private int _layoutRevision;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsReadOnlyBannerVisible))]
    [NotifyPropertyChangedFor(nameof(IsActiveEditBannerVisible))]
    private bool _canEdit = true;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsActiveEditBannerVisible))]
    private bool _isActiveLayout;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsReadOnlyBannerVisible))]
    private bool _isArchivedLayout;

    public bool IsReadOnlyBannerVisible => !CanEdit;
    public bool IsActiveEditBannerVisible => CanEdit && IsActiveLayout;
    public bool HasPlacementManagePermission =>
        _session.HasPermission("product_placements:manage") || _session.IsOwner || _session.IsStoreManager;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSingleTab))]
    [NotifyPropertyChangedFor(nameof(IsBatchTab))]
    [NotifyPropertyChangedFor(nameof(IsImportTab))]
    [NotifyPropertyChangedFor(nameof(IsHistoryTab))]
    private string _activePlacementTab = "Single"; // Single, Batch, Import, History

    public bool IsSingleTab => ActivePlacementTab == "Single";
    public bool IsBatchTab => ActivePlacementTab == "Batch";
    public bool IsImportTab => ActivePlacementTab == "Import";
    public bool IsHistoryTab => ActivePlacementTab == "History";

    [ObservableProperty] private string _barcodeInput = string.Empty;
    [ObservableProperty] private bool _isLookingUp;
    [ObservableProperty] private bool _isSaving;
    [ObservableProperty] private string? _errorMessage;
    [ObservableProperty] private string? _successMessage;

    // Candidate picker (no blind first-item auto-select when ambiguous)
    public ObservableCollection<SkuLookupCandidate> LookupCandidates { get; } = [];
    [ObservableProperty] private bool _hasLookupCandidates;

    // Scanned product details
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasScannedSku))]
    private Guid? _scannedSkuId;

    public bool HasScannedSku => ScannedSkuId.HasValue;
    [ObservableProperty] private string? _scannedSkuCode;
    [ObservableProperty] private string? _scannedProductName;
    [ObservableProperty] private string? _scannedBarcode;
    [ObservableProperty] private decimal _scannedSellPrice;
    [ObservableProperty] private decimal _scannedStockQty;

    // Shelf & Level target
    [ObservableProperty] private string _shelfSearchText = string.Empty;
    [ObservableProperty] private ShelfModel? _selectedShelf;
    [ObservableProperty] private ShelfLevelModel? _selectedShelfLevel;
    [ObservableProperty] private bool _isPrimary = true;
    [ObservableProperty] private string? _placementNote;

    // Shelf Contents filter
    [ObservableProperty] private string _shelfContentSearchText = string.Empty;
    [ObservableProperty] private ShelfLevelFilterOption? _selectedLevelFilter;
    public ObservableCollection<ShelfLevelFilterOption> LevelFilterOptions { get; } = [];

    // Move placement modal/panel state
    [ObservableProperty] private bool _isMoveModalOpen;
    [ObservableProperty] private Guid _movePlacementId;
    [ObservableProperty] private string _moveProductName = string.Empty;
    [ObservableProperty] private string _moveSourceSummary = string.Empty;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MovePreviewSummary))]
    private ShelfModel? _moveTargetShelf;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MovePreviewSummary))]
    private ShelfLevelModel? _moveTargetLevel;
    [ObservableProperty] private string? _moveNote;
    public ObservableCollection<ShelfLevelModel> MoveTargetLevels { get; } = [];
    public string MovePreviewSummary => MoveTargetShelf != null && MoveTargetLevel != null
        ? $"{MoveSourceSummary}  →  Đích: {MoveTargetShelf.Code} - {MoveTargetLevel.DisplayTitle}"
        : $"{MoveSourceSummary}  →  (Chọn kệ & tầng đích)";

    // Batch Scan Queue
    [ObservableProperty] private string _batchScanInput = string.Empty;
    [ObservableProperty] private bool _batchDefaultIsPrimary = true;
    [ObservableProperty] private string? _batchDefaultNote;
    public ObservableCollection<BatchPlacementQueueItem> PendingBatchItems { get; } = [];

    // Placement Table Import (Excel / CSV)
    [ObservableProperty] private string _pendingImportFilePath = string.Empty;
    [ObservableProperty] private string _importSummaryText = string.Empty;
    [ObservableProperty] private bool _hasImportPreview;
    [ObservableProperty] private bool _canConfirmImport;
    public ObservableCollection<PlacementImportPreviewRowResponse> ImportPreviewRows { get; } = [];
    public ObservableCollection<string> ImportErrors { get; } = [];

    // Placement History
    public ObservableCollection<PlacementHistoryDisplayItem> PlacementHistory { get; } = [];
    [ObservableProperty] private int _historyPage = 1;
    [ObservableProperty] private int _historyTotalCount;
    [ObservableProperty] private bool _hasNextHistoryPage;
    [ObservableProperty] private bool _hasPrevHistoryPage;

    public ObservableCollection<ShelfModel> AvailableShelves { get; } = [];
    public ObservableCollection<ShelfLevelModel> AvailableLevels { get; } = [];
    public ObservableCollection<ExistingLocationDisplayItem> ExistingLocations { get; } = [];
    public ObservableCollection<ShelfPlacementDisplayItem> ShelfPlacements { get; } = [];

    public event Action<int>? PlacementMutated;

    public ProductPlacementViewModel(
        ProductPlacementApiClient placementClient,
        InventoryApiClient inventoryClient,
        ProductApiClient productClient,
        SessionService session)
    {
        _placementClient = placementClient;
        _inventoryClient = inventoryClient;
        _productClient = productClient;
        _session = session;
    }

    public void Initialize(StoreLayoutDetailModel layout, ShelfModel? preselectedShelf = null)
    {
        LayoutId = layout.Id;
        LayoutRevision = layout.Revision;
        IsActiveLayout = layout.IsActive;
        IsArchivedLayout = layout.IsArchived;
        CanEdit = (layout.IsDraft || layout.IsActive) && HasPlacementManagePermission;

        _allShelves.Clear();
        _levelDisplayMap.Clear();
        foreach (var shelf in layout.Shelves)
        {
            _allShelves.Add(shelf);
            foreach (var lvl in shelf.Levels)
            {
                _levelDisplayMap[lvl.Id] = $"{shelf.Code} - {lvl.DisplayTitle}";
            }
        }

        ApplyShelfFilter();

        var targetShelf = preselectedShelf ?? SelectedShelf;
        SelectedShelf = targetShelf != null
            ? AvailableShelves.FirstOrDefault(s => s.Id == targetShelf.Id) ?? AvailableShelves.FirstOrDefault()
            : AvailableShelves.FirstOrDefault();

        UpdateAvailableLevels();
        ClearForm();

        if (layout.IsArchived)
        {
            ErrorMessage = "Mặt bằng đã lưu trữ ở chế độ Chỉ đọc. Vui lòng chọn mặt bằng Active hoặc Bản thảo.";
        }
        else if (!HasPlacementManagePermission)
        {
            ErrorMessage = "Tài khoản chưa được cấp quyền 'product_placements:manage' để sửa vị trí SKU.";
        }
    }

    [RelayCommand]
    public void SwitchPlacementTab(string tab)
    {
        ActivePlacementTab = tab;
        if (tab == "History" && ScannedSkuId.HasValue)
        {
            _ = LoadPlacementHistoryAsync(1);
        }
    }

    partial void OnShelfSearchTextChanged(string value)
    {
        ApplyShelfFilter();
    }

    private void ApplyShelfFilter()
    {
        var currentId = SelectedShelf?.Id;
        AvailableShelves.Clear();
        var kw = ShelfSearchText.Trim();
        var filtered = string.IsNullOrWhiteSpace(kw)
            ? _allShelves
            : _allShelves.Where(s =>
                s.Code.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                s.Name.Contains(kw, StringComparison.OrdinalIgnoreCase)).ToList();

        foreach (var shelf in filtered)
        {
            AvailableShelves.Add(shelf);
        }

        if (currentId.HasValue)
        {
            var match = AvailableShelves.FirstOrDefault(s => s.Id == currentId.Value);
            if (match != null) SelectedShelf = match;
        }
    }

    partial void OnSelectedShelfChanged(ShelfModel? value)
    {
        UpdateAvailableLevels();
        if (value != null)
        {
            _ = LoadShelfContentsAsync(value.Id);
        }
        else
        {
            _allShelfPlacements.Clear();
            ShelfPlacements.Clear();
        }
    }

    partial void OnShelfContentSearchTextChanged(string value) => ApplyShelfContentsFilter();
    partial void OnSelectedLevelFilterChanged(ShelfLevelFilterOption? value) => ApplyShelfContentsFilter();

    private void UpdateAvailableLevels()
    {
        AvailableLevels.Clear();
        LevelFilterOptions.Clear();
        LevelFilterOptions.Add(new ShelfLevelFilterOption(null, "Tất cả tầng"));

        if (SelectedShelf != null)
        {
            foreach (var lvl in SelectedShelf.Levels.OrderBy(l => l.SortOrder).ThenBy(l => l.LevelNumber))
            {
                AvailableLevels.Add(lvl);
                LevelFilterOptions.Add(new ShelfLevelFilterOption(lvl.LevelNumber, lvl.DisplayTitle));
            }
        }
        SelectedShelfLevel = AvailableLevels.FirstOrDefault();
        SelectedLevelFilter = LevelFilterOptions.FirstOrDefault();
    }

    public async Task LoadShelfContentsAsync(Guid shelfId)
    {
        try
        {
            _allShelfPlacements.Clear();
            var res = await _placementClient.GetShelfContentsAsync(shelfId);
            if (res?.Success == true && res.Data != null)
            {
                foreach (var lvl in res.Data.Levels)
                {
                    foreach (var sku in lvl.SkuPlacements)
                    {
                        _allShelfPlacements.Add(new ShelfPlacementDisplayItem(
                            sku.PlacementId,
                            sku.SkuId,
                            sku.SkuCode,
                            sku.ProductName,
                            sku.Barcode,
                            sku.IsPrimary,
                            sku.Note,
                            lvl.LevelNumber,
                            lvl.Label,
                            SelectedShelf?.Code ?? res.Data.ShelfCode,
                            lvl.LevelId));
                    }
                }
            }
            ApplyShelfContentsFilter();
        }
        catch
        {
            // Ignore background refresh errors
        }
    }

    private void ApplyShelfContentsFilter()
    {
        ShelfPlacements.Clear();
        var kw = ShelfContentSearchText.Trim();
        var levelNum = SelectedLevelFilter?.LevelNumber;

        foreach (var item in _allShelfPlacements)
        {
            if (levelNum.HasValue && item.LevelNumber != levelNum.Value) continue;

            if (!string.IsNullOrWhiteSpace(kw) &&
                !item.ProductName.Contains(kw, StringComparison.OrdinalIgnoreCase) &&
                !item.SkuCode.Contains(kw, StringComparison.OrdinalIgnoreCase) &&
                !(item.Barcode?.Contains(kw, StringComparison.OrdinalIgnoreCase) ?? false))
            {
                continue;
            }

            ShelfPlacements.Add(item);
        }
    }

    public void PreselectShelf(ShelfModel shelf)
    {
        var match = AvailableShelves.FirstOrDefault(s => s.Id == shelf.Id);
        if (match != null)
        {
            SelectedShelf = match;
        }
        else
        {
            if (!_allShelves.Any(s => s.Id == shelf.Id))
                _allShelves.Add(shelf);
            AvailableShelves.Add(shelf);
            SelectedShelf = shelf;
        }
    }

    [RelayCommand]
    public async Task LookupBarcodeAsync()
    {
        var code = BarcodeInput.Trim();
        if (string.IsNullOrWhiteSpace(code)) return;

        await LookupInternalAsync(code, addToBatchOnExactMatch: false);
    }

    [RelayCommand]
    public async Task AddToBatchQueueAsync()
    {
        var code = BatchScanInput.Trim();
        if (string.IsNullOrWhiteSpace(code)) return;

        await LookupInternalAsync(code, addToBatchOnExactMatch: true);
    }

    private async Task LookupInternalAsync(string code, bool addToBatchOnExactMatch)
    {
        IsLookingUp = true;
        ErrorMessage = null;
        SuccessMessage = null;
        LookupCandidates.Clear();
        HasLookupCandidates = false;

        try
        {
            var storeGuid = Guid.TryParse(_session.StoreId, out var g) ? g : (Guid?)null;
            var candidates = await SearchSkuCandidatesAsync(code, storeGuid);

            if (candidates.Count == 0)
            {
                ErrorMessage = $"Không tìm thấy sản phẩm có mã, barcode hoặc tên khớp '{code}'.";
                if (!addToBatchOnExactMatch) ScannedSkuId = null;
                return;
            }

            // Chỉ tự động chọn khi khớp chính xác Barcode hoặc SkuCode; không tự chọn bừa kết quả đầu tiên khi gõ một phần/tên gần giống
            var exactMatches = candidates.Where(c =>
                string.Equals(c.Barcode, code, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(c.SkuCode, code, StringComparison.OrdinalIgnoreCase)).ToList();

            if (exactMatches.Count == 1)
            {
                if (addToBatchOnExactMatch)
                {
                    EnqueueBatchCandidate(exactMatches[0]);
                    BatchScanInput = string.Empty;
                }
                else
                {
                    await SelectLookupCandidateAsync(exactMatches[0]);
                }
                return;
            }

            foreach (var c in candidates)
            {
                LookupCandidates.Add(c);
            }
            HasLookupCandidates = true;
            if (!addToBatchOnExactMatch)
            {
                ScannedSkuId = null;
                ScannedProductName = null;
            }
            SuccessMessage = $"Tìm thấy {candidates.Count} kết quả phù hợp '{code}'. Vui lòng chọn đúng SKU bên dưới.";
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Lỗi tra cứu: {ex.Message}";
        }
        finally
        {
            IsLookingUp = false;
        }
    }

    private async Task<List<SkuLookupCandidate>> SearchSkuCandidatesAsync(string code, Guid? storeGuid)
    {
        var list = new List<SkuLookupCandidate>();

        // 1. Catalog search FIRST (has real SellPrice + QtyOnHand)
        var catRes = await _productClient.GetPosCatalogAsync(search: code, pageNumber: 1, pageSize: 20, storeId: storeGuid);
        if (catRes?.Success == true && catRes.Data?.Items != null && catRes.Data.Items.Count > 0)
        {
            foreach (var item in catRes.Data.Items)
            {
                list.Add(new SkuLookupCandidate(
                    item.SkuId,
                    item.SkuCode,
                    item.ProductName,
                    item.Barcode,
                    item.SellPrice,
                    item.QtyOnHand));
            }
            return list;
        }

        // 2. Direct barcode lookup endpoint (has real SellPrice + QtyOnHand)
        try
        {
            var barcodeRes = await _productClient.GetSkuByBarcodeAsync(code);
            if (barcodeRes?.Success == true && barcodeRes.Data != null)
            {
                var d = barcodeRes.Data;
                list.Add(new SkuLookupCandidate(d.Id, d.SkuCode, d.ProductName, d.Barcode, d.SellPrice, d.QtyOnHand));
                return list;
            }
        }
        catch
        {
            // Continue to fallback
        }

        // 3. Fallback: Stock search, then enrich SellPrice from SkuById (never hardcode 0)
        var stockRes = await _inventoryClient.GetStockAsync(search: code, pageNumber: 1, pageSize: 10, storeId: storeGuid);
        if ((stockRes?.Success != true || stockRes.Data?.Items == null || stockRes.Data.Items.Count == 0) && storeGuid.HasValue)
        {
            stockRes = await _inventoryClient.GetStockAsync(search: code, pageNumber: 1, pageSize: 10);
        }

        if (stockRes?.Success == true && stockRes.Data?.Items != null && stockRes.Data.Items.Count > 0)
        {
            foreach (var s in stockRes.Data.Items)
            {
                decimal sellPrice = 0;
                try
                {
                    var skuRes = await _productClient.GetSkuByIdAsync(s.SkuId);
                    if (skuRes?.Success == true && skuRes.Data != null)
                    {
                        sellPrice = skuRes.Data.SellPrice;
                    }
                }
                catch
                {
                    // Keep 0 only if SKU endpoint fails
                }

                list.Add(new SkuLookupCandidate(s.SkuId, s.SkuCode, s.ProductName, s.Barcode, sellPrice, s.QtyOnHand));
            }
        }

        return list;
    }

    [RelayCommand]
    public async Task SelectLookupCandidateAsync(SkuLookupCandidate? candidate)
    {
        if (candidate == null) return;

        LookupCandidates.Clear();
        HasLookupCandidates = false;

        if (IsBatchTab)
        {
            EnqueueBatchCandidate(candidate);
            BatchScanInput = string.Empty;
            return;
        }

        ScannedSkuId = candidate.SkuId;
        ScannedSkuCode = candidate.SkuCode;
        ScannedProductName = candidate.ProductName;
        ScannedBarcode = candidate.Barcode;
        ScannedSellPrice = candidate.SellPrice;
        ScannedStockQty = candidate.QtyOnHand;
        ErrorMessage = null;

        await LoadExistingLocationsAsync(candidate.SkuId);
        if (IsHistoryTab)
        {
            await LoadPlacementHistoryAsync(1);
        }
    }

    private void EnqueueBatchCandidate(SkuLookupCandidate candidate)
    {
        if (SelectedShelf == null || SelectedShelfLevel == null)
        {
            ErrorMessage = "Vui lòng chọn kệ hàng và tầng kệ trước khi quét vào danh sách chờ.";
            return;
        }

        if (PendingBatchItems.Any(i => i.SkuId == candidate.SkuId && i.ShelfLevelId == SelectedShelfLevel.Id))
        {
            ErrorMessage = $"SKU '{candidate.SkuCode}' đã có trong danh sách chờ cho {SelectedShelf.Code} - {SelectedShelfLevel.DisplayTitle}.";
            return;
        }

        if (_allShelfPlacements.Any(p => p.SkuId == candidate.SkuId && p.LevelNumber == SelectedShelfLevel.LevelNumber))
        {
            ErrorMessage = $"SKU '{candidate.SkuCode}' đã được gán tại {SelectedShelf.Code} - {SelectedShelfLevel.DisplayTitle} rồi.";
            return;
        }

        PendingBatchItems.Add(new BatchPlacementQueueItem(
            candidate.SkuId,
            candidate.SkuCode,
            candidate.ProductName,
            candidate.Barcode,
            candidate.SellPrice,
            SelectedShelf.Id,
            SelectedShelf.Code,
            SelectedShelfLevel.Id,
            SelectedShelfLevel.DisplayTitle,
            BatchDefaultIsPrimary,
            BatchDefaultNote));

        SuccessMessage = $"Đã thêm '{candidate.ProductName}' ({candidate.SkuCode}) vào danh sách chờ.";
    }

    [RelayCommand]
    public void RemoveBatchItem(BatchPlacementQueueItem? item)
    {
        if (item != null) PendingBatchItems.Remove(item);
    }

    [RelayCommand]
    public void ClearBatchQueue()
    {
        PendingBatchItems.Clear();
    }

    [RelayCommand]
    public async Task ConfirmBatchAssignAsync()
    {
        if (!CanEdit)
        {
            ErrorMessage = "Bạn không có quyền hoặc mặt bằng đang ở chế độ Chỉ đọc.";
            return;
        }

        if (PendingBatchItems.Count == 0)
        {
            ErrorMessage = "Danh sách chờ gán đang trống.";
            return;
        }

        IsSaving = true;
        ErrorMessage = null;
        SuccessMessage = null;

        try
        {
            var req = new BulkAssignProductPlacementsRequest(
                LayoutId,
                LayoutRevision,
                PendingBatchItems.Select(i => new BulkAssignPlacementItemRequest(
                    i.ShelfLevelId,
                    i.SkuId,
                    i.IsPrimary,
                    i.Note)).ToList());

            var res = await _placementClient.BulkAssignAsync(req);
            if (res?.Success == true && res.Data != null)
            {
                LayoutRevision = res.Data.NewRevision;
                var failedIndices = new HashSet<int>();

                foreach (var itemResult in res.Data.Results)
                {
                    if (itemResult.Index >= 0 && itemResult.Index < PendingBatchItems.Count)
                    {
                        var queueItem = PendingBatchItems[itemResult.Index];
                        if (itemResult.Success)
                        {
                            queueItem.ResultStatus = "Đã gán";
                            queueItem.ErrorMessage = null;
                        }
                        else
                        {
                            failedIndices.Add(itemResult.Index);
                            queueItem.ResultStatus = "Lỗi";
                            queueItem.ErrorMessage = itemResult.ErrorMessage ?? "Không thể gán.";
                        }
                    }
                }

                // Remove succeeded items, keep failed items for correction
                for (int i = PendingBatchItems.Count - 1; i >= 0; i--)
                {
                    if (!failedIndices.Contains(i))
                    {
                        PendingBatchItems.RemoveAt(i);
                    }
                }

                if (res.Data.SuccessCount > 0)
                {
                    PlacementMutated?.Invoke(LayoutRevision);
                    if (SelectedShelf != null)
                        await LoadShelfContentsAsync(SelectedShelf.Id);
                }

                if (res.Data.FailureCount > 0)
                {
                    ErrorMessage = $"Gán thành công {res.Data.SuccessCount}/{res.Data.TotalCount} SKU; còn {res.Data.FailureCount} dòng lỗi trong danh sách chờ.";
                }
                else
                {
                    SuccessMessage = $"Đã gán thành công toàn bộ {res.Data.SuccessCount} SKU!";
                }
            }
            else
            {
                ErrorMessage = res?.Error?.Message ?? "Gán hàng loạt thất bại.";
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            IsSaving = false;
        }
    }

    private async Task LoadExistingLocationsAsync(Guid skuId)
    {
        ExistingLocations.Clear();
        try
        {
            var storeGuid = Guid.TryParse(_session.StoreId, out var g) ? g : (Guid?)null;
            var locRes = await _placementClient.GetBySkuAsync(skuId, storeGuid, LayoutId);
            if (locRes?.Success == true && locRes.Data != null)
            {
                foreach (var loc in locRes.Data.Locations)
                {
                    ExistingLocations.Add(new ExistingLocationDisplayItem(loc, CanEdit));
                }
            }
        }
        catch
        {
            // Ignore
        }
    }

    [RelayCommand]
    public async Task AssignPlacementAsync()
    {
        if (!CanEdit)
        {
            ErrorMessage = "Mặt bằng đã lưu trữ hoặc bạn chưa có quyền 'product_placements:manage'.";
            return;
        }

        if (ScannedSkuId == null || SelectedShelfLevel == null)
        {
            ErrorMessage = "Vui lòng quét mã sản phẩm và chọn tầng kệ cần đặt.";
            return;
        }

        IsSaving = true;
        ErrorMessage = null;
        SuccessMessage = null;

        try
        {
            var req = new AssignProductPlacementRequest(
                LayoutId,
                SelectedShelfLevel.Id,
                ScannedSkuId.Value,
                IsPrimary,
                PlacementNote,
                LayoutRevision);

            var res = await _placementClient.AssignAsync(req);
            if (res?.Success == true && res.Data != null)
            {
                LayoutRevision = res.Data.LayoutRevision;
                SuccessMessage = $"Đã gán thành công '{ScannedProductName}' vào {SelectedShelf?.Code} - {SelectedShelfLevel.DisplayTitle}!";
                PlacementMutated?.Invoke(LayoutRevision);

                if (SelectedShelf != null)
                {
                    await LoadShelfContentsAsync(SelectedShelf.Id);
                }
                await LoadExistingLocationsAsync(ScannedSkuId.Value);
                BarcodeInput = string.Empty;
            }
            else
            {
                ErrorMessage = res?.Error?.Message ?? "Không thể gán vị trí sản phẩm.";
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            IsSaving = false;
        }
    }

    [RelayCommand]
    public Task SavePlacementAsync() => AssignPlacementAsync();

    // ── Set Primary ──
    [RelayCommand]
    public async Task SetPrimaryPlacementAsync(object? item)
    {
        if (!CanEdit)
        {
            ErrorMessage = "Bạn không có quyền đổi vị trí chính.";
            return;
        }

        Guid placementId = Guid.Empty;
        Guid skuId = ScannedSkuId ?? Guid.Empty;
        string label = "vị trí đã chọn";

        if (item is ShelfPlacementDisplayItem sp)
        {
            placementId = sp.PlacementId;
            skuId = sp.SkuId;
            label = $"{sp.ShelfCode} - {sp.DisplayLevel}";
        }
        else if (item is ExistingLocationDisplayItem el && el.PlacementId.HasValue)
        {
            placementId = el.PlacementId.Value;
            label = el.DisplayLocation;
        }

        if (placementId == Guid.Empty)
        {
            ErrorMessage = "Không xác định được ID vị trí cần đặt làm chính.";
            return;
        }

        IsSaving = true;
        ErrorMessage = null;
        try
        {
            var res = await _placementClient.SetPrimaryAsync(placementId, new SetPrimaryPlacementRequest(LayoutId, LayoutRevision));
            if (res?.Success == true && res.Data != null)
            {
                LayoutRevision = res.Data.LayoutRevision;
                SuccessMessage = $"Đã đặt {label} làm vị trí lấy hàng chính.";
                PlacementMutated?.Invoke(LayoutRevision);
                if (SelectedShelf != null) await LoadShelfContentsAsync(SelectedShelf.Id);
                if (skuId != Guid.Empty && ScannedSkuId == skuId) await LoadExistingLocationsAsync(skuId);
            }
            else
            {
                ErrorMessage = res?.Error?.Message ?? "Không thể đổi vị trí chính.";
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            IsSaving = false;
        }
    }

    // ── Move Placement (Source -> Destination Preview) ──
    [RelayCommand]
    public void StartMovePlacement(object? item)
    {
        if (!CanEdit)
        {
            ErrorMessage = "Bạn không có quyền chuyển vị trí SKU.";
            return;
        }

        if (item is ShelfPlacementDisplayItem sp)
        {
            MovePlacementId = sp.PlacementId;
            MoveProductName = $"{sp.ProductName} ({sp.SkuCode})";
            MoveSourceSummary = $"Nguồn: {sp.ShelfCode} - {sp.DisplayLevel}";
            MoveNote = sp.Note;
        }
        else if (item is ExistingLocationDisplayItem el && el.PlacementId.HasValue)
        {
            MovePlacementId = el.PlacementId.Value;
            MoveProductName = $"{ScannedProductName} ({ScannedSkuCode})";
            MoveSourceSummary = $"Nguồn: {el.DisplayLocation}";
            MoveNote = null;
        }
        else
        {
            return;
        }

        MoveTargetShelf = AvailableShelves.FirstOrDefault(s => s.Id == SelectedShelf?.Id) ?? AvailableShelves.FirstOrDefault();
        OnPropertyChanged(nameof(MovePreviewSummary));
        IsMoveModalOpen = true;
    }

    partial void OnMoveTargetShelfChanged(ShelfModel? value)
    {
        MoveTargetLevels.Clear();
        if (value != null)
        {
            foreach (var lvl in value.Levels.OrderBy(l => l.SortOrder).ThenBy(l => l.LevelNumber))
            {
                MoveTargetLevels.Add(lvl);
            }
        }
        MoveTargetLevel = MoveTargetLevels.FirstOrDefault();
        OnPropertyChanged(nameof(MovePreviewSummary));
    }

    [RelayCommand]
    public void CloseMoveModal() => IsMoveModalOpen = false;

    [RelayCommand]
    public async Task ConfirmMovePlacementAsync()
    {
        if (!CanEdit || MovePlacementId == Guid.Empty || MoveTargetLevel == null)
        {
            ErrorMessage = "Vui lòng chọn kệ và tầng đích hợp lệ.";
            return;
        }

        IsSaving = true;
        ErrorMessage = null;
        try
        {
            var req = new MoveProductPlacementRequest(LayoutId, MoveTargetLevel.Id, MoveNote, LayoutRevision);
            var res = await _placementClient.MoveAsync(MovePlacementId, req);
            if (res?.Success == true && res.Data != null)
            {
                LayoutRevision = res.Data.LayoutRevision;
                IsMoveModalOpen = false;
                SuccessMessage = $"Đã chuyển vị trí thành công: {MovePreviewSummary}";
                PlacementMutated?.Invoke(LayoutRevision);

                if (SelectedShelf != null) await LoadShelfContentsAsync(SelectedShelf.Id);
                if (ScannedSkuId.HasValue) await LoadExistingLocationsAsync(ScannedSkuId.Value);
            }
            else
            {
                ErrorMessage = res?.Error?.Message ?? "Không thể chuyển vị trí SKU.";
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            IsSaving = false;
        }
    }

    [RelayCommand]
    public async Task DeletePlacementAsync(object? placement)
    {
        if (!CanEdit)
        {
            ErrorMessage = "Bạn không có quyền gỡ vị trí SKU.";
            return;
        }
        if (placement == null) return;
        Guid placementId = Guid.Empty;
        string productName = "sản phẩm";

        if (placement is ShelfPlacementDisplayItem displayItem)
        {
            placementId = displayItem.PlacementId;
            productName = displayItem.ProductName;
        }
        else if (placement is ExistingLocationDisplayItem existingLoc && existingLoc.PlacementId.HasValue)
        {
            placementId = existingLoc.PlacementId.Value;
            productName = ScannedProductName ?? "sản phẩm";
        }
        else if (placement is ShelfSkuContentResponse response)
        {
            placementId = response.PlacementId;
            productName = response.ProductName;
        }

        if (placementId == Guid.Empty) return;

        IsSaving = true;
        ErrorMessage = null;

        try
        {
            var res = await _placementClient.RemoveAsync(placementId, LayoutId, LayoutRevision);
            if (res?.Success == true && res.Data != null)
            {
                LayoutRevision = res.Data.NewRevision;
                SuccessMessage = $"Đã gỡ '{productName}' khỏi kệ.";
                PlacementMutated?.Invoke(LayoutRevision);

                if (SelectedShelf != null)
                {
                    await LoadShelfContentsAsync(SelectedShelf.Id);
                }
                if (ScannedSkuId.HasValue)
                {
                    await LoadExistingLocationsAsync(ScannedSkuId.Value);
                }
            }
            else
            {
                ErrorMessage = res?.Error?.Message ?? "Không thể xóa vị trí.";
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            IsSaving = false;
        }
    }

    // ── Placement Import (Excel / CSV) ──
    [RelayCommand]
    public async Task DownloadPlacementTemplateAsync()
    {
        try
        {
            var dialog = new SaveFileDialog
            {
                Filter = "File Excel (*.xlsx)|*.xlsx|CSV (*.csv)|*.csv",
                FileName = "mau_nhap_vi_tri_sku.xlsx",
                Title = "Lưu file mẫu nhập vị trí SKU"
            };
            if (dialog.ShowDialog() != true) return;

            var bytes = await _placementClient.DownloadImportTemplateAsync();
            await System.IO.File.WriteAllBytesAsync(dialog.FileName, bytes);
            SuccessMessage = $"Đã lưu file mẫu tại: {dialog.FileName}";
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Không thể tải file mẫu: {ex.Message}";
        }
    }

    [RelayCommand]
    public async Task ChooseImportFileAsync()
    {
        var dialog = new OpenFileDialog
        {
            Filter = "Bảng tính (*.xlsx;*.xls;*.csv)|*.xlsx;*.xls;*.csv|Tất cả tệp (*.*)|*.*",
            Title = "Chọn file Excel/CSV phân bổ vị trí SKU"
        };
        if (dialog.ShowDialog() != true) return;

        PendingImportFilePath = dialog.FileName;
        await PreviewImportFileAsync();
    }

    [RelayCommand]
    public async Task PreviewImportFileAsync()
    {
        if (string.IsNullOrWhiteSpace(PendingImportFilePath) || LayoutId == Guid.Empty) return;

        IsLookingUp = true;
        ErrorMessage = null;
        SuccessMessage = null;
        ImportPreviewRows.Clear();
        ImportErrors.Clear();
        HasImportPreview = false;
        CanConfirmImport = false;

        try
        {
            var res = await _placementClient.PreviewImportAsync(PendingImportFilePath, LayoutId);
            if (res?.Success == true && res.Data != null)
            {
                foreach (var row in res.Data.PreviewRows)
                {
                    ImportPreviewRows.Add(row);
                }
                foreach (var err in res.Data.Errors)
                {
                    ImportErrors.Add(err);
                }

                HasImportPreview = true;
                CanConfirmImport = CanEdit && res.Data.ValidRowsCount > 0;
                ImportSummaryText = $"File '{res.Data.FileName}': {res.Data.ValidRowsCount}/{res.Data.TotalRows} dòng hợp lệ, {res.Data.ErrorRowsCount} dòng lỗi.";
            }
            else
            {
                ErrorMessage = res?.Error?.Message ?? "Không thể xem trước file nhập vị trí.";
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Lỗi đọc file: {ex.Message}";
        }
        finally
        {
            IsLookingUp = false;
        }
    }

    [RelayCommand]
    public async Task ConfirmImportPlacementsAsync()
    {
        if (!CanEdit || string.IsNullOrWhiteSpace(PendingImportFilePath))
        {
            ErrorMessage = "Không thể xác nhận nhập bảng vị trí.";
            return;
        }

        IsSaving = true;
        ErrorMessage = null;
        SuccessMessage = null;

        try
        {
            var res = await _placementClient.ImportAsync(PendingImportFilePath, LayoutId, LayoutRevision);
            if (res?.Success == true && res.Data != null)
            {
                LayoutRevision = res.Data.NewRevision;
                ImportPreviewRows.Clear();
                ImportErrors.Clear();

                foreach (var row in res.Data.RowResults)
                {
                    ImportPreviewRows.Add(row);
                }
                foreach (var err in res.Data.Errors)
                {
                    ImportErrors.Add(err);
                }

                ImportSummaryText = $"Kết quả nhập: {res.Data.SuccessCount}/{res.Data.TotalRows} thành công, {res.Data.FailureCount} dòng lỗi.";
                CanConfirmImport = false;

                if (res.Data.SuccessCount > 0)
                {
                    PlacementMutated?.Invoke(LayoutRevision);
                    if (SelectedShelf != null) await LoadShelfContentsAsync(SelectedShelf.Id);
                    if (ScannedSkuId.HasValue) await LoadExistingLocationsAsync(ScannedSkuId.Value);
                }

                if (res.Data.FailureCount > 0)
                {
                    ErrorMessage = $"Hoàn tất nhập với {res.Data.FailureCount} dòng lỗi. Xem chi tiết từng dòng bên dưới.";
                }
                else
                {
                    SuccessMessage = $"Đã nhập thành công {res.Data.SuccessCount} vị trí SKU!";
                }
            }
            else
            {
                ErrorMessage = res?.Error?.Message ?? "Nhập bảng vị trí thất bại.";
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            IsSaving = false;
        }
    }

    // ── Placement History ──
    [RelayCommand]
    public async Task LoadPlacementHistoryAsync(int page = 1)
    {
        if (!ScannedSkuId.HasValue) return;

        IsLookingUp = true;
        PlacementHistory.Clear();
        try
        {
            var storeGuid = Guid.TryParse(_session.StoreId, out var g) ? g : (Guid?)null;
            var res = await _placementClient.GetHistoryAsync(ScannedSkuId.Value, storeGuid, pageNumber: page, pageSize: 20);
            if (res?.Success == true && res.Data != null)
            {
                foreach (var h in res.Data.Items)
                {
                    PlacementHistory.Add(new PlacementHistoryDisplayItem(
                        h.Id,
                        h.Action,
                        ResolveLevelLabel(h.FromShelfLevelId),
                        ResolveLevelLabel(h.ToShelfLevelId),
                        h.Note,
                        h.CreatedAt));
                }

                HistoryPage = res.Data.PageNumber;
                HistoryTotalCount = res.Data.TotalCount;
                HasPrevHistoryPage = HistoryPage > 1;
                HasNextHistoryPage = HistoryPage * res.Data.PageSize < HistoryTotalCount;
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Không thể tải lịch sử vị trí: {ex.Message}";
        }
        finally
        {
            IsLookingUp = false;
        }
    }

    [RelayCommand]
    public Task NextHistoryPageAsync() => HasNextHistoryPage ? LoadPlacementHistoryAsync(HistoryPage + 1) : Task.CompletedTask;

    [RelayCommand]
    public Task PrevHistoryPageAsync() => HasPrevHistoryPage ? LoadPlacementHistoryAsync(HistoryPage - 1) : Task.CompletedTask;

    private string? ResolveLevelLabel(Guid? levelId)
    {
        if (!levelId.HasValue) return null;
        return _levelDisplayMap.TryGetValue(levelId.Value, out var label)
            ? label
            : levelId.Value.ToString()[..8];
    }

    [RelayCommand]
    public void ClearForm()
    {
        BarcodeInput = string.Empty;
        LookupCandidates.Clear();
        HasLookupCandidates = false;
        ScannedSkuId = null;
        ScannedSkuCode = null;
        ScannedProductName = null;
        ScannedBarcode = null;
        ScannedSellPrice = 0;
        ScannedStockQty = 0;
        PlacementNote = null;
        ErrorMessage = null;
        SuccessMessage = null;
        ExistingLocations.Clear();
        PlacementHistory.Clear();
    }
}

public sealed record SkuLookupCandidate(
    Guid SkuId,
    string SkuCode,
    string ProductName,
    string? Barcode,
    decimal SellPrice,
    decimal QtyOnHand)
{
    public string DisplaySubtitle => $"SKU: {SkuCode} | Mã vạch: {(string.IsNullOrWhiteSpace(Barcode) ? "-" : Barcode)} | Giá: {SellPrice:N0} đ | Tồn: {QtyOnHand:N0}";
}

public sealed record ShelfLevelFilterOption(int? LevelNumber, string DisplayName);

public sealed class ExistingLocationDisplayItem
{
    public ProductLocationItemResponse Location { get; }
    public bool CanEdit { get; }

    public ExistingLocationDisplayItem(ProductLocationItemResponse location, bool canEdit)
    {
        Location = location;
        CanEdit = canEdit;
    }

    public Guid? PlacementId => Location.PlacementId;
    public string ShelfCode => Location.ShelfCode;
    public int LevelNumber => Location.LevelNumber;
    public string ZoneName => Location.ZoneName;
    public bool IsPrimary => Location.IsPrimary;
    public string DisplayLocation => $"Kệ {ShelfCode} - Tầng {LevelNumber}";
    public bool CanMutate => CanEdit && PlacementId.HasValue;
    public bool CanSetPrimary => CanMutate && !IsPrimary;
}

public partial class BatchPlacementQueueItem : ObservableObject
{
    public Guid SkuId { get; }
    public string SkuCode { get; }
    public string ProductName { get; }
    public string? Barcode { get; }
    public decimal SellPrice { get; }
    public Guid ShelfId { get; }
    public string ShelfCode { get; }
    public Guid ShelfLevelId { get; }
    public string LevelDisplay { get; }
    [ObservableProperty] private bool _isPrimary;
    [ObservableProperty] private string? _note;
    [ObservableProperty] private string _resultStatus = "Chờ xác nhận";
    [ObservableProperty] private string? _errorMessage;

    public BatchPlacementQueueItem(
        Guid skuId,
        string skuCode,
        string productName,
        string? barcode,
        decimal sellPrice,
        Guid shelfId,
        string shelfCode,
        Guid shelfLevelId,
        string levelDisplay,
        bool isPrimary,
        string? note)
    {
        SkuId = skuId;
        SkuCode = skuCode;
        ProductName = productName;
        Barcode = barcode;
        SellPrice = sellPrice;
        ShelfId = shelfId;
        ShelfCode = shelfCode;
        ShelfLevelId = shelfLevelId;
        LevelDisplay = levelDisplay;
        IsPrimary = isPrimary;
        Note = note;
    }

    public string TargetDisplay => $"{ShelfCode} - {LevelDisplay}";
}

public sealed record PlacementHistoryDisplayItem(
    Guid Id,
    string Action,
    string? FromLabel,
    string? ToLabel,
    string? Note,
    DateTime CreatedAt)
{
    public string ActionDisplay => Action switch
    {
        "Assigned" => "Gán mới",
        "Moved" => "Chuyển vị trí",
        "Removed" => "Gỡ khỏi kệ",
        "PrimaryChanged" => "Đổi vị trí chính",
        _ => Action
    };

    public string RouteDisplay => (FromLabel, ToLabel) switch
    {
        (not null, not null) when FromLabel != ToLabel => $"{FromLabel} → {ToLabel}",
        (null, not null) => $"→ {ToLabel}",
        (not null, null) => $"Từ {FromLabel}",
        (not null, not null) => ToLabel,
        _ => string.Empty
    };

    public string CreatedAtDisplay => CreatedAt.ToLocalTime().ToString("dd/MM HH:mm");
}

public sealed record ShelfPlacementDisplayItem(
    Guid PlacementId,
    Guid SkuId,
    string SkuCode,
    string ProductName,
    string? Barcode,
    bool IsPrimary,
    string? Note,
    int LevelNumber,
    string? LevelLabel,
    string ShelfCode = "",
    Guid? ShelfLevelId = null)
{
    public string DisplayLevel
    {
        get
        {
            if (string.IsNullOrWhiteSpace(LevelLabel)) return $"Tầng {LevelNumber}";
            var trimmed = LevelLabel.Trim();
            if (trimmed.Equals($"Tầng {LevelNumber}", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Equals($"Level {LevelNumber}", StringComparison.OrdinalIgnoreCase))
            {
                return $"Tầng {LevelNumber}";
            }
            return $"Tầng {LevelNumber} ({trimmed})";
        }
    }

    public bool CanSetPrimary => !IsPrimary;
}
