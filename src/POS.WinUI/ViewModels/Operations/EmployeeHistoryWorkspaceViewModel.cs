using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using POS.Contracts.V1.Employees;
using POS.WinUI.Core.ApiClients;
using POS.WinUI.Core.Services;

namespace POS.WinUI.ViewModels.Operations;

public sealed partial class EmployeeHistoryWorkspaceViewModel(EmployeeApiClient employees, OperationsApiClient api, SessionService session) : ApiWorkspaceViewModel(session)
{
    public override string TabId => "LoginHistory";
    public override string Title => "Lịch sử đăng nhập nhân viên";
    public override string Subtitle => "Tra cứu lịch sử xác thực theo nhân viên trong phạm vi được cấp quyền";
    public ObservableCollection<EmployeeResponse> Employees { get; } = [];
    public ObservableCollection<LoginHistoryResponse> History { get; } = [];
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private EmployeeResponse? _selected;
    [ObservableProperty] private int _page = 1;
    [ObservableProperty] private int _totalCount;
    private bool _suppressAutoLoad;
    public string PageText => $"Trang {Page} / {Math.Max(1, (int)Math.Ceiling(TotalCount / 20d))} — {TotalCount} lượt";

    public override Task InitializeAsync() => RunAsync(async ct =>
    {
        var people = new List<EmployeeResponse>();
        for (var page = 1; ; page++)
        {
            var response = await employees.GetAllAsync(new(StoreId: StoreId, Search: Search.Trim(), PageNumber: page, PageSize: 100), ct);
            people.AddRange(response.Items);
            if (page * 100 >= response.TotalCount) break;
        }
        ct.ThrowIfCancellationRequested();
        _suppressAutoLoad = true;
        try
        {
            Replace(Employees, people);
            Selected = Guid.TryParse(SessionService.EmployeeId, out var currentEmpId)
                ? Employees.FirstOrDefault(e => e.Id == currentEmpId) ?? Employees.FirstOrDefault()
                : Employees.FirstOrDefault();
            History.Clear();
            Page = 1;
            TotalCount = 0;
        }
        finally
        {
            _suppressAutoLoad = false;
        }
        OnPropertyChanged(nameof(PageText));
        if (Selected != null)
        {
            await LoadAsync(ct);
        }
    }, "employees:login_history");

    partial void OnSelectedChanged(EmployeeResponse? value)
    {
        History.Clear();
        Page = 1;
        TotalCount = 0;
        OnPropertyChanged(nameof(PageText));
        if (!_suppressAutoLoad && value != null && !IsLoading)
        {
            _ = ViewAsync();
        }
    }

    private async Task LoadAsync(CancellationToken ct)
    {
        Require(Selected != null, "Chọn nhân viên để tra lịch sử.");
        var result = await api.LoginHistoryAsync(Selected!.Id, Page, ct);
        ct.ThrowIfCancellationRequested();
        Replace(History, result.Items);
        TotalCount = result.TotalCount;
        OnPropertyChanged(nameof(PageText));
    }

    [RelayCommand] private Task ViewAsync() { Page = 1; return RunAsync(LoadAsync, "employees:login_history"); }
    [RelayCommand] private Task PreviousAsync() { if (Page > 1 && CanInteract) Page--; return RunAsync(LoadAsync, "employees:login_history"); }
    [RelayCommand] private Task NextAsync() { if (Page * 20 < TotalCount && CanInteract) Page++; return RunAsync(LoadAsync, "employees:login_history"); }
    protected override void ClearContext() { Employees.Clear(); History.Clear(); Selected = null; Search = ""; Page = 1; TotalCount = 0; }
}
