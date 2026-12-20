using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using POS.Contracts.V1.Inventory;

namespace POS.WinUI.ViewModels.Inventory;

public sealed partial class InventoryViewModel
{
    // ── Danh sách các đợt kiểm kê kho ──
    public ObservableCollection<StockTakeItemModel> StockTakes { get; } = new();
    public bool HasNoStockTakes => StockTakes.Count == 0 && !IsLoading;
    public bool HasStockTakes => StockTakes.Count > 0;


    public ObservableCollection<string> StockTakeStatusOptions { get; } = new()
    {
        "Tất cả trạng thái",
        "Draft",
        "Pending",
        "Approved"
    };

    [ObservableProperty]
    private string _selectedStockTakeStatus = "Tất cả trạng thái";

    // ── Phân trang kiểm kê ──
    [ObservableProperty]
    private int _stockTakePage = 1;

    [ObservableProperty]
    private int _stockTakePageSize = 15;

    public ObservableCollection<int> StockTakePageSizeOptions { get; } = new() { 15, 30, 50, 100 };

    partial void OnStockTakePageSizeChanged(int value)
    {
        StockTakePage = 1;
        _ = LoadStockTakesAsync();
    }

    [ObservableProperty]
    private int _stockTakeTotalPages = 1;

    [ObservableProperty]
    private int _stockTakeTotalCount = 0;

    public string StockTakePaginationSummary => StockTakeTotalCount == 0
        ? "0 / 0 đợt kiểm kê"
        : $"Trang {StockTakePage} / {Math.Max(1, StockTakeTotalPages)} (Tổng cộng {StockTakeTotalCount} đợt kiểm kê)";

    public bool HasPreviousStockTakePage => StockTakePage > 1;
    public bool HasNextStockTakePage => StockTakePage < StockTakeTotalPages;

    [RelayCommand]
    public async Task PreviousStockTakePageAsync()
    {
        if (HasPreviousStockTakePage)
        {
            StockTakePage--;
            await LoadStockTakesAsync();
        }
    }

    [RelayCommand]
    public async Task NextStockTakePageAsync()
    {
        if (HasNextStockTakePage)
        {
            StockTakePage++;
            await LoadStockTakesAsync();
        }
    }

    partial void OnSelectedStockTakeStatusChanged(string value)
    {
        StockTakePage = 1;
        _ = LoadStockTakesAsync();
    }

    // ── Modal Phiếu Kiểm Kê ──
    [ObservableProperty]
    private bool _isStockTakeModalOpen = false;

    [ObservableProperty]
    private Guid? _currentStockTakeId = null;

    [ObservableProperty]
    private string _currentStockTakeStatus = "Draft";

    [ObservableProperty]
    private string _stockTakeNote = string.Empty;

    [ObservableProperty]
    private string _stockTakeBarcodeQuery = string.Empty;

    public ObservableCollection<StockTakeLineItemModel> StockTakeLines { get; } = new();

    public decimal TotalSystemQty => StockTakeLines.Sum(l => l.SystemQty);
    public decimal TotalActualQty => StockTakeLines.Sum(l => l.ActualQty);
    public decimal TotalDiffQty => StockTakeLines.Sum(l => l.DiffQty);

    public bool CanEditStockTake => CurrentStockTakeStatus == "Draft";
    public bool CanSubmitStockTake => CurrentStockTakeStatus == "Draft" && StockTakeLines.Count > 0;
    public bool CanApproveStockTake => CurrentStockTakeStatus == "Pending" && (IsOwner || IsStoreManager);

    // ── Tải danh sách đợt kiểm kê ──
    [RelayCommand]
    public async Task LoadStockTakesAsync(CancellationToken ct = default)
    {
        IsLoading = true;
        try
        {
            var statusParam = SelectedStockTakeStatus == "Tất cả trạng thái" ? null : SelectedStockTakeStatus;
            var storeIdParam = Guid.TryParse(CurrentStoreId, out var sId) && sId != Guid.Empty ? (Guid?)sId : null;
            var res = await _inventoryApi.GetStockTakesAsync(
                storeId: storeIdParam,
                status: statusParam,
                from: null,
                to: null,
                pageNumber: StockTakePage,
                pageSize: StockTakePageSize,
                ct: ct);

            StockTakes.Clear();
            if (res?.Data != null)
            {
                StockTakeTotalCount = res.Data.TotalCount;
                StockTakeTotalPages = Math.Max(1, (int)Math.Ceiling((double)StockTakeTotalCount / StockTakePageSize));

                foreach (var st in res.Data.Items)
                {
                    StockTakes.Add(StockTakeItemModel.FromDto(st));
                }

                OpenStockTakesCount = StockTakes.Count(st => st.Status == "Draft" || st.Status == "Pending");
            }
        }
        catch (Exception ex)
        {
            ShowNotification($"Lỗi tải danh sách kiểm kê: {ex.Message}", true);
        }
        finally
        {
            IsLoading = false;
            OnPropertyChanged(nameof(HasNoStockTakes));
            OnPropertyChanged(nameof(HasStockTakes));
            OnPropertyChanged(nameof(StockTakePaginationSummary));
            OnPropertyChanged(nameof(HasPreviousStockTakePage));
            OnPropertyChanged(nameof(HasNextStockTakePage));
        }
    }

