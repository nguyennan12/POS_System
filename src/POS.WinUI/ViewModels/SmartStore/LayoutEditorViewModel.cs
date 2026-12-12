using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using POS.Contracts.V1.StoreLayouts;
using POS.WinUI.Core.ApiClients;
using POS.WinUI.ViewModels.SmartStore.Models;

namespace POS.WinUI.ViewModels.SmartStore;

public sealed record ZoneFilterOption(Guid? Id, string DisplayName);

public partial class LayoutEditorViewModel : ObservableObject
{
    private readonly StoreLayoutApiClient _layoutClient;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEdit))]
    private StoreLayoutDetailModel? _layout;
    [ObservableProperty] private string _selectedBrush = "Blocked"; // Select, Walkway, Blocked, Entrance, Checkout
    [ObservableProperty] private bool _isSaving;
    [ObservableProperty] private bool _isDirty;
    [ObservableProperty] private string? _statusMessage;
    [ObservableProperty] private string? _errorMessage;
    [ObservableProperty] private string? _reachabilityWarning;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedZone))]
    private StoreZoneModel? _selectedZone;

    public bool HasSelectedZone => SelectedZone != null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedShelf))]
    private ShelfModel? _selectedShelf;

    public bool HasSelectedShelf => SelectedShelf != null;

    public bool CanEdit => Layout?.IsDraft == true;

    // ── Create Shelf Form Inputs ──
    [ObservableProperty] private string _newShelfCode = string.Empty;
    [ObservableProperty] private string _newShelfName = string.Empty;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewShelfAreaPreview))]
    private int _newShelfWidth = 3;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewShelfAreaPreview))]
    private int _newShelfHeight = 2;
    [ObservableProperty] private int _newShelfPosX = 1;
    [ObservableProperty] private int _newShelfPosY = 1;
    [ObservableProperty] private bool _newShelfAutoPlace = true;
    [ObservableProperty] private string _newShelfOrientation = "North";
    [ObservableProperty] private ZoneFilterOption? _newShelfZoneOption;
    public string NewShelfAreaPreview => $"Diện tích: {Math.Max(0, NewShelfWidth) * Math.Max(0, NewShelfHeight)} ô ({NewShelfWidth}m × {NewShelfHeight}m)";

    // ── Create Zone Form Inputs ──
    [ObservableProperty] private string _newZoneCode = string.Empty;
    [ObservableProperty] private string _newZoneName = string.Empty;
    [ObservableProperty] private string _newZoneColor = "#3B82F6";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewZoneAreaPreview))]
    private int _newZoneWidth = 6;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewZoneAreaPreview))]
    private int _newZoneHeight = 6;
    [ObservableProperty] private int _newZonePosX = 1;
    [ObservableProperty] private int _newZonePosY = 1;
    [ObservableProperty] private bool _newZoneAutoPlace = true;
    public string NewZoneAreaPreview => $"Diện tích: {Math.Max(0, NewZoneWidth) * Math.Max(0, NewZoneHeight)} ô ({NewZoneWidth}m × {NewZoneHeight}m)";

    // ── Selected Shelf Properties Editor ──
    [ObservableProperty] private string _editShelfCode = string.Empty;
    [ObservableProperty] private string _editShelfName = string.Empty;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EditShelfAreaPreview))]
    [NotifyPropertyChangedFor(nameof(EditShelfValidationMessage))]
    private int _editShelfPosX;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EditShelfAreaPreview))]
    [NotifyPropertyChangedFor(nameof(EditShelfValidationMessage))]
    private int _editShelfPosY;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EditShelfAreaPreview))]
    [NotifyPropertyChangedFor(nameof(EditShelfValidationMessage))]
    private int _editShelfWidth = 1;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EditShelfAreaPreview))]
    [NotifyPropertyChangedFor(nameof(EditShelfValidationMessage))]
    private int _editShelfHeight = 1;
    [ObservableProperty] private string _editShelfOrientation = "North";
    [ObservableProperty] private string _editShelfStatus = "Active";
    [ObservableProperty] private ZoneFilterOption? _editShelfZoneOption;

    public string EditShelfAreaPreview => $"{EditShelfWidth}m × {EditShelfHeight}m ({Math.Max(0, EditShelfWidth) * Math.Max(0, EditShelfHeight)} ô)";

    public string? EditShelfValidationMessage
    {
        get
        {
            if (Layout == null || SelectedShelf == null) return null;
            var (_, err) = ValidateShelfPlacement(EditShelfPosX, EditShelfPosY, EditShelfWidth, EditShelfHeight, SelectedShelf.Id);
            return err;
        }
    }

    // ── Selected Shelf Level Management ──
    public ObservableCollection<ShelfLevelModel> SelectedShelfLevels { get; } = [];
    [ObservableProperty] private ShelfLevelModel? _selectedShelfLevelForEdit;
    [ObservableProperty] private int _newLevelNumber = 2;
    [ObservableProperty] private string _newLevelLabel = string.Empty;
    [ObservableProperty] private string _editLevelLabel = string.Empty;
    [ObservableProperty] private int _editLevelSortOrder = 1;

    // ── Selected Zone Properties Editor ──
    [ObservableProperty] private string _editZoneCode = string.Empty;
    [ObservableProperty] private string _editZoneName = string.Empty;
    [ObservableProperty] private string _editZoneColor = "#3B82F6";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EditZoneAreaPreview))]
    [NotifyPropertyChangedFor(nameof(EditZoneValidationMessage))]
    private int _editZonePosX;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EditZoneAreaPreview))]
    [NotifyPropertyChangedFor(nameof(EditZoneValidationMessage))]
    private int _editZonePosY;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EditZoneAreaPreview))]
    [NotifyPropertyChangedFor(nameof(EditZoneValidationMessage))]
    private int _editZoneWidth = 1;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EditZoneAreaPreview))]
    [NotifyPropertyChangedFor(nameof(EditZoneValidationMessage))]
    private int _editZoneHeight = 1;

    public string EditZoneAreaPreview => $"{EditZoneWidth}m × {EditZoneHeight}m ({Math.Max(0, EditZoneWidth) * Math.Max(0, EditZoneHeight)} ô)";

    public string? EditZoneValidationMessage
    {
        get
        {
            if (Layout == null || SelectedZone == null) return null;
            var (_, err) = ValidateZonePlacement(EditZonePosX, EditZonePosY, EditZoneWidth, EditZoneHeight);
            return err;
        }
    }

    public ObservableCollection<ZoneFilterOption> AvailableZoneOptions { get; } = [];
    public IReadOnlyList<string> ShelfOrientations { get; } = ["North", "East", "South", "West"];
    public IReadOnlyList<string> ShelfStatuses { get; } = ["Active", "Inactive"];
    public IReadOnlyList<string> PresetZoneColors { get; } = ["#3B82F6", "#10B981", "#F59E0B", "#8B5CF6", "#EC4899", "#EF4444", "#06B6D4"];

    // Initial cell types when layout loaded: (X, Y) -> initial CellType
    private readonly Dictionary<(int X, int Y), string> _initialCellTypes = [];

    // Pending cell changes dictionary: (X, Y) -> CellType
    private readonly Dictionary<(int X, int Y), string> _pendingCellChanges = [];

    // Undo stack: each entry = list of (X, Y, oldCellType) before a paint stroke
    private readonly Stack<List<(int X, int Y, string OldType)>> _undoStack = new();
    private List<(int X, int Y, string OldType)>? _currentStroke;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanUndo))]
    private int _undoCount; // triggers CanUndo binding refresh

    public bool CanUndo => _undoStack.Count > 0;

    public event Action? LayoutMutated;
    public event Action? RequestCloneCurrentLayout;
    public event Action? RequestReloadLayout;
    public event Action<IReadOnlyList<(int X, int Y, string OldType)>>? CellsReverted;

    public LayoutEditorViewModel(StoreLayoutApiClient layoutClient)
    {
        _layoutClient = layoutClient;
    }

    public void Initialize(StoreLayoutDetailModel layout)
    {
        var previousShelfId = SelectedShelf?.Id;
        var previousZoneId = SelectedZone?.Id;

        Layout = layout;
        _initialCellTypes.Clear();
        foreach (var c in layout.Cells)
        {
            _initialCellTypes[(c.X, c.Y)] = c.CellType;
        }

        _pendingCellChanges.Clear();
        _undoStack.Clear();
        _currentStroke = null;
        UndoCount = 0;
        IsDirty = false;
        ErrorMessage = null;
        ReachabilityWarning = null;

        RefreshZoneOptions(layout);

        SelectedZone = previousZoneId.HasValue ? layout.Zones.FirstOrDefault(z => z.Id == previousZoneId.Value) : null;
        SelectedShelf = previousShelfId.HasValue ? layout.Shelves.FirstOrDefault(s => s.Id == previousShelfId.Value) : null;

        SuggestNextCreateDefaults(layout);

        if (layout.IsDraft)
        {
            StatusMessage = $"Chế độ chỉnh sửa bản thảo: {layout.Name} (Revision: #{layout.Revision})";
            if (SelectedBrush == "Select") SelectedBrush = "Blocked";
        }
        else
        {
            StatusMessage = $"Mặt bằng chính thức '{layout.Name}' đang hoạt động (Chỉ đọc). Bấm 'Nhân bản' để tạo bản thảo và chỉnh sửa.";
        }
        OnPropertyChanged(nameof(CanEdit));
    }

    private void RefreshZoneOptions(StoreLayoutDetailModel layout)
    {
        AvailableZoneOptions.Clear();
        AvailableZoneOptions.Add(new ZoneFilterOption(null, "(Không thuộc khu vực)"));
        foreach (var z in layout.Zones.OrderBy(z => z.Code))
        {
            AvailableZoneOptions.Add(new ZoneFilterOption(z.Id, $"{z.Code} - {z.Name}"));
        }
        NewShelfZoneOption ??= AvailableZoneOptions[0];
    }

    private void SuggestNextCreateDefaults(StoreLayoutDetailModel layout)
    {
        int nextShelfIdx = layout.Shelves.Count + 1;
        NewShelfCode = $"K{nextShelfIdx:D2}";
        NewShelfName = $"Kệ hàng {nextShelfIdx}";
        var shelfSpot = FindFirstValidShelfPosition(NewShelfWidth, NewShelfHeight);
        if (shelfSpot.HasValue)
        {
            NewShelfPosX = shelfSpot.Value.X;
            NewShelfPosY = shelfSpot.Value.Y;
        }

        int nextZoneIdx = layout.Zones.Count + 1;
        NewZoneCode = $"Z{nextZoneIdx}";
        NewZoneName = $"Khu vực {nextZoneIdx}";
        NewZoneColor = PresetZoneColors[(nextZoneIdx - 1) % PresetZoneColors.Count];
        var zoneSpot = FindFirstValidZonePosition(NewZoneWidth, NewZoneHeight);
        if (zoneSpot.HasValue)
        {
            NewZonePosX = zoneSpot.Value.X;
            NewZonePosY = zoneSpot.Value.Y;
        }
    }

    partial void OnSelectedShelfChanged(ShelfModel? value)
    {
        SelectedShelfLevels.Clear();
        SelectedShelfLevelForEdit = null;

        if (value == null)
        {
            EditShelfCode = string.Empty;
            EditShelfName = string.Empty;
            return;
        }

        EditShelfCode = value.Code;
        EditShelfName = value.Name;
        EditShelfPosX = value.PositionX;
        EditShelfPosY = value.PositionY;
        EditShelfWidth = value.Width;
        EditShelfHeight = value.Height;
        EditShelfOrientation = ShelfOrientations.Contains(value.Orientation) ? value.Orientation : "North";
        EditShelfStatus = ShelfStatuses.Contains(value.Status) ? value.Status : "Active";
        EditShelfZoneOption = AvailableZoneOptions.FirstOrDefault(z => z.Id == value.ZoneId) ?? AvailableZoneOptions.FirstOrDefault();

        foreach (var lvl in value.Levels.OrderBy(l => l.SortOrder).ThenBy(l => l.LevelNumber))
        {
            SelectedShelfLevels.Add(lvl);
        }

        SelectedShelfLevelForEdit = SelectedShelfLevels.FirstOrDefault();
        NewLevelNumber = (SelectedShelfLevels.Count > 0 ? SelectedShelfLevels.Max(l => l.LevelNumber) : 0) + 1;
        NewLevelLabel = string.Empty;

        OnPropertyChanged(nameof(EditShelfValidationMessage));
    }

    partial void OnSelectedShelfLevelForEditChanged(ShelfLevelModel? value)
    {
        if (value == null)
        {
            EditLevelLabel = string.Empty;
            EditLevelSortOrder = 1;
            return;
        }

        EditLevelLabel = value.Label ?? string.Empty;
        EditLevelSortOrder = value.SortOrder;
    }

    partial void OnSelectedZoneChanged(StoreZoneModel? value)
    {
        if (value == null)
        {
            EditZoneCode = string.Empty;
            EditZoneName = string.Empty;
            return;
        }

        EditZoneCode = value.Code;
        EditZoneName = value.Name;
        EditZoneColor = string.IsNullOrWhiteSpace(value.Color) ? "#3B82F6" : value.Color;
        EditZonePosX = value.PositionX;
        EditZonePosY = value.PositionY;
        EditZoneWidth = value.Width;
        EditZoneHeight = value.Height;
        OnPropertyChanged(nameof(EditZoneValidationMessage));
    }

    public (bool IsValid, string? ErrorMessage) ValidateShelfPlacement(
        int x,
        int y,
        int width,
        int height,
        Guid? ignoreShelfId)
    {
        if (Layout == null) return (false, "Chưa tải mặt bằng.");
        if (width < 1 || height < 1)
            return (false, "Chiều rộng và chiều cao kệ phải >= 1 ô.");

        if (x < 0 || y < 0 || x + width > Layout.GridWidth || y + height > Layout.GridHeight)
            return (false, $"Kệ vượt ra ngoài lưới ({Layout.GridWidth}×{Layout.GridHeight}).");

        var overlappingShelf = Layout.Shelves.FirstOrDefault(s =>
            s.Id != ignoreShelfId &&
            s.PositionX < x + width &&
            s.PositionX + s.Width > x &&
            s.PositionY < y + height &&
            s.PositionY + s.Height > y);

        if (overlappingShelf != null)
            return (false, $"Vị trí kệ chồng lên kệ '{overlappingShelf.Code}'.");

        var blockedCell = Layout.Cells.FirstOrDefault(c =>
            c.X >= x && c.X < x + width &&
            c.Y >= y && c.Y < y + height &&
            (c.CellType.Equals("Blocked", StringComparison.OrdinalIgnoreCase) ||
             c.CellType.Equals("Entrance", StringComparison.OrdinalIgnoreCase) ||
             c.CellType.Equals("Checkout", StringComparison.OrdinalIgnoreCase)));

        if (blockedCell != null)
            return (false, $"Kệ đè lên ô cấm ({blockedCell.X}, {blockedCell.Y}: {blockedCell.CellType}).");

        return (true, null);
    }

    public (bool IsValid, string? ErrorMessage) ValidateZonePlacement(int x, int y, int width, int height)
    {
        if (Layout == null) return (false, "Chưa tải mặt bằng.");
        if (width < 1 || height < 1)
            return (false, "Chiều rộng và chiều cao khu vực phải >= 1 ô.");

        if (x < 0 || y < 0 || x + width > Layout.GridWidth || y + height > Layout.GridHeight)
            return (false, $"Khu vực vượt ra ngoài lưới ({Layout.GridWidth}×{Layout.GridHeight}).");

        return (true, null);
    }

    public (int X, int Y)? FindFirstValidShelfPosition(int width, int height)
    {
        if (Layout == null || width < 1 || height < 1) return null;

        (int X, int Y)? fallbackValid = null;

        for (int y = 0; y <= Layout.GridHeight - height; y++)
        {
            for (int x = 0; x <= Layout.GridWidth - width; x++)
            {
                var (isValid, _) = ValidateShelfPlacement(x, y, width, height, null);
                if (!isValid) continue;

                fallbackValid ??= (x, y);

                // Prefer a spot with at least one adjacent walkable cell (ideally reachable)
                if (HasWalkableAdjacentCell(x, y, width, height, null))
                {
                    return (x, y);
                }
            }
        }

        return fallbackValid;
    }

    public (int X, int Y)? FindFirstValidZonePosition(int width, int height)
    {
        if (Layout == null || width < 1 || height < 1) return null;
        if (width > Layout.GridWidth || height > Layout.GridHeight) return null;

        // First pass: non-overlapping with existing zones
        for (int y = 0; y <= Layout.GridHeight - height; y++)
        {
            for (int x = 0; x <= Layout.GridWidth - width; x++)
            {
                bool overlapsZone = Layout.Zones.Any(z =>
                    z.PositionX < x + width &&
                    z.PositionX + z.Width > x &&
                    z.PositionY < y + height &&
                    z.PositionY + z.Height > y);

                if (!overlapsZone) return (x, y);
            }
        }

        // Fallback: (0, 0) since zones can overlap if needed
        return (0, 0);
    }

    public bool? IsShelfReachableFromEntrance(int sx, int sy, int sw, int sh, Guid? shelfId)
    {
        if (Layout == null) return null;

        var entrance = Layout.Cells.FirstOrDefault(c => c.CellType.Equals("Entrance", StringComparison.OrdinalIgnoreCase));
        if (entrance == null) return null;

        var unwalkable = BuildUnwalkableCells(sx, sy, sw, sh, shelfId);
        if (unwalkable.Contains((entrance.X, entrance.Y))) return false;

        var adjacentTargets = GetAdjacentWalkableCells(sx, sy, sw, sh, unwalkable);
        if (adjacentTargets.Count == 0) return false;

        var targetSet = adjacentTargets.ToHashSet();
        var visited = new HashSet<(int X, int Y)> { (entrance.X, entrance.Y) };
        var queue = new Queue<(int X, int Y)>();
        queue.Enqueue((entrance.X, entrance.Y));

        int[] dx = [0, 1, 0, -1];
        int[] dy = [-1, 0, 1, 0];

        while (queue.Count > 0)
        {
            var curr = queue.Dequeue();
            if (targetSet.Contains(curr)) return true;

            for (int i = 0; i < 4; i++)
            {
                int nx = curr.X + dx[i];
                int ny = curr.Y + dy[i];
                if (nx < 0 || nx >= Layout.GridWidth || ny < 0 || ny >= Layout.GridHeight) continue;
                var next = (nx, ny);
                if (unwalkable.Contains(next) || !visited.Add(next)) continue;
                queue.Enqueue(next);
            }
        }

        return false;
    }

    private HashSet<(int X, int Y)> BuildUnwalkableCells(int sx, int sy, int sw, int sh, Guid? shelfId)
    {
        var unwalkable = new HashSet<(int X, int Y)>();
        if (Layout == null) return unwalkable;

        foreach (var c in Layout.Cells.Where(c => c.CellType.Equals("Blocked", StringComparison.OrdinalIgnoreCase)))
        {
            unwalkable.Add((c.X, c.Y));
        }

        foreach (var s in Layout.Shelves)
        {
            int x0 = s.Id == shelfId ? sx : s.PositionX;
            int y0 = s.Id == shelfId ? sy : s.PositionY;
            int w0 = s.Id == shelfId ? sw : s.Width;
            int h0 = s.Id == shelfId ? sh : s.Height;

            for (int y = y0; y < y0 + h0; y++)
            {
                for (int x = x0; x < x0 + w0; x++)
                {
                    unwalkable.Add((x, y));
                }
            }
        }

        return unwalkable;
    }

    private bool HasWalkableAdjacentCell(int sx, int sy, int sw, int sh, Guid? shelfId)
    {
        var unwalkable = BuildUnwalkableCells(sx, sy, sw, sh, shelfId);
        return GetAdjacentWalkableCells(sx, sy, sw, sh, unwalkable).Count > 0;
    }

    private List<(int X, int Y)> GetAdjacentWalkableCells(int sx, int sy, int sw, int sh, HashSet<(int X, int Y)> unwalkable)
    {
        var list = new List<(int X, int Y)>();
        if (Layout == null) return list;

        for (int x = sx; x < sx + sw; x++)
        {
            if (sy - 1 >= 0 && !unwalkable.Contains((x, sy - 1))) list.Add((x, sy - 1));
            if (sy + sh < Layout.GridHeight && !unwalkable.Contains((x, sy + sh))) list.Add((x, sy + sh));
        }
        for (int y = sy; y < sy + sh; y++)
        {
            if (sx - 1 >= 0 && !unwalkable.Contains((sx - 1, y))) list.Add((sx - 1, y));
            if (sx + sw < Layout.GridWidth && !unwalkable.Contains((sx + sw, y))) list.Add((sx + sw, y));
        }
        return list;
    }

    private void UpdateReachabilityStatus(int sx, int sy, int sw, int sh, Guid shelfId, string shelfCode)
    {
        var reachable = IsShelfReachableFromEntrance(sx, sy, sw, sh, shelfId);
        if (reachable == false)
        {
            ReachabilityWarning = $"Cảnh báo Smart Picking: Kệ '{shelfCode}' chưa có lối đi thông từ Cửa vào (Entrance).";
        }
        else if (reachable == null && Layout?.Shelves.Count > 0)
        {
            ReachabilityWarning = "Lưu ý: Chưa đặt ô Cửa vào (Entrance) để kiểm tra lối tiếp cận Smart Picking.";
        }
        else
        {
            ReachabilityWarning = null;
        }
    }

    [RelayCommand]
    public void CloneCurrentLayout() => RequestCloneCurrentLayout?.Invoke();

    [RelayCommand]
    public void ReloadLayout() => RequestReloadLayout?.Invoke();

    [RelayCommand]
    public void DiscardChanges()
    {
        if (Layout != null)
        {
            var revertedList = new List<(int X, int Y, string OldType)>();
            foreach (var kv in _pendingCellChanges)
            {
                var (x, y) = kv.Key;
                if (_initialCellTypes.TryGetValue((x, y), out var initType))
                {
                    var cell = Layout.Cells.FirstOrDefault(c => c.X == x && c.Y == y);
                    if (cell != null) cell.CellType = initType;
                    revertedList.Add((x, y, initType));
                }
            }
            if (revertedList.Count > 0)
            {
                CellsReverted?.Invoke(revertedList);
            }
        }

        _pendingCellChanges.Clear();
        _undoStack.Clear();
        _currentStroke = null;
        UndoCount = 0;
        IsDirty = false;
        ErrorMessage = null;
        StatusMessage = "Đã thu hồi và hủy các thay đổi ô lưới chưa lưu.";
    }

    [RelayCommand(CanExecute = nameof(CanUndo))]
    public void UndoLastStroke()
    {
        if (_undoStack.Count == 0 || Layout == null) return;

        var stroke = _undoStack.Pop();
        UndoCount = _undoStack.Count;

        foreach (var (x, y, oldType) in stroke)
        {
            var cell = Layout.Cells.FirstOrDefault(c => c.X == x && c.Y == y);
            if (cell != null) cell.CellType = oldType;

            if (_initialCellTypes.TryGetValue((x, y), out var initType) && initType == oldType)
            {
                _pendingCellChanges.Remove((x, y));
            }
            else
            {
                _pendingCellChanges[(x, y)] = oldType;
            }
        }

        IsDirty = _pendingCellChanges.Count > 0;
        StatusMessage = $"Đã hoàn tác 1 nét vẽ ({stroke.Count} ô). Còn {_undoStack.Count} bước có thể hoàn tác.";
        CellsReverted?.Invoke(stroke);
    }

    /// <summary>Gọi khi bắt đầu 1 nét vẽ mới (MouseDown).</summary>
    public void BeginStroke()
    {
        _currentStroke = [];
    }

    /// <summary>Gọi khi kết thúc nét vẽ (MouseUp / MouseLeave).</summary>
    public void EndStroke()
    {
        if (_currentStroke is { Count: > 0 })
        {
            _undoStack.Push(_currentStroke);
            UndoCount = _undoStack.Count;
        }
        _currentStroke = null;
    }

    [RelayCommand]
    public void SelectZone(StoreZoneModel? zone)
    {
        SelectedZone = zone;
    }

    [RelayCommand]
    public void DeselectZone()
    {
        SelectedZone = null;
    }

    [RelayCommand]
    public async Task MoveSelectedZoneAsync(string direction)
    {
        if (Layout == null || SelectedZone == null) return;

        int newX = SelectedZone.PositionX;
        int newY = SelectedZone.PositionY;

        switch (direction)
        {
            case "Left":
                newX = Math.Max(0, newX - 1);
                break;
            case "Right":
                newX = Math.Min(Layout.GridWidth - SelectedZone.Width, newX + 1);
                break;
            case "Up":
                newY = Math.Max(0, newY - 1);
                break;
            case "Down":
                newY = Math.Min(Layout.GridHeight - SelectedZone.Height, newY + 1);
                break;
        }

        if (newX == SelectedZone.PositionX && newY == SelectedZone.PositionY) return;

        await UpdateZonePositionAsync(SelectedZone.Id, newX, newY);
    }

    public Task UpdateZonePositionAsync(Guid zoneId, int newX, int newY)
    {
        if (Layout == null) return Task.CompletedTask;
        var zone = Layout.Zones.FirstOrDefault(z => z.Id == zoneId);
        if (zone == null) return Task.CompletedTask;
        return UpdateZoneGeometryAsync(zoneId, zone.Code, zone.Name, zone.Color, newX, newY, zone.Width, zone.Height);
    }

    public Task ResizeZoneAsync(Guid zoneId, int newWidth, int newHeight)
    {
        if (Layout == null) return Task.CompletedTask;
        var zone = Layout.Zones.FirstOrDefault(z => z.Id == zoneId);
        if (zone == null) return Task.CompletedTask;
        return UpdateZoneGeometryAsync(zoneId, zone.Code, zone.Name, zone.Color, zone.PositionX, zone.PositionY, newWidth, newHeight);
    }

    [RelayCommand]
    public async Task SaveZonePropertiesAsync()
    {
        if (SelectedZone == null) return;
        await UpdateZoneGeometryAsync(
            SelectedZone.Id,
            EditZoneCode,
            EditZoneName,
            EditZoneColor,
            EditZonePosX,
            EditZonePosY,
            EditZoneWidth,
            EditZoneHeight);
    }

    private async Task UpdateZoneGeometryAsync(
        Guid zoneId,
        string code,
        string name,
        string color,
        int x,
        int y,
        int width,
        int height)
    {
        if (Layout == null) return;
        var zone = Layout.Zones.FirstOrDefault(z => z.Id == zoneId);
        if (zone == null) return;

        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(name))
        {
            ErrorMessage = "Mã và tên khu vực không được để trống.";
            return;
        }

        var (isValid, validationError) = ValidateZonePlacement(x, y, width, height);
        if (!isValid)
        {
            ErrorMessage = validationError;
            LayoutMutated?.Invoke();
            return;
        }

        IsSaving = true;
        ErrorMessage = null;
        try
        {
            var req = new UpdateZoneRequest(
                code.Trim(),
                name.Trim(),
                string.IsNullOrWhiteSpace(color) ? "#3B82F6" : color.Trim(),
                x,
                y,
                width,
                height,
                Layout.Revision);

            var res = await _layoutClient.UpdateZoneAsync(Layout.Id, zoneId, req);
            if (res?.Success == true && res.Data != null)
            {
                zone.Code = res.Data.Code;
                zone.Name = res.Data.Name;
                zone.Color = res.Data.Color;
                zone.PositionX = res.Data.PositionX;
                zone.PositionY = res.Data.PositionY;
                zone.Width = res.Data.Width;
                zone.Height = res.Data.Height;
                StatusMessage = $"Đã cập nhật khu vực {zone.Code} ({zone.Width}×{zone.Height} tại {zone.PositionX},{zone.PositionY}).";
                LayoutMutated?.Invoke();
            }
            else
            {
                ErrorMessage = res?.Error?.Message ?? "Không thể cập nhật khu vực.";
                LayoutMutated?.Invoke();
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
            LayoutMutated?.Invoke();
        }
        finally
        {
            IsSaving = false;
        }
    }

    [RelayCommand]
    public void SetEditZoneColor(string color)
    {
        if (!string.IsNullOrWhiteSpace(color))
            EditZoneColor = color;
    }

    [RelayCommand]
    public async Task DeleteSelectedZoneAsync()
    {
        if (Layout == null || SelectedZone == null) return;

        IsSaving = true;
        ErrorMessage = null;
        try
        {
            var res = await _layoutClient.DeleteZoneAsync(Layout.Id, SelectedZone.Id, Layout.Revision);
            if (res?.Success == true && res.Data != null)
            {
                StatusMessage = $"Đã xóa khu vực {SelectedZone.Code}.";
                SelectedZone = null;
                LayoutMutated?.Invoke();
            }
            else
            {
                ErrorMessage = res?.Error?.Message ?? "Không thể xóa khu vực.";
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
    public void SelectShelf(ShelfModel? shelf)
    {
        SelectedShelf = shelf;
    }

    [RelayCommand]
    public void DeselectShelf()
    {
        SelectedShelf = null;
    }

    [RelayCommand]
    public async Task MoveSelectedShelfAsync(string direction)
    {
        if (Layout == null || SelectedShelf == null) return;

        int newX = SelectedShelf.PositionX;
        int newY = SelectedShelf.PositionY;

        switch (direction)
        {
            case "Left":
                newX = Math.Max(0, newX - 1);
                break;
            case "Right":
                newX = Math.Min(Layout.GridWidth - SelectedShelf.Width, newX + 1);
                break;
            case "Up":
                newY = Math.Max(0, newY - 1);
                break;
            case "Down":
                newY = Math.Min(Layout.GridHeight - SelectedShelf.Height, newY + 1);
                break;
        }

        if (newX == SelectedShelf.PositionX && newY == SelectedShelf.PositionY) return;

        await UpdateShelfPositionAsync(SelectedShelf.Id, newX, newY);
    }

    public Task UpdateShelfPositionAsync(Guid shelfId, int newX, int newY)
    {
        if (Layout == null) return Task.CompletedTask;
        var shelf = Layout.Shelves.FirstOrDefault(s => s.Id == shelfId);
        if (shelf == null) return Task.CompletedTask;
        return UpdateShelfGeometryAsync(
            shelfId,
            shelf.ZoneId,
            shelf.Code,
            shelf.Name,
            newX,
            newY,
            shelf.Width,
            shelf.Height,
            shelf.Orientation,
            shelf.Status);
    }

    public Task ResizeShelfAsync(Guid shelfId, int newWidth, int newHeight)
    {
        if (Layout == null) return Task.CompletedTask;
        var shelf = Layout.Shelves.FirstOrDefault(s => s.Id == shelfId);
        if (shelf == null) return Task.CompletedTask;
        return UpdateShelfGeometryAsync(
            shelfId,
            shelf.ZoneId,
            shelf.Code,
            shelf.Name,
            shelf.PositionX,
            shelf.PositionY,
            newWidth,
            newHeight,
            shelf.Orientation,
            shelf.Status);
    }

    [RelayCommand]
    public async Task SaveShelfPropertiesAsync()
    {
        if (SelectedShelf == null) return;
        await UpdateShelfGeometryAsync(
            SelectedShelf.Id,
            EditShelfZoneOption?.Id,
            EditShelfCode,
            EditShelfName,
            EditShelfPosX,
            EditShelfPosY,
            EditShelfWidth,
            EditShelfHeight,
            EditShelfOrientation,
            EditShelfStatus);
    }

    private async Task UpdateShelfGeometryAsync(
        Guid shelfId,
        Guid? zoneId,
        string code,
        string name,
        int x,
        int y,
        int width,
        int height,
        string orientation,
        string status)
    {
        if (Layout == null) return;
        var shelf = Layout.Shelves.FirstOrDefault(s => s.Id == shelfId);
        if (shelf == null) return;

        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(name))
        {
            ErrorMessage = "Mã và tên kệ hàng không được để trống.";
            return;
        }

        var (isValid, validationError) = ValidateShelfPlacement(x, y, width, height, shelfId);
        if (!isValid)
        {
            ErrorMessage = validationError;
            LayoutMutated?.Invoke();
            return;
        }

        IsSaving = true;
        ErrorMessage = null;
        try
        {
            var req = new UpdateShelfRequest(
                zoneId,
                code.Trim(),
                name.Trim(),
                x,
                y,
                width,
                height,
                orientation,
                status,
                Layout.Revision);

            var res = await _layoutClient.UpdateShelfAsync(Layout.Id, shelfId, req);
            if (res?.Success == true && res.Data != null)
            {
                shelf.ZoneId = res.Data.ZoneId;
                shelf.Code = res.Data.Code;
                shelf.Name = res.Data.Name;
                shelf.PositionX = res.Data.PositionX;
                shelf.PositionY = res.Data.PositionY;
                shelf.Width = res.Data.Width;
                shelf.Height = res.Data.Height;
                shelf.Orientation = res.Data.Orientation;
                shelf.Status = res.Data.Status;

                StatusMessage = $"Đã cập nhật kệ {shelf.Code} ({shelf.Width}×{shelf.Height} tại {shelf.PositionX},{shelf.PositionY}).";
                UpdateReachabilityStatus(shelf.PositionX, shelf.PositionY, shelf.Width, shelf.Height, shelf.Id, shelf.Code);
                LayoutMutated?.Invoke();
            }
            else
            {
                ErrorMessage = res?.Error?.Message ?? "Không thể cập nhật kệ hàng.";
                LayoutMutated?.Invoke();
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
            LayoutMutated?.Invoke();
        }
        finally
        {
            IsSaving = false;
        }
    }

    [RelayCommand]
    public async Task DeleteSelectedShelfAsync()
    {
        if (Layout == null || SelectedShelf == null) return;

        IsSaving = true;
        ErrorMessage = null;
        try
        {
            var res = await _layoutClient.DeleteShelfAsync(Layout.Id, SelectedShelf.Id, Layout.Revision);
            if (res?.Success == true && res.Data != null)
            {
                StatusMessage = $"Đã xóa kệ hàng {SelectedShelf.Code}.";
                SelectedShelf = null;
                ReachabilityWarning = null;
                LayoutMutated?.Invoke();
            }
            else
            {
                ErrorMessage = res?.Error?.Message ?? "Không thể xóa kệ hàng.";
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

    // ── Shelf Levels CRUD ──
    [RelayCommand]
    public async Task AddShelfLevelAsync()
    {
        if (Layout == null || SelectedShelf == null) return;
        if (!CanEdit)
        {
            ErrorMessage = "Chỉ có thể thêm tầng kệ trên Bản thảo (Draft).";
            return;
        }

        if (NewLevelNumber < 1)
        {
            ErrorMessage = "Số tầng phải >= 1.";
            return;
        }

        if (SelectedShelf.Levels.Any(l => l.LevelNumber == NewLevelNumber))
        {
            ErrorMessage = $"Tầng {NewLevelNumber} đã tồn tại trên kệ {SelectedShelf.Code}.";
            return;
        }

        IsSaving = true;
        ErrorMessage = null;
        try
        {
            var sortOrder = (SelectedShelf.Levels.Count > 0 ? SelectedShelf.Levels.Max(l => l.SortOrder) : 0) + 1;
            var label = string.IsNullOrWhiteSpace(NewLevelLabel) ? null : NewLevelLabel.Trim();
            var req = new AddShelfLevelRequest(NewLevelNumber, label, sortOrder, Layout.Revision);
            var res = await _layoutClient.AddShelfLevelAsync(Layout.Id, SelectedShelf.Id, req);

            if (res?.Success == true && res.Data != null)
            {
                StatusMessage = $"Đã thêm Tầng {res.Data.LevelNumber} cho kệ {SelectedShelf.Code}.";
                NewLevelLabel = string.Empty;
                LayoutMutated?.Invoke();
            }
            else
            {
                ErrorMessage = res?.Error?.Message ?? "Không thể thêm tầng kệ.";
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
    public async Task UpdateShelfLevelAsync()
    {
        if (Layout == null || SelectedShelf == null || SelectedShelfLevelForEdit == null) return;
        if (!CanEdit)
        {
            ErrorMessage = "Chỉ có thể sửa tầng kệ trên Bản thảo (Draft).";
            return;
        }

        IsSaving = true;
        ErrorMessage = null;
        try
        {
            var label = string.IsNullOrWhiteSpace(EditLevelLabel) ? null : EditLevelLabel.Trim();
            var req = new UpdateShelfLevelRequest(label, EditLevelSortOrder, Layout.Revision);
            var res = await _layoutClient.UpdateShelfLevelAsync(Layout.Id, SelectedShelf.Id, SelectedShelfLevelForEdit.Id, req);

            if (res?.Success == true && res.Data != null)
            {
                StatusMessage = $"Đã cập nhật Tầng {res.Data.LevelNumber}.";
                LayoutMutated?.Invoke();
            }
            else
            {
                ErrorMessage = res?.Error?.Message ?? "Không thể cập nhật tầng kệ.";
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
    public async Task DeleteShelfLevelAsync(ShelfLevelModel? level)
    {
        var target = level ?? SelectedShelfLevelForEdit;
        if (Layout == null || SelectedShelf == null || target == null) return;
        if (!CanEdit)
        {
            ErrorMessage = "Chỉ có thể xóa tầng kệ trên Bản thảo (Draft).";
            return;
        }

        if (target.Placements.Count > 0)
        {
            ErrorMessage = $"Tầng {target.LevelNumber} đang chứa {target.Placements.Count} SKU. Vui lòng chuyển hoặc gỡ hết SKU trước khi xóa tầng.";
            return;
        }

        if (SelectedShelf.Levels.Count <= 1)
        {
            ErrorMessage = "Kệ hàng phải có ít nhất 1 tầng.";
            return;
        }

        IsSaving = true;
        ErrorMessage = null;
        try
        {
            var res = await _layoutClient.DeleteShelfLevelAsync(Layout.Id, SelectedShelf.Id, target.Id, Layout.Revision);
            if (res?.Success == true && res.Data != null)
            {
                StatusMessage = $"Đã xóa {target.DisplayTitle} khỏi kệ {SelectedShelf.Code}.";
                LayoutMutated?.Invoke();
            }
            else
            {
                ErrorMessage = res?.Error?.Message ?? "Không thể xóa tầng kệ.";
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
    public void SetBrush(string brush)
    {
        SelectedBrush = brush;
    }

    public void PaintCell(int x, int y)
    {
        if (Layout == null || SelectedBrush == "Select") return;

        var cell = Layout.Cells.FirstOrDefault(c => c.X == x && c.Y == y);
        if (cell != null && cell.CellType != SelectedBrush)
        {
            // Record old state for undo (only the first change per cell per stroke)
            if (_currentStroke != null && !_currentStroke.Any(e => e.X == x && e.Y == y))
            {
                _currentStroke.Add((x, y, cell.CellType));
            }

            cell.CellType = SelectedBrush;
            _pendingCellChanges[(x, y)] = SelectedBrush;
            IsDirty = true;
        }
    }

    [RelayCommand]
    public async Task SaveCellChangesAsync()
    {
        if (Layout == null || _pendingCellChanges.Count == 0) return;

        IsSaving = true;
        ErrorMessage = null;

        try
        {
            var cellRequests = _pendingCellChanges.Select(kv => new LayoutCellChangeRequest(
                kv.Key.X,
                kv.Key.Y,
                kv.Value,
                1)).ToList();

            var req = new UpdateLayoutCellsRequest(cellRequests, Layout.Revision);
            var res = await _layoutClient.UpdateCellsAsync(Layout.Id, req);

            if (res?.Success == true && res.Data != null)
            {
                Layout.Revision = res.Data.Revision;
                _pendingCellChanges.Clear();
                IsDirty = false;
                StatusMessage = "Đã lưu thay đổi ô lưới thành công.";
                LayoutMutated?.Invoke();
            }
            else
            {
                ErrorMessage = res?.Error?.Message ?? "Không thể lưu thay đổi ô lưới.";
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
    public async Task AddShelfQuickAsync()
    {
        if (Layout == null) return;

        int width = NewShelfWidth;
        int height = NewShelfHeight;
        if (width < 1 || height < 1)
        {
            ErrorMessage = "Kích thước kệ phải >= 1 × 1 ô.";
            return;
        }

        int posX = NewShelfPosX;
        int posY = NewShelfPosY;
        if (NewShelfAutoPlace)
        {
            var spot = FindFirstValidShelfPosition(width, height);
            if (!spot.HasValue)
            {
                ErrorMessage = $"Không tìm thấy vùng ô trống hợp lệ kích thước {width}×{height} trên lưới (tránh ô cấm và kệ khác).";
                return;
            }
            posX = spot.Value.X;
            posY = spot.Value.Y;
        }
        else
        {
            var (isValid, validationError) = ValidateShelfPlacement(posX, posY, width, height, null);
            if (!isValid)
            {
                ErrorMessage = validationError;
                return;
            }
        }

        IsSaving = true;
        ErrorMessage = null;

        try
        {
            int index = Layout.Shelves.Count + 1;
            string code = string.IsNullOrWhiteSpace(NewShelfCode) ? $"K{index:D2}" : NewShelfCode.Trim();
            string name = string.IsNullOrWhiteSpace(NewShelfName) ? $"Kệ hàng {index}" : NewShelfName.Trim();

            var req = new CreateShelfRequest(
                NewShelfZoneOption?.Id,
                code,
                name,
                posX,
                posY,
                width,
                height,
                NewShelfOrientation,
                Layout.Revision);

            var res = await _layoutClient.CreateShelfAsync(Layout.Id, req);
            if (res?.Success == true && res.Data != null)
            {
                StatusMessage = $"Đã thêm {name} ({code}, {width}×{height}) tại ({posX}, {posY})!";
                UpdateReachabilityStatus(posX, posY, width, height, res.Data.Id, code);
                LayoutMutated?.Invoke();
            }
            else
            {
                ErrorMessage = res?.Error?.Message ?? "Không thể thêm kệ hàng.";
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
    public async Task AddZoneQuickAsync()
    {
        if (Layout == null) return;

        int width = NewZoneWidth;
        int height = NewZoneHeight;
        if (width < 1 || height < 1)
        {
            ErrorMessage = "Kích thước khu vực phải >= 1 × 1 ô.";
            return;
        }

        int posX = NewZonePosX;
        int posY = NewZonePosY;
        if (NewZoneAutoPlace)
        {
            var spot = FindFirstValidZonePosition(width, height);
            if (!spot.HasValue)
            {
                ErrorMessage = $"Kích thước khu vực {width}×{height} vượt quá lưới mặt bằng ({Layout.GridWidth}×{Layout.GridHeight}).";
                return;
            }
            posX = spot.Value.X;
            posY = spot.Value.Y;
        }
        else
        {
            var (isValid, validationError) = ValidateZonePlacement(posX, posY, width, height);
            if (!isValid)
            {
                ErrorMessage = validationError;
                return;
            }
        }

        IsSaving = true;
        ErrorMessage = null;

        try
        {
            int index = Layout.Zones.Count + 1;
            string code = string.IsNullOrWhiteSpace(NewZoneCode) ? $"Z{index}" : NewZoneCode.Trim();
            string name = string.IsNullOrWhiteSpace(NewZoneName) ? $"Khu vực {index}" : NewZoneName.Trim();
            string color = string.IsNullOrWhiteSpace(NewZoneColor)
                ? PresetZoneColors[(index - 1) % PresetZoneColors.Count]
                : NewZoneColor.Trim();

            var req = new CreateZoneRequest(
                code,
                name,
                color,
                posX,
                posY,
                width,
                height,
                Layout.Revision);

            var res = await _layoutClient.CreateZoneAsync(Layout.Id, req);
            if (res?.Success == true && res.Data != null)
            {
                StatusMessage = $"Đã thêm {name} ({code}, {width}×{height}) tại ({posX}, {posY})!";
                LayoutMutated?.Invoke();
            }
            else
            {
                ErrorMessage = res?.Error?.Message ?? "Không thể thêm khu vực.";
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
}
