using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using POS.Contracts.V1.Inventory;
using POS.WinUI.Core.ApiClients;
using POS.WinUI.Core.Services;

namespace POS.WinUI.ViewModels.Operations;

public sealed partial class SuppliersWorkspaceViewModel(OperationsApiClient api, InventoryApiClient inventory,
    IConfirmDialogService dialogs, SessionService session) : ApiWorkspaceViewModel(session)
{
    public override string TabId => "Suppliers";
    public override string Title => "Nhà cung cấp & Thanh toán";
    public override string Subtitle => "Quản lý đối tác, phiếu nhập liên quan và lịch sử thanh toán";
    public ObservableCollection<SupplierResponse> Suppliers { get; } = [];
    public ObservableCollection<SupplierPaymentResponse> Payments { get; } = [];
    public ObservableCollection<StockInVoucherSummaryResponse> Vouchers { get; } = [];
    public IReadOnlyList<Choice> Statuses { get; } = [new("", "Tất cả trạng thái"), new("true", "Đang hoạt động"), new("false", "Ngừng hoạt động")];
    public IReadOnlyList<Choice> PaymentMethods { get; } = [new("Cash", "Tiền mặt"), new("BankTransfer", "Chuyển khoản"), new("Other", "Khác")];
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private int _page = 1;
    [ObservableProperty] private int _totalCount;
    [ObservableProperty] private SupplierResponse? _selected;
    [ObservableProperty] private string _name = "";
    [ObservableProperty] private string _taxCode = "";
    [ObservableProperty] private string _contactName = "";
    [ObservableProperty] private string _phone = "";
    [ObservableProperty] private string _email = "";
    [ObservableProperty] private string _address = "";
    [ObservableProperty] private string _creditTerms = "";
    [ObservableProperty] private bool _active = true;
    [ObservableProperty] private string _paymentAmount = "";
    [ObservableProperty] private string _paymentMethod = "Cash";
    [ObservableProperty] private string _paymentNote = "";
    [ObservableProperty] private StockInVoucherSummaryResponse? _paymentVoucher;
    private Guid? _editingId;
    public string PageText => $"Trang {Page} / {Math.Max(1, (int)Math.Ceiling(TotalCount / 20d))} — {TotalCount} nhà cung cấp";
    public string SelectionText => Selected?.Name ?? "Chọn nhà cung cấp để xem chi tiết";
    public bool HasSelection => Selected != null;
    public bool CanChangeSupplierStatus => IsEditing && _editingId.HasValue;
    public override bool HasUnsavedChanges => IsEditing || !string.IsNullOrWhiteSpace(PaymentAmount) || !string.IsNullOrWhiteSpace(PaymentNote);
    public override Task InitializeAsync() => RunAsync(async ct => { RequireSavedChanges(); await LoadAsync(ct); }, "suppliers:read");
    private async Task LoadAsync(CancellationToken ct)
    {
        var result = await api.SuppliersAsync(Search, bool.TryParse(Status, out var active) ? active : null, Page, ct);
        ct.ThrowIfCancellationRequested();
        Replace(Suppliers, result.Items); TotalCount = result.TotalCount; OnPropertyChanged(nameof(PageText));
        Selected = null; Payments.Clear(); Vouchers.Clear(); OnPropertyChanged(nameof(HasSelection));
    }
    partial void OnSelectedChanged(SupplierResponse? value) { Payments.Clear(); Vouchers.Clear(); PaymentVoucher = null; PaymentAmount = PaymentNote = ""; Name = TaxCode = ContactName = Phone = Email = Address = CreditTerms = ""; OnPropertyChanged(nameof(HasSelection)); OnPropertyChanged(nameof(SelectionText)); }
    [RelayCommand] private void ClearVoucher() => PaymentVoucher = null;
    [RelayCommand] private Task SearchAsync() { Page = 1; return InitializeAsync(); }
    [RelayCommand] private Task PreviousAsync() { if (Page > 1 && CanBrowse) Page--; return InitializeAsync(); }
    [RelayCommand] private Task NextAsync() { if (Page * 20 < TotalCount && CanBrowse) Page++; return InitializeAsync(); }
    [RelayCommand] private Task DetailsAsync() => RunAsync(async ct =>
    {
        Require(Selected != null, "Vui lòng chọn nhà cung cấp.");
        var item = await api.SupplierAsync(Selected!.Id, ct);
        var payments = await api.SupplierPaymentsAsync(item.Id, ct);
        var vouchers = new List<StockInVoucherSummaryResponse>();
        for (var page = 1; HasPermission("stock_in_vouchers:read"); page++)
        {
            var response = await inventory.GetStockInVouchersAsync(supplierId: item.Id, storeId: StoreId, pageNumber: page, pageSize: 100, ct: ct);
            Require(response is { Success: true, Data: not null }, "Không tải được phiếu nhập của nhà cung cấp.");
            vouchers.AddRange(response!.Data!.Items);
            if (page * 100 >= response.Data.TotalCount) break;
        }
        ct.ThrowIfCancellationRequested();
        Name = item.Name; TaxCode = item.TaxCode ?? ""; ContactName = item.ContactName ?? ""; Phone = item.Phone ?? "";
        Email = item.Email ?? ""; Address = item.Address ?? ""; CreditTerms = item.CreditTerms ?? ""; Active = item.IsActive;
        Replace(Payments, payments); Replace(Vouchers, vouchers.Where(v => v.Status == "Completed")); PaymentVoucher = null;
    }, "suppliers:read");
    [RelayCommand] private void New()
    {
        if (!CanChangeContext || !HasPermission("suppliers:manage")) return;
        _editingId = null; Name = TaxCode = ContactName = Phone = Email = Address = CreditTerms = ""; Active = true; IsEditing = true;
        OnPropertyChanged(nameof(CanChangeSupplierStatus));
    }
    [RelayCommand] private async Task EditAsync()
    {
        if (Selected == null || !CanBrowse || !HasPermission("suppliers:manage")) return;
        await DetailsAsync(); if (Error != null) return; _editingId = Selected.Id; IsEditing = true; OnPropertyChanged(nameof(CanChangeSupplierStatus));
    }
    [RelayCommand] private void Cancel() { if (!CanInteract) return; IsEditing = false; _editingId = null; Name = TaxCode = ContactName = Phone = Email = Address = CreditTerms = ""; }
    [RelayCommand] private Task SaveAsync() => RunAsync(async ct =>
    {
        Require(IsEditing, "Hãy chọn thêm mới hoặc sửa nhà cung cấp."); Require(!string.IsNullOrWhiteSpace(Name), "Tên nhà cung cấp không được để trống.");
        Require(string.IsNullOrWhiteSpace(Email) || System.Net.Mail.MailAddress.TryCreate(Email.Trim(), out _), "Email không hợp lệ.");
        if (_editingId is { } id) await api.UpdateSupplierAsync(id, new(Name.Trim(), TaxCode.Trim(), ContactName.Trim(), Phone.Trim(), Email.Trim(), Address.Trim(), CreditTerms.Trim(), Active), ct);
        else await api.CreateSupplierAsync(new(Name.Trim(), TaxCode.Trim(), ContactName.Trim(), Phone.Trim(), Email.Trim(), Address.Trim(), CreditTerms.Trim()), ct);
        ct.ThrowIfCancellationRequested(); IsEditing = false; await LoadAsync(ct); ShowSuccess("Đã lưu nhà cung cấp.");
    }, "suppliers:manage");
    [RelayCommand] private Task DeleteAsync() => RunAsync(async ct =>
    {
        Require(Selected != null, "Vui lòng chọn nhà cung cấp."); var id = Selected!.Id;
        if (!await dialogs.ShowDangerConfirmAsync("Xóa nhà cung cấp", $"Xóa {Selected.Name}? Nhà cung cấp đã có giao dịch có thể bị máy chủ từ chối xóa.")) return;
        ct.ThrowIfCancellationRequested(); await api.DeleteSupplierAsync(id, ct); await LoadAsync(ct); ShowSuccess("Đã xóa nhà cung cấp.");
    }, "suppliers:manage");
    [RelayCommand] private Task PayAsync() => RunAsync(async ct =>
    {
        Require(Selected != null, "Vui lòng chọn nhà cung cấp và mở chi tiết.");
        var id = Selected!.Id; var amount = Number(PaymentAmount, "Số tiền", true);
        Require(PaymentMethods.Any(m => m.Code == PaymentMethod), "Chọn phương thức thanh toán.");
        if (!await dialogs.ShowConfirmAsync(new() { Title = "Xác nhận thanh toán nhà cung cấp", Message = $"Ghi nhận {amount:N0} đ cho {Selected.Name}?", ConfirmText = "Ghi nhận", CancelText = "Hủy" })) return;
        ct.ThrowIfCancellationRequested();
        await api.PaySupplierAsync(id, new(amount, PaymentMethod, PaymentVoucher?.Id, PaymentNote.Trim()), ct);
        ct.ThrowIfCancellationRequested(); PaymentAmount = PaymentNote = ""; PaymentVoucher = null;
        var payments = await api.SupplierPaymentsAsync(id, ct); ct.ThrowIfCancellationRequested(); Replace(Payments, payments);
        PaymentAmount = PaymentNote = ""; PaymentVoucher = null; ShowSuccess("Đã ghi nhận thanh toán. Lịch sử đã được cập nhật.");
    }, "suppliers:pay");
    protected override void ClearContext() { Suppliers.Clear(); Payments.Clear(); Vouchers.Clear(); Selected = null; Page = 1; TotalCount = 0; PaymentAmount = PaymentNote = Name = TaxCode = ContactName = Phone = Email = Address = CreditTerms = ""; }
}
