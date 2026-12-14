using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using POS.Contracts.V1.Customers;

namespace POS.WinUI.ViewModels.Customers;

public sealed record HistoryCustomerOption(Guid? Id, string DisplayName);
public sealed record HistoryTypeOption(string Code, string DisplayName);

public sealed partial class CustomersViewModel
{
    private bool _suppressHistoryReload;

    public ObservableCollection<PointTransactionResponse> PointTransactions { get; } = [];
    public ObservableCollection<HistoryCustomerOption> HistoryCustomerOptions { get; } = [new(null, "Tất cả khách hàng (mọi giao dịch)")];
    public IReadOnlyList<HistoryTypeOption> HistoryTypeOptions { get; } =
    [
        new("", "Tất cả loại giao dịch"),
        new("Earn", "Tích điểm (+)"),
        new("Redeem", "Đổi điểm (-)"),
        new("Adjust", "Điều chỉnh thủ công")
    ];

    [ObservableProperty] private CustomerSummaryResponse? _historySelectedCustomer;
    [ObservableProperty] private HistoryCustomerOption? _historySelectedCustomerOption;
    [ObservableProperty] private HistoryTypeOption? _historySelectedTypeOption;
    [ObservableProperty] private int _historyPageNumber = 1;
    [ObservableProperty] private int _historyPageSize = 20;
    [ObservableProperty] private int _historyTotalPages = 1;
    [ObservableProperty] private int _historyTotalCount;
    [ObservableProperty] private bool _isHistoryEmpty;

    public bool CanPreviousHistoryPage => HistoryPageNumber > 1 && !IsLoading;
    public bool CanNextHistoryPage => HistoryPageNumber < HistoryTotalPages && !IsLoading;

    partial void OnHistorySelectedCustomerOptionChanged(HistoryCustomerOption? value)
    {
        if (_suppressHistoryReload) return;
        HistorySelectedCustomer = value?.Id is { } id
            ? Customers.FirstOrDefault(c => c.Id == id)
            : null;
        HistoryPageNumber = 1;
        if (IsHistoryTab) _ = LoadPointTransactionsAsync();
    }

    partial void OnHistorySelectedTypeOptionChanged(HistoryTypeOption? value)
    {
        if (_suppressHistoryReload) return;
        HistoryPageNumber = 1;
        if (IsHistoryTab) _ = LoadPointTransactionsAsync();
    }

    private void SyncHistoryCustomerOptions()
    {
        var currentSelectedId = HistorySelectedCustomer?.Id ?? HistorySelectedCustomerOption?.Id;
        _suppressHistoryReload = true;
        try
        {
            HistoryCustomerOptions.Clear();
            HistoryCustomerOptions.Add(new(null, "Tất cả khách hàng (mọi giao dịch)"));
            foreach (var c in Customers)
            {
                HistoryCustomerOptions.Add(new(c.Id, $"{c.Name} — {c.Phone}"));
            }
            if (currentSelectedId.HasValue && HistoryCustomerOptions.All(o => o.Id != currentSelectedId) && HistorySelectedCustomer != null)
            {
                HistoryCustomerOptions.Add(new(HistorySelectedCustomer.Id, $"{HistorySelectedCustomer.Name} — {HistorySelectedCustomer.Phone}"));
            }

            HistorySelectedCustomerOption = currentSelectedId.HasValue
                ? HistoryCustomerOptions.FirstOrDefault(o => o.Id == currentSelectedId) ?? HistoryCustomerOptions[0]
                : HistoryCustomerOptions[0];

            HistorySelectedTypeOption ??= HistoryTypeOptions[0];
        }
        finally
        {
            _suppressHistoryReload = false;
        }
    }

