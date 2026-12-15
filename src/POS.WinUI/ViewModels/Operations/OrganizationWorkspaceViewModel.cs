using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using POS.Contracts.V1.Common;
using POS.Contracts.V1.Employees;
using POS.Contracts.V1.Registers;
using POS.Contracts.V1.Stores;
using POS.WinUI.Core.ApiClients;
using POS.WinUI.Core.Services;

namespace POS.WinUI.ViewModels.Operations;

public sealed partial class OrganizationWorkspaceViewModel(StoreApiClient stores, RegisterApiClient registers,
    EmployeeApiClient employees, OperationsApiClient api, IConfirmDialogService dialogs, SessionService session) : ApiWorkspaceViewModel(session)
{
    public override string TabId => "Organization";
    public override string Title => "Chi nhánh & Quầy thu ngân";
    public override string Subtitle => "Tạo chi nhánh, quản lý trạng thái, phân công quản lý và thêm quầy";
    public ObservableCollection<StoreResponse> Stores { get; } = [];
    public ObservableCollection<RegisterResponse> Registers { get; } = [];
    public ObservableCollection<EmployeeResponse> Employees { get; } = [];
    [ObservableProperty] private StoreResponse? _selectedStore;
    [ObservableProperty] private EmployeeResponse? _selectedEmployee;
    [ObservableProperty] private string _storeName = "";
    [ObservableProperty] private string _storeAddress = "";
    [ObservableProperty] private string _storePhone = "";
    [ObservableProperty] private string _timezone = "Asia/Ho_Chi_Minh";
    [ObservableProperty] private string _currency = "VND";
    [ObservableProperty] private string _registerName = "";
    [ObservableProperty] private string _registerCode = "";
    public bool HasStore => SelectedStore != null;
    public override bool HasUnsavedChanges => IsEditing || !string.IsNullOrWhiteSpace(RegisterName) || !string.IsNullOrWhiteSpace(RegisterCode);
    public override Task InitializeAsync() => RunAsync(async ct =>
    {
        RequireSavedChanges();
        var result = await stores.GetAllAsync(ct); Require(result is { Success: true, Data: not null }, "Không tải được chi nhánh.");
        ct.ThrowIfCancellationRequested();
        Replace(Stores, result!.Data!);
        SelectedStore = StoreId.HasValue
            ? Stores.FirstOrDefault(s => s.Id == StoreId.Value) ?? Stores.FirstOrDefault()
            : Stores.FirstOrDefault();
        Registers.Clear(); Employees.Clear();
        if (SelectedStore != null)
        {
            await LoadDetailsCoreAsync(ct);
        }
    }, "stores:read");
    partial void OnSelectedStoreChanged(StoreResponse? value) { Registers.Clear(); Employees.Clear(); SelectedEmployee = null; OnPropertyChanged(nameof(HasStore)); }
    private async Task LoadDetailsCoreAsync(CancellationToken ct)
    {
        Require(SelectedStore != null, "Chọn chi nhánh để xem quầy và phân công quản lý.");
        var result = await registers.GetRegistersByStoreAsync(SelectedStore!.Id, ct);
        Require(result is { Success: true, Data: not null }, "Không tải được quầy thu ngân.");
        var people = new List<EmployeeResponse>();
        if (HasPermission("stores:manage") && HasPermission("employees:read"))
        {
            for (var page = 1; ; page++)
            {
                var response = await employees.GetAllAsync(new(PageNumber: page, PageSize: 100, IsActive: true), ct);
                people.AddRange(response.Items); if (page * 100 >= response.TotalCount) break;
            }
        }
        ct.ThrowIfCancellationRequested(); Replace(Registers, result!.Data!); Replace(Employees, people);
    }
    [RelayCommand] private Task DetailsAsync() => RunAsync(LoadDetailsCoreAsync, "stores:read");
    [RelayCommand] private void NewStore()
    {
        if (!CanBrowse || !HasPermission("stores:manage")) return;
        StoreName = StoreAddress = StorePhone = ""; IsEditing = true;
    }
    [RelayCommand] private void Cancel() { if (CanInteract) { IsEditing = false; StoreName = StoreAddress = StorePhone = ""; } }
    [RelayCommand] private Task SaveStoreAsync() => RunAsync(async ct =>
    {
        Require(IsEditing, "Chọn Thêm chi nhánh trước khi lưu."); Require(!string.IsNullOrWhiteSpace(StoreName), "Nhập tên chi nhánh.");
        Require(!string.IsNullOrWhiteSpace(Timezone) && !string.IsNullOrWhiteSpace(Currency), "Nhập múi giờ và đơn vị tiền tệ.");
        var created = await stores.CreateAsync(new(StoreName.Trim(), StoreAddress.Trim(), StorePhone.Trim(), Timezone.Trim(), Currency.Trim()), ct);
        Require(created is { Success: true, Data: not null }, created?.Error?.Message ?? "Không tạo được chi nhánh.");
        ct.ThrowIfCancellationRequested(); IsEditing = false; StoreName = StoreAddress = StorePhone = "";
        var result = await stores.GetAllAsync(ct); ct.ThrowIfCancellationRequested();
        Require(result is { Success: true, Data: not null }, "Đã tạo chi nhánh nhưng chưa tải lại được danh sách. Hãy làm mới trước khi tạo lại.");
        IsEditing = false; Replace(Stores, result!.Data!); SelectedStore = Stores.FirstOrDefault(s => s.Id == created!.Data!.Id);
        ShowSuccess("Đã tạo chi nhánh. Chọn chi nhánh này trên thanh đầu trang để bắt đầu vận hành.");
    }, "stores:manage");
    [RelayCommand] private Task ToggleStatusAsync() => RunAsync(async ct =>
    {
        Require(SelectedStore != null, "Chọn chi nhánh."); var item = SelectedStore!;
        if (!await dialogs.ShowConfirmAsync(new() { Title = item.IsActive ? "Ngừng hoạt động chi nhánh" : "Mở lại chi nhánh", Message = $"Thay đổi trạng thái {item.Name}?", ConfirmText = "Xác nhận", CancelText = "Hủy" })) return;
        ct.ThrowIfCancellationRequested(); await api.SetStoreStatusAsync(item.Id, !item.IsActive, ct);
        var result = await stores.GetAllAsync(ct); ct.ThrowIfCancellationRequested();
        Require(result is { Success: true, Data: not null }, "Đã đổi trạng thái; hãy làm mới danh sách.");
        Replace(Stores, result!.Data!); SelectedStore = Stores.FirstOrDefault(s => s.Id == item.Id); ShowSuccess("Đã cập nhật trạng thái chi nhánh.");
    }, "stores:manage");
    [RelayCommand] private Task AssignAsync() => RunAsync(async ct =>
    {
        Require(SelectedStore != null && SelectedEmployee != null, "Chọn chi nhánh và nhân viên được phân công.");
        var store = SelectedStore!; var employee = SelectedEmployee!;
        if (!await dialogs.ShowConfirmAsync(new() { Title = "Phân công quản lý", Message = $"Gán {employee.Name} quản lý chi nhánh {store.Name}?", ConfirmText = "Phân công", CancelText = "Hủy" })) return;
        ct.ThrowIfCancellationRequested(); await api.AssignAdminAsync(store.Id, employee.Id, ct); ShowSuccess("Máy chủ đã xác nhận phân công quản lý.");
    }, "stores:manage");
    [RelayCommand] private Task AddRegisterAsync() => RunAsync(async ct =>
    {
        Require(SelectedStore != null, "Chọn chi nhánh."); Require(!string.IsNullOrWhiteSpace(RegisterName) && !string.IsNullOrWhiteSpace(RegisterCode), "Nhập tên và mã quầy.");
        var id = SelectedStore!.Id;
        var created = await registers.CreateRegisterAsync(id, new(RegisterName.Trim(), RegisterCode.Trim()), ct);
        Require(created is { Success: true, Data: not null }, created?.Error?.Message ?? "Không tạo được quầy.");
        ct.ThrowIfCancellationRequested(); RegisterName = RegisterCode = "";
        var result = await registers.GetRegistersByStoreAsync(id, ct); ct.ThrowIfCancellationRequested();
        Require(result is { Success: true, Data: not null }, "Đã tạo quầy; hãy tải lại danh sách trước khi tạo tiếp.");
        Replace(Registers, result!.Data!); ShowSuccess("Đã tạo quầy thu ngân.");
    }, "stores:manage");
    protected override void ClearContext() { Stores.Clear(); Registers.Clear(); Employees.Clear(); SelectedStore = null; StoreName = StoreAddress = StorePhone = RegisterName = RegisterCode = ""; }
}
