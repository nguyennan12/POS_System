using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using POS.Contracts.V1.Categories;
using POS.Contracts.V1.Employees;
using POS.WinUI.Core.ApiClients;
using POS.WinUI.Core.Models;

namespace POS.WinUI.ViewModels.Reports;

public sealed partial class ReportsViewModel
{
    private static readonly EmployeeResponse AllEmployeesOption = new(Guid.Empty, "Tất cả nhân viên", "", Guid.Empty, "", null, null, false, true, DateTimeOffset.MinValue);
    private static readonly CategoryResponse AllCategoriesOption = new(Guid.Empty, null, "Tất cả danh mục", 0, null, true, DateTimeOffset.MinValue);

    private readonly EmployeeApiClient? _filterEmployees;
    private readonly CategoryApiClient? _filterCategories;
    private CancellationTokenSource? _filterRequest;
    public ObservableCollection<EmployeeResponse> ReportEmployees { get; } = [AllEmployeesOption];
    public ObservableCollection<CategoryResponse> ReportCategories { get; } = [AllCategoriesOption];
    [ObservableProperty] private EmployeeResponse? _reportEmployee = AllEmployeesOption;
    [ObservableProperty] private CategoryResponse? _reportCategory = AllCategoriesOption;
    [ObservableProperty] private string? _filterOptionsError;
    partial void OnSelectedStoreChanged(StoreItem? value)
    {
        ReportEmployee = AllEmployeesOption; ReportCategory = AllCategoriesOption;
        _ = LoadFilterOptionsAsync();
        if (_isInitialized) _ = LoadCurrentReportAsync();
    }
    [RelayCommand] private void ClearReportEmployee() => ReportEmployee = AllEmployeesOption;
    [RelayCommand] private void ClearReportCategory() => ReportCategory = AllCategoriesOption;
    private async Task LoadFilterOptionsAsync()
    {
        _filterRequest?.Cancel(); _filterRequest?.Dispose();
        var request = _filterRequest = new CancellationTokenSource(); var ct = request.Token;
        ReportEmployees.Clear(); ReportEmployees.Add(AllEmployeesOption);
        ReportCategories.Clear(); ReportCategories.Add(AllCategoriesOption);
        ReportEmployee = AllEmployeesOption;
        ReportCategory = AllCategoriesOption;
        FilterOptionsError = null;
        Guid? store = SelectedStore is { Id: var id } && id != Guid.Empty ? id : !IsOwner && Guid.TryParse(CurrentStoreId, out var own) ? own : null;
        try
        {
            var people = new List<EmployeeResponse>(); var catalog = new List<CategoryResponse>();
            if (_filterEmployees != null && HasPermission("employees:read"))
                for (var page = 1; ; page++)
                {
                    var result = await _filterEmployees.GetAllAsync(new(StoreId: store, PageNumber: page, PageSize: 100), ct);
                    people.AddRange(result.Items); if (page * 100 >= result.TotalCount) break;
                }
            if (_filterCategories != null && HasPermission("categories:read"))
            {
                var result = await _filterCategories.GetCategoriesTreeAsync(store, ct);
                if (result is not { Success: true, Data: not null }) throw new InvalidOperationException("Không tải được danh mục lọc báo cáo.");
                void Flatten(IEnumerable<CategoryResponse> items) { foreach (var item in items) { catalog.Add(item); if (item.SubCategories != null) Flatten(item.SubCategories); } }
                Flatten(result.Data);
            }
            ct.ThrowIfCancellationRequested();
            foreach (var person in people) ReportEmployees.Add(person);
            foreach (var category in catalog) ReportCategories.Add(category);
            ReportEmployee = AllEmployeesOption;
            ReportCategory = AllCategoriesOption;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception ex) { if (!ct.IsCancellationRequested) FilterOptionsError = ex.Message; }
    }
    public override void Dispose() { _reportRequest?.Cancel(); _reportRequest?.Dispose(); _reportRequest = null; _filterRequest?.Cancel(); _filterRequest?.Dispose(); _filterRequest = null; base.Dispose(); }
}