    public async Task LoadPointTransactionsAsync()
    {
        PointTransactions.Clear();
        IsLoading = true;
        ListError = null;
        OnPropertyChanged(nameof(CanPreviousHistoryPage));
        OnPropertyChanged(nameof(CanNextHistoryPage));

        try
        {
            var targetCustomerId = HistorySelectedCustomer?.Id ?? HistorySelectedCustomerOption?.Id;
            var typeFilter = string.IsNullOrWhiteSpace(HistorySelectedTypeOption?.Code)
                ? null
                : HistorySelectedTypeOption!.Code;

            POS.Contracts.V1.Common.ApiResponse<POS.Contracts.V1.Common.PagedResponse<PointTransactionResponse>>? res = null;
            try
            {
                res = await _api.GetAllLoyaltyTransactionsAsync(
                    customerId: targetCustomerId,
                    pageNumber: HistoryPageNumber,
                    pageSize: HistoryPageSize,
                    type: typeFilter
                );
            }
            catch (HttpRequestException) when (targetCustomerId.HasValue)
            {
                res = await _api.GetLoyaltyTransactionsAsync(
                    id: targetCustomerId.Value,
                    pageNumber: HistoryPageNumber,
                    pageSize: HistoryPageSize,
                    type: typeFilter
                );
            }
            catch (HttpRequestException) when (!targetCustomerId.HasValue)
            {
                var customerList = Customers.ToList();
                var fetched = await Task.WhenAll(customerList.Select(async c =>
                {
                    var r = await _api.GetLoyaltyTransactionsAsync(c.Id, pageNumber: 1, pageSize: 50, type: typeFilter);
                    return (c, r?.Data?.Items ?? []);
                }));

                var merged = fetched
                    .SelectMany(pair => pair.Item2.Select(tx => tx with
                    {
                        CustomerName = tx.CustomerName ?? pair.c.Name,
                        CustomerPhone = tx.CustomerPhone ?? pair.c.Phone
                    }))
                    .OrderByDescending(tx => tx.CreatedAt)
                    .ToList();

                var skip = (HistoryPageNumber - 1) * HistoryPageSize;
                var pageItems = merged.Skip(skip).Take(HistoryPageSize).ToList();
                res = POS.Contracts.V1.Common.ApiResponse<POS.Contracts.V1.Common.PagedResponse<PointTransactionResponse>>.Ok(
                    new POS.Contracts.V1.Common.PagedResponse<PointTransactionResponse>(pageItems, HistoryPageNumber, HistoryPageSize, merged.Count));
            }

            if (res?.Success == true && res.Data != null)
            {
                foreach (var tx in res.Data.Items)
                {
                    PointTransactions.Add(tx);
                }

                HistoryTotalCount = res.Data.TotalCount;
                HistoryTotalPages = Math.Max(1, (int)Math.Ceiling((double)res.Data.TotalCount / HistoryPageSize));
                IsHistoryEmpty = PointTransactions.Count == 0;
            }
            else
            {
                HistoryTotalCount = 0;
                HistoryTotalPages = 1;
                IsHistoryEmpty = true;
                if (!string.IsNullOrWhiteSpace(res?.Message))
                    ListError = res.Message;
            }
        }
        catch (Exception ex)
        {
            ListError = ex.Message;
            IsHistoryEmpty = PointTransactions.Count == 0;
        }
        finally
        {
            IsLoading = false;
            OnPropertyChanged(nameof(CanPreviousHistoryPage));
            OnPropertyChanged(nameof(CanNextHistoryPage));
        }
    }

    [RelayCommand]
    private Task ReloadHistoryAsync() => LoadPointTransactionsAsync();

    [RelayCommand]
    private Task ClearHistoryFilterAsync()
    {
        _suppressHistoryReload = true;
        try
        {
            HistorySelectedCustomer = null;
            HistorySelectedCustomerOption = HistoryCustomerOptions.FirstOrDefault();
            HistorySelectedTypeOption = HistoryTypeOptions[0];
            HistoryPageNumber = 1;
        }
        finally
        {
            _suppressHistoryReload = false;
        }
        return LoadPointTransactionsAsync();
    }

    [RelayCommand]
    private async Task PreviousHistoryPageAsync()
    {
        if (!CanPreviousHistoryPage) return;
        HistoryPageNumber--;
        await LoadPointTransactionsAsync();
    }

    [RelayCommand]
    private async Task NextHistoryPageAsync()
    {
        if (!CanNextHistoryPage) return;
        HistoryPageNumber++;
        await LoadPointTransactionsAsync();
    }

    [RelayCommand]
    private async Task ViewCustomerHistoryAsync(CustomerSummaryResponse customer)
    {
        if (customer == null) return;
        _suppressHistoryReload = true;
        try
        {
            HistorySelectedCustomer = customer;
            SyncHistoryCustomerOptions();
            HistoryPageNumber = 1;
        }
        finally
        {
            _suppressHistoryReload = false;
        }
        IsHistoryTab = true;
        await LoadPointTransactionsAsync();
    }
}
