using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using POS.Contracts.V1.Inventory;
using POS.Contracts.V1.Products;
using POS.WinUI.Core.ApiClients;
using POS.WinUI.Core.Services;

namespace POS.WinUI.ViewModels.Operations;

public sealed partial class StockHistoryWorkspaceViewModel(ProductApiClient products, InventoryApiClient inventory, SessionService session) : SkuWorkspaceViewModel(products, session)
{
    public override string TabId => "StockHistory";
    public override string Title => "Lô hàng & Biến động kho";
    public override string Subtitle => "Tra cứu lô hàng, hạn sử dụng và lịch sử biến động tồn kho theo cửa hàng hoặc từng SKU";
    protected override bool AutoSelectFirstProduct => false;
    protected override bool AutoSelectFirstSku => true;

    public ObservableCollection<StockBatchResponse> Batches { get; } = [];
    public ObservableCollection<StockTransactionResponse> Transactions { get; } = [];
    public IReadOnlyList<Choice> Types { get; } = [new("", "Mọi giao dịch"), new("StockIn", "Nhập kho"), new("SaleOut", "Bán hàng"), new("Dispose", "Xuất hủy"), new("Adjust", "Kiểm kê/Điều chỉnh")];
    [ObservableProperty] private DateTime? _expiryBefore;
    [ObservableProperty] private string _type = "";
    [ObservableProperty] private int _page = 1;
    [ObservableProperty] private int _batchCount;
    [ObservableProperty] private int _transactionCount;
    public string PageText => $"Trang {Page} — {BatchCount:N0} lô, {TransactionCount:N0} giao dịch";

    partial void OnTypeChanged(string value)
    {
        if (!SuppressSkuAutoLoad && !IsLoading && StoreId.HasValue)
        {
            Page = 1;
            _ = RunAsync(LoadAsync, "inventory:read");
        }
    }

    protected override void OnSkuContextChanged()
    {
        Batches.Clear();
        Transactions.Clear();
        Page = 1;
        BatchCount = TransactionCount = 0;
        OnPropertyChanged(nameof(PageText));
    }

    protected override Task OnSkuAutoLoadedAsync(CancellationToken ct) => LoadAsync(ct);

    protected override void OnSkuSelectionInteractiveChanged(SkuResponse? value)
    {
        if (value != null && StoreId.HasValue)
        {
            Page = 1;
            _ = RunAsync(LoadAsync, "inventory:read");
        }
    }

    public override Task InitializeAsync() => RunAsync(async ct =>
    {
        RequireSavedChanges();
        if (HasPermission("products:read"))
        {
            await FindProductsCoreAsync(ct);
        }
        await LoadAsync(ct);
    }, "inventory:read");

    private async Task LoadAsync(CancellationToken ct)
    {
        Require(StoreId.HasValue, "Chọn cửa hàng để tra kho.");
        var batches = await inventory.GetStockBatchesAsync(SelectedSku?.Id, ExpiryBefore.HasValue ? DateOnly.FromDateTime(ExpiryBefore.Value) : null, Page, 20, ct);
        var transactions = await inventory.GetStockTransactionsAsync(SelectedSku?.Id, string.IsNullOrWhiteSpace(Type) ? null : Type, Page, 20, ct);
        Require(batches is { Success: true, Data: not null } && transactions is { Success: true, Data: not null }, "Không tải được dữ liệu lô/lịch sử kho.");
        ct.ThrowIfCancellationRequested();
        Replace(Batches, batches!.Data!.Items);
        Replace(Transactions, transactions!.Data!.Items);
        BatchCount = batches.Data.TotalCount;
        TransactionCount = transactions.Data.TotalCount;
        OnPropertyChanged(nameof(PageText));
    }

    [RelayCommand] private Task ViewAsync() { Page = 1; return RunAsync(LoadAsync, "inventory:read"); }

    public Task FocusSkuAsync(Guid skuId, string productName) => RunAsync(async ct =>
    {
        Require(StoreId.HasValue, "Chọn cửa hàng để tra kho.");
        RequireSavedChanges();
        Search = productName;
        ExpiryBefore = null;
        Type = "";
        Page = 1;

        var detail = await ProductsApi.GetSkuByIdAsync(skuId, ct);
        ct.ThrowIfCancellationRequested();

        if (HasPermission("products:read"))
        {
            await FindProductsCoreAsync(ct);
            var product = Products.FirstOrDefault(p => detail?.Data != null && p.Id == detail.Data.ProductId) ?? Products.FirstOrDefault();
            if (product != null)
            {
                SuppressSkuAutoLoad = true;
                try
                {
                    SelectedProduct = product;
                }
                finally
                {
                    SuppressSkuAutoLoad = false;
                }
                await LoadSkusCoreAsync(ct, autoSelectFirst: false);
                SuppressSkuAutoLoad = true;
                try
                {
                    SelectedSku = Skus.FirstOrDefault(s => s.Id == skuId) ?? Skus.FirstOrDefault();
                }
                finally
                {
                    SuppressSkuAutoLoad = false;
                }
            }
        }

        var targetSkuId = SelectedSku?.Id ?? skuId;
        var batches = await inventory.GetStockBatchesAsync(targetSkuId, null, Page, 20, ct);
        var transactions = await inventory.GetStockTransactionsAsync(targetSkuId, null, Page, 20, ct);
        Require(batches is { Success: true, Data: not null } && transactions is { Success: true, Data: not null }, "Không tải được dữ liệu lô/lịch sử kho.");
        ct.ThrowIfCancellationRequested();
        Replace(Batches, batches!.Data!.Items);
        Replace(Transactions, transactions!.Data!.Items);
        BatchCount = batches.Data.TotalCount;
        TransactionCount = transactions.Data.TotalCount;
        OnPropertyChanged(nameof(PageText));
    }, "inventory:read");
    [RelayCommand] private Task PreviousAsync() { if (Page > 1 && CanInteract) Page--; return RunAsync(LoadAsync, "inventory:read"); }
    [RelayCommand] private Task NextAsync() { if (Page * 20 < Math.Max(BatchCount, TransactionCount) && CanInteract) Page++; return RunAsync(LoadAsync, "inventory:read"); }

    [RelayCommand]
    private Task AllSkusAsync()
    {
        SuppressSkuAutoLoad = true;
        try
        {
            SelectedProduct = null;
            Skus.Clear();
            SelectedSku = null;
            Page = 1;
        }
        finally
        {
            SuppressSkuAutoLoad = false;
        }
        return RunAsync(LoadAsync, "inventory:read");
    }

    protected override void ClearContext()
    {
        base.ClearContext();
        OnSkuContextChanged();
        ExpiryBefore = null;
        Type = "";
    }
}
