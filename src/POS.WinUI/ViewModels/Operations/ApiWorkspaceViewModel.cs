using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using POS.WinUI.Core.Services;
using POS.WinUI.ViewModels.Common;
using Wpf.Ui.Controls;

namespace POS.WinUI.ViewModels.Operations;

public abstract partial class ApiWorkspaceViewModel(SessionService session) : ManagementTabViewModelBase(session)
{
    private CancellationTokenSource _requests = new();
    private int _version;
    private bool _disposed;
    [ObservableProperty] private string? _error;
    [ObservableProperty] private bool _isEditing;
    public bool CanInteract => !IsLoading;
    public bool CanBrowse => !IsLoading && !IsEditing;
    public bool CanChangeContext => CanBrowse && !HasUnsavedChanges;
    public virtual bool HasUnsavedChanges => IsEditing;
    public override SymbolRegular Icon => TabId switch
    {
        "Suppliers" or "Roles" => SymbolRegular.People24,
        "StockHistory" or "LoginHistory" => SymbolRegular.History24,
        "SkuPolicies" or "VoucherManagement" => SymbolRegular.Tag24,
        "OrderManagement" => SymbolRegular.Receipt24,
        "AdvancedReports" => SymbolRegular.ReceiptMoney24,
        "Account" => SymbolRegular.Person24,
        "Reconciliation" => SymbolRegular.Money24,
        _ => SymbolRegular.Settings24
    };
    public abstract Task InitializeAsync();
    protected Guid? StoreId => Guid.TryParse(CurrentStoreId, out var id) && id != Guid.Empty ? id : null;
    partial void OnIsEditingChanged(bool value) { OnPropertyChanged(nameof(CanBrowse)); OnPropertyChanged(nameof(HasUnsavedChanges)); }
    protected async Task RunAsync(Func<CancellationToken, Task> action, string? permission = null)
    {
        if (_disposed || IsLoading) return;
        if (!SessionService.IsLoggedIn || (permission != null && !HasPermission(permission))) { Error = "Bạn không có quyền thực hiện chức năng này."; return; }
        var version = _version;
        var token = _requests.Token;
        Error = null; ToastMessage = null; IsLoading = true; NotifyBusy();
        try { await action(token); }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) { if (version == _version) Error = ex.Message; }
        finally { if (version == _version) { IsLoading = false; NotifyBusy(); } }
    }
    protected void NotifyBusy() { OnPropertyChanged(nameof(CanInteract)); OnPropertyChanged(nameof(CanBrowse)); }
    protected void ResetRequests()
    {
        _version++; _requests.Cancel(); _requests.Dispose(); _requests = new();
        Error = null; ToastMessage = null; IsLoading = false; IsEditing = false; NotifyBusy();
    }
    protected override void OnStoreChanged(string storeId, string? storeName) { ResetRequests(); ClearContext(); _ = InitializeAsync(); }
    protected virtual void ClearContext() { }
    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName != nameof(CanChangeContext)) base.OnPropertyChanged(new System.ComponentModel.PropertyChangedEventArgs(nameof(CanChangeContext)));
    }
    public override void Dispose() { if (_disposed) return; _disposed = true; ResetRequests(); _requests.Dispose(); base.Dispose(); }
    protected void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    protected void RequireSavedChanges() => Require(!HasUnsavedChanges, "Hãy lưu hoặc hủy nội dung đang nhập trước khi đổi danh sách.");
    protected static decimal Number(string text, string label, bool positive = false)
    {
        if (!decimal.TryParse(text, NumberStyles.Number, CultureInfo.CurrentCulture, out var value) || (positive ? value <= 0 : value < 0))
            throw new InvalidOperationException(label + (positive ? " phải lớn hơn 0." : " phải là số không âm hợp lệ."));
        return value;
    }
    protected static void Replace<T>(ObservableCollection<T> target, IEnumerable<T> items) { target.Clear(); foreach (var item in items) target.Add(item); }
    [RelayCommand] private Task RefreshAsync() => InitializeAsync();
}

public sealed record Choice(string Code, string Name);
public sealed partial class PermissionChoice(Guid id, string code, string description, bool selected) : ObservableObject
{
    public Guid Id { get; } = id;
    public string Code { get; } = code;
    public string Description { get; } = description;
    [ObservableProperty] private bool _selected = selected;
}
