using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using POS.Contracts.V1.Rbac;
using POS.WinUI.Core.ApiClients;
using POS.WinUI.Core.Services;

namespace POS.WinUI.ViewModels.Operations;

public sealed partial class RolesWorkspaceViewModel(OperationsApiClient api, SessionService session) : ApiWorkspaceViewModel(session)
{
    public override string TabId => "Roles";
    public override string Title => "Vai trò & Quyền truy cập";
    public override string Subtitle => "Chọn vai trò để xem quyền; vai trò hệ thống được bảo vệ";
    public ObservableCollection<RoleResponse> Roles { get; } = [];
    public ObservableCollection<PermissionChoice> Permissions { get; } = [];
    public ObservableCollection<PermissionChoice> FilteredPermissions { get; } = [];
    [ObservableProperty] private RoleResponse? _selected;
    [ObservableProperty] private string _name = "";
    [ObservableProperty] private string _description = "";
    [ObservableProperty] private bool _applyToCurrentStore = true;
    [ObservableProperty] private string _permissionSearch = "";
    [ObservableProperty] private bool _showOnlyGranted;
    private Guid? _editingId;
    private IReadOnlyList<PermissionResponse> _catalog = [];
    public bool CanChooseScope => IsEditing && _editingId == null;
    public bool CanEditSelected => Selected is { IsSystemRole: false } && CanBrowse;
    public string PermissionSummary => Permissions.Count == 0 ? "0 quyền" : $"{Permissions.Count(p => p.Selected)} / {Permissions.Count} quyền đã cấp";
    public string RoleHint => Selected?.IsSystemRole == true ? "Vai trò hệ thống: chỉ xem, không thay đổi quyền." : "Thay đổi chỉ áp dụng sau khi lưu. Nhân viên nên đăng nhập lại để nạp quyền mới.";
    partial void OnPermissionSearchChanged(string value) => ApplyPermissionFilter();
    partial void OnShowOnlyGrantedChanged(bool value) => ApplyPermissionFilter();
    public override Task InitializeAsync() => RunAsync(async ct =>
    {
        RequireSavedChanges();
        var roles = await api.RolesAsync(StoreId, ct); var permissions = await api.PermissionsAsync(ct);
        ct.ThrowIfCancellationRequested(); _catalog = permissions; Replace(Roles, roles);
        Selected = Roles.FirstOrDefault();
        if (Selected != null) await LoadRoleDetailsCoreAsync(Selected.Id, ct);
        else { Permissions.Clear(); ApplyPermissionFilter(); }
    }, "roles:manage");
    partial void OnSelectedChanged(RoleResponse? value)
    {
        if (!IsEditing)
        {
            Permissions.Clear();
            ApplyPermissionFilter();
            Name = Description = "";
        }
        OnPropertyChanged(nameof(CanEditSelected));
        OnPropertyChanged(nameof(RoleHint));
    }
    [RelayCommand] private Task DetailsAsync() => RunAsync(async ct =>
    {
        Require(Selected != null, "Vui lòng chọn vai trò.");
        await LoadRoleDetailsCoreAsync(Selected!.Id, ct);
    }, "roles:manage");
    private async Task LoadRoleDetailsCoreAsync(Guid roleId, CancellationToken ct)
    {
        var role = await api.RoleAsync(roleId, ct); ct.ThrowIfCancellationRequested();
        Name = role.Name; Description = role.Description ?? "";
        var selected = role.Permissions.Select(p => p.Id).ToHashSet();
        SetPermissionsCatalog(_catalog.OrderBy(p => p.ResourceCode).ThenBy(p => p.Code).Select(p => new PermissionChoice(p.Id, p.Code, p.Description ?? p.Code, selected.Contains(p.Id))));
    }
    [RelayCommand] private void New()
    {
        if (!CanBrowse || !HasPermission("roles:manage")) return;
        _editingId = null; Name = Description = ""; ApplyToCurrentStore = true; ShowOnlyGranted = false;
        SetPermissionsCatalog(_catalog.OrderBy(p => p.Code).Select(p => new PermissionChoice(p.Id, p.Code, p.Description ?? p.Code, false)));
        IsEditing = true; ApplyPermissionFilter();
        OnPropertyChanged(nameof(CanChooseScope));
    }
    [RelayCommand] private async Task EditAsync()
    {
        if (!CanEditSelected) return; await DetailsAsync(); if (Error != null) return; _editingId = Selected!.Id; ApplyToCurrentStore = Selected.StoreId.HasValue; IsEditing = true; ApplyPermissionFilter(); OnPropertyChanged(nameof(CanChooseScope));
    }
    [RelayCommand] private void Cancel() { if (CanInteract) { IsEditing = false; _editingId = null; Permissions.Clear(); ApplyPermissionFilter(); Name = Description = ""; } }
    [RelayCommand] private Task SaveAsync() => RunAsync(async ct =>
    {
        Require(IsEditing, "Hãy chọn thêm mới hoặc sửa vai trò."); Require(!string.IsNullOrWhiteSpace(Name), "Tên vai trò không được để trống.");
        if (_editingId == null)
        {
            Require(!ApplyToCurrentStore || StoreId.HasValue, "Chọn cửa hàng trước khi tạo vai trò riêng.");
            var created = await api.CreateRoleAsync(new(Name.Trim(), Description.Trim(), ApplyToCurrentStore ? StoreId : null), ct);
            ct.ThrowIfCancellationRequested(); _editingId = created.Id;
            OnPropertyChanged(nameof(CanChooseScope));
        }
        else await api.UpdateRoleAsync(_editingId.Value, new(Name.Trim(), Description.Trim()), ct);
        // Keep the created ID if the second API fails: retry updates the same role, never creates a duplicate.
        try { await api.SavePermissionsAsync(_editingId.Value, Permissions.Where(p => p.Selected).Select(p => p.Id).ToArray(), ct); }
        catch (Exception ex) when (ex is not OperationCanceledException) { throw new InvalidOperationException("Thông tin vai trò đã được lưu, nhưng bộ quyền chưa lưu được. Sửa lỗi và bấm Lưu lại để cập nhật cùng vai trò. " + ex.Message, ex); }
        var roles = await api.RolesAsync(StoreId, ct); ct.ThrowIfCancellationRequested();
        Replace(Roles, roles); IsEditing = false; _editingId = null; Permissions.Clear(); ApplyPermissionFilter(); Selected = null; ShowSuccess("Đã lưu vai trò và quyền truy cập.");
    }, "roles:manage");
    private void SetPermissionsCatalog(IEnumerable<PermissionChoice> items)
    {
        foreach (var old in Permissions) old.PropertyChanged -= OnPermissionChoiceChanged;
        Replace(Permissions, items);
        foreach (var item in Permissions) item.PropertyChanged += OnPermissionChoiceChanged;
        ApplyPermissionFilter();
    }
    private void OnPermissionChoiceChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PermissionChoice.Selected))
            OnPropertyChanged(nameof(PermissionSummary));
    }
    private void ApplyPermissionFilter()
    {
        var query = PermissionSearch.Trim();
        var filtered = Permissions
            .Where(p => (!ShowOnlyGranted || p.Selected) &&
                        (string.IsNullOrEmpty(query) ||
                         p.Code.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                         p.Description.Contains(query, StringComparison.OrdinalIgnoreCase)));
        if (!IsEditing)
            filtered = filtered.OrderByDescending(p => p.Selected).ThenBy(p => p.Code);
        Replace(FilteredPermissions, filtered);
        OnPropertyChanged(nameof(PermissionSummary));
    }
    protected override void ClearContext() { Roles.Clear(); Permissions.Clear(); FilteredPermissions.Clear(); PermissionSearch = ""; ShowOnlyGranted = false; Selected = null; _catalog = []; _editingId = null; Name = Description = ""; OnPropertyChanged(nameof(PermissionSummary)); }
}