    // ── Mở Modal Tạo Đợt Kiểm Kê Mới ──
    [RelayCommand]
    public void OpenCreateStockTakeModalAsync()
    {
        // Chỉ reset state cục bộ và mở modal.
        // Draft thực sự chỉ được tạo khi user nhấn Lưu / Gửi duyệt,
        // tránh để lại Draft thừa khi user đóng modal mà không confirm.
        CurrentStockTakeId = null;
        CurrentStockTakeStatus = "Draft";
        StockTakeNote = $"Kiểm kê kho ngày {DateTime.Now:dd/MM/yyyy HH:mm}";
        StockTakeBarcodeQuery = string.Empty;
        StockTakeLines.Clear();
        UpdateStockTakeSummary();
        IsStockTakeModalOpen = true;
    }

    // ── Mở Chi Tiết Đợt Kiểm Kê ──
    [RelayCommand]
    public async Task OpenStockTakeDetailModalAsync(StockTakeItemModel? item)
    {
        if (item == null) return;
        IsLoading = true;
        try
        {
            var res = await _inventoryApi.GetStockTakeByIdAsync(item.Id);
            if (res?.Data != null)
            {
                var detail = res.Data;
                CurrentStockTakeId = detail.Id;
                CurrentStockTakeStatus = detail.Status;
                StockTakeNote = detail.Note ?? string.Empty;
                StockTakeBarcodeQuery = string.Empty;

                StockTakeLines.Clear();
                foreach (var lineItem in detail.Items)
                {
                    var line = StockTakeLineItemModel.FromDto(lineItem);
                    line.PropertyChanged += (s, e) => UpdateStockTakeSummary();
                    StockTakeLines.Add(line);
                }

                UpdateStockTakeSummary();
                IsStockTakeModalOpen = true;
            }
        }
        catch (Exception ex)
        {
            ShowNotification($"Lỗi tải chi tiết kiểm kê: {ex.Message}", true);
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    public void CloseStockTakeModal()
    {
        IsStockTakeModalOpen = false;
    }

    // ── Quét mã vạch kiểm kê đếm nhanh (hoặc thêm mới SKU vào phiếu kiểm kê) ──
    [RelayCommand]
    public async Task ScanBarcodeInStockTakeAsync()
    {
        var query = StockTakeBarcodeQuery?.Trim();
        if (string.IsNullOrWhiteSpace(query)) return;

        var line = StockTakeLines.FirstOrDefault(l =>
            string.Equals(l.Barcode, query, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(l.SkuCode, query, StringComparison.OrdinalIgnoreCase));

        if (line != null)
        {
            line.ActualQty += 1;
            StockTakeBarcodeQuery = string.Empty;
            UpdateStockTakeSummary();
            ShowNotification($"Đã tăng số đếm thực tế của {line.ProductName} lên {line.ActualQty:0.##}.");
            return;
        }

        try
        {
            var lookupRes = await _productApi.GetSkuByBarcodeAsync(query);
            if (lookupRes?.Data != null)
            {
                var sku = lookupRes.Data;
                var existingBySku = StockTakeLines.FirstOrDefault(l => l.SkuId == sku.Id);
                if (existingBySku != null)
                {
                    existingBySku.ActualQty += 1;
                }
                else
                {
                    var newLine = new StockTakeLineItemModel
                    {
                        SkuId = sku.Id,
                        SkuCode = sku.SkuCode,
                        Barcode = sku.Barcode,
                        ProductName = sku.ProductName,
                        SystemQty = sku.QtyOnHand,
                        ActualQty = 1
                    };
                    newLine.PropertyChanged += (s, e) => UpdateStockTakeSummary();
                    StockTakeLines.Add(newLine);
                }

                StockTakeBarcodeQuery = string.Empty;
                UpdateStockTakeSummary();
                ShowNotification($"Đã thêm {sku.ProductName} vào phiếu kiểm kê (đếm: 1).");
                return;
            }

            var catalogRes = await _productApi.GetPosCatalogAsync(search: query, pageNumber: 1, pageSize: 5);
            if (catalogRes?.Data?.Items != null && catalogRes.Data.Items.Count > 0)
            {
                var catItem = catalogRes.Data.Items.FirstOrDefault(s =>
                    string.Equals(s.Barcode, query, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(s.SkuCode, query, StringComparison.OrdinalIgnoreCase))
                    ?? catalogRes.Data.Items[0];

                var existingBySku = StockTakeLines.FirstOrDefault(l => l.SkuId == catItem.SkuId);
                if (existingBySku != null)
                {
                    existingBySku.ActualQty += 1;
                }
                else
                {
                    var newLine = new StockTakeLineItemModel
                    {
                        SkuId = catItem.SkuId,
                        SkuCode = catItem.SkuCode,
                        Barcode = catItem.Barcode,
                        ProductName = catItem.ProductName,
                        SystemQty = catItem.QtyOnHand,
                        ActualQty = 1
                    };
                    newLine.PropertyChanged += (s, e) => UpdateStockTakeSummary();
                    StockTakeLines.Add(newLine);
                }

                StockTakeBarcodeQuery = string.Empty;
                UpdateStockTakeSummary();
                ShowNotification($"Đã thêm {catItem.ProductName} vào phiếu kiểm kê (đếm: 1).");
                return;
            }

            ShowNotification($"Không tìm thấy sản phẩm có mã '{query}'.", true);
        }
        catch (Exception ex)
        {
            ShowNotification($"Lỗi tra cứu sản phẩm kiểm kê: {ex.Message}", true);
        }
    }

    // ── Nạp danh sách tồn kho hiện tại vào phiếu kiểm kê ──
    [RelayCommand]
    public async Task LoadStockEntriesIntoStockTakeAsync()
    {
        if (!CanEditStockTake) return;
        IsLoading = true;
        try
        {
            var storeIdParam = Guid.TryParse(CurrentStoreId, out var sId) && sId != Guid.Empty ? (Guid?)sId : null;
            var res = await _inventoryApi.GetStockAsync(null, null, 1, 100, storeId: storeIdParam);
            if (res?.Data?.Items != null)
            {
                int added = 0;
                foreach (var entry in res.Data.Items)
                {
                    if (StockTakeLines.Any(l => l.SkuId == entry.SkuId)) continue;
                    var line = new StockTakeLineItemModel
                    {
                        SkuId = entry.SkuId,
                        SkuCode = entry.SkuCode,
                        Barcode = entry.Barcode,
                        ProductName = entry.ProductName,
                        SystemQty = entry.QtyOnHand,
                        ActualQty = entry.QtyOnHand
                    };
                    line.PropertyChanged += (s, e) => UpdateStockTakeSummary();
                    StockTakeLines.Add(line);
                    added++;
                }

                UpdateStockTakeSummary();
                ShowNotification(added > 0
                    ? $"Đã nạp {added} mặt hàng tồn kho vào phiếu kiểm kê."
                    : "Tất cả mặt hàng hiện có đã nằm trong phiếu kiểm kê.");
            }
        }
        catch (Exception ex)
        {
            ShowNotification($"Lỗi tải tồn kho để kiểm kê: {ex.Message}", true);
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void SyncStockTakeLinesFromDetail(StockTakeDetailResponse detail)
    {
        CurrentStockTakeId = detail.Id;
        CurrentStockTakeStatus = detail.Status;
        StockTakeLines.Clear();
        foreach (var lineItem in detail.Items)
        {
            var line = StockTakeLineItemModel.FromDto(lineItem);
            line.PropertyChanged += (s, e) => UpdateStockTakeSummary();
            StockTakeLines.Add(line);
        }
        UpdateStockTakeSummary();
    }

    private void UpdateStockTakeSummary()
    {
        OnPropertyChanged(nameof(TotalSystemQty));
        OnPropertyChanged(nameof(TotalActualQty));
        OnPropertyChanged(nameof(TotalDiffQty));
        OnPropertyChanged(nameof(CanEditStockTake));
        OnPropertyChanged(nameof(CanSubmitStockTake));
        OnPropertyChanged(nameof(CanApproveStockTake));
    }

    // ── Lưu kết quả đếm thực tế ──
    [RelayCommand]
    public async Task SaveStockTakeItemsAsync()
    {
        IsLoading = true;
        try
        {
            // Tạo Draft nếu đây là lần lưu đầu tiên (modal vừa mở mới)
            if (!CurrentStockTakeId.HasValue)
            {
                var createRes = await _inventoryApi.CreateStockTakeAsync(new CreateStockTakeRequest(StockTakeNote));
                if (createRes?.Data == null)
                {
                    ShowNotification("Không tạo được đợt kiểm kê.", true);
                    return;
                }
                CurrentStockTakeId = createRes.Data.Id;
                CurrentStockTakeStatus = createRes.Data.Status;
            }

            var updateItems = StockTakeLines.Select(l => new StockTakeItemUpdateRequest(
                l.SkuId,
                l.ActualQty,
                l.Note
            )).ToList();

            var req = new UpdateStockTakeItemsRequest(updateItems);
            var res = await _inventoryApi.UpdateStockTakeItemsAsync(CurrentStockTakeId.Value, req);

            if (res != null)
            {
                if (res.Data != null) SyncStockTakeLinesFromDetail(res.Data);
                ShowNotification("Đã lưu kết quả kiểm đếm thực tế.");
                await LoadStockTakesAsync();
            }
        }
        catch (Exception ex)
        {
            ShowNotification($"Lỗi lưu kiểm đếm: {ex.Message}", true);
        }
        finally
        {
            IsLoading = false;
        }
    }

    // ── Gửi duyệt kiểm kê (Draft -> Pending) ──
    [RelayCommand]
    public async Task SubmitStockTakeAsync()
    {
        IsLoading = true;
        try
        {
            // Tạo Draft nếu đây là lần submit đầu tiên
            if (!CurrentStockTakeId.HasValue)
            {
                var createRes = await _inventoryApi.CreateStockTakeAsync(new CreateStockTakeRequest(StockTakeNote));
                if (createRes?.Data == null)
                {
                    ShowNotification("Không tạo được đợt kiểm kê.", true);
                    return;
                }
                CurrentStockTakeId = createRes.Data.Id;
                CurrentStockTakeStatus = createRes.Data.Status;
            }
            // Tự động lưu kiểm đếm trước khi submit
            var updateItems = StockTakeLines.Select(l => new StockTakeItemUpdateRequest(
                l.SkuId,
                l.ActualQty,
                l.Note
            )).ToList();

            var updateRes = await _inventoryApi.UpdateStockTakeItemsAsync(CurrentStockTakeId.Value, new UpdateStockTakeItemsRequest(updateItems));
            if (updateRes?.Data != null) SyncStockTakeLinesFromDetail(updateRes.Data);

            var res = await _inventoryApi.SubmitStockTakeAsync(CurrentStockTakeId.Value);
            if (res != null)
            {
                CurrentStockTakeStatus = res.Data?.Status ?? "Pending";
                UpdateStockTakeSummary();
                ShowNotification("Đã gửi phiếu kiểm kê chờ Quản lý phê duyệt.");
                await LoadStockTakesAsync();
            }
        }
        catch (Exception ex)
        {
            ShowNotification($"Lỗi gửi duyệt: {ex.Message}", true);
        }
        finally
        {
            IsLoading = false;
        }
    }

    // ── Quản lý Phê duyệt cân bằng kho (Pending -> Approved) ──
    [RelayCommand]
    public async Task ApproveStockTakeAsync()
    {
        if (!CurrentStockTakeId.HasValue) return;

        if (!IsOwner && !IsStoreManager)
        {
            ShowNotification("Chỉ Quản lý hoặc Chủ cửa hàng mới có quyền phê duyệt cân bằng kho.", true);
            return;
        }

        IsLoading = true;
        try
        {
            var res = await _inventoryApi.ApproveStockTakeAsync(CurrentStockTakeId.Value);
            if (res != null)
            {
                CurrentStockTakeStatus = "Approved";
                UpdateStockTakeSummary();
                ShowNotification("Đã phê duyệt kiểm kê! Tồn kho hệ thống đã được tự động cân bằng (Adjust).");
                IsStockTakeModalOpen = false;
                await LoadStockTakesAsync();
                await LoadStockEntriesAsync();
                await LoadStockAlertsAsync();
            }
        }
        catch (Exception ex)
        {
            ShowNotification($"Lỗi phê duyệt kiểm kê: {ex.Message}", true);
        }
        finally
        {
            IsLoading = false;
        }
    }
}
