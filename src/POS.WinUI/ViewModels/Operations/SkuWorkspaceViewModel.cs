using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using POS.Contracts.V1.Products;
using POS.WinUI.Core.ApiClients;
using POS.WinUI.Core.Services;

namespace POS.WinUI.ViewModels.Operations;

public abstract partial class SkuWorkspaceViewModel(ProductApiClient products, SessionService session) : ApiWorkspaceViewModel(session)
{
    protected ProductApiClient ProductsApi { get; } = products;
    public ObservableCollection<ProductSummaryResponse> Products { get; } = [];
    public ObservableCollection<SkuResponse> Skus { get; } = [];
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private ProductSummaryResponse? _selectedProduct;
    [ObservableProperty] private SkuResponse? _selectedSku;
    [ObservableProperty] private int _productPage = 1;
    [ObservableProperty] private int _productCount;
    protected bool SuppressSkuAutoLoad { get; set; }
    protected virtual bool AutoSelectFirstProduct => false;
    protected virtual bool AutoSelectFirstSku => false;
    public string ProductPageText => $"Trang {ProductPage} / {Math.Max(1, (int)Math.Ceiling(ProductCount / 20d))} — {ProductCount} sản phẩm";

    partial void OnSelectedProductChanged(ProductSummaryResponse? value)
    {
        Skus.Clear();
        SelectedSku = null;
        OnSkuContextChanged();
        if (!SuppressSkuAutoLoad && value != null && !IsLoading)
        {
            _ = AutoLoadSkusForProductAsync(value);
        }
    }

    partial void OnSelectedSkuChanged(SkuResponse? value)
    {
        OnSkuContextChanged();
        if (!SuppressSkuAutoLoad && !IsLoading)
        {
            OnSkuSelectionInteractiveChanged(value);
        }
    }

    protected virtual void OnSkuContextChanged() { }
    protected virtual Task OnSkuAutoLoadedAsync(CancellationToken ct) => Task.CompletedTask;
    protected virtual void OnSkuSelectionInteractiveChanged(SkuResponse? value) { }

    private Task AutoLoadSkusForProductAsync(ProductSummaryResponse product) => RunAsync(async ct =>
    {
        RequireSavedChanges();
        if (!ReferenceEquals(SelectedProduct, product)) return;
        await LoadSkusCoreAsync(ct, autoSelectFirst: AutoSelectFirstSku);
        await OnSkuAutoLoadedAsync(ct);
    }, "products:read");

    protected async Task LoadSkusCoreAsync(CancellationToken ct, bool autoSelectFirst)
    {
        if (SelectedProduct == null) return;
        var result = await ProductsApi.GetProductByIdAsync(SelectedProduct.Id, ct);
        Require(result is { Success: true, Data: not null }, "Không tải được SKU.");
        ct.ThrowIfCancellationRequested();
        SuppressSkuAutoLoad = true;
        try
        {
            Replace(Skus, result!.Data!.Skus);
            SelectedSku = autoSelectFirst && Skus.Count > 0 ? Skus[0] : null;
        }
        finally
        {
            SuppressSkuAutoLoad = false;
        }
        OnSkuContextChanged();
    }

    protected async Task FindProductsCoreAsync(CancellationToken ct)
    {
        var result = await ProductsApi.GetProductsAsync(search: Search, pageNumber: ProductPage, pageSize: 20, storeId: StoreId, ct: ct);
        Require(result is { Success: true, Data: not null }, "Không tải được sản phẩm.");
        ct.ThrowIfCancellationRequested();
        SuppressSkuAutoLoad = true;
        try
        {
            Replace(Products, result!.Data!.Items);
            ProductCount = result.Data.TotalCount;
            Skus.Clear();
            SelectedProduct = AutoSelectFirstProduct && Products.Count > 0 ? Products[0] : null;
            SelectedSku = null;
        }
        finally
        {
            SuppressSkuAutoLoad = false;
        }
        OnSkuContextChanged();
        OnPropertyChanged(nameof(ProductPageText));
        if (SelectedProduct != null)
        {
            await LoadSkusCoreAsync(ct, autoSelectFirst: AutoSelectFirstSku);
            await OnSkuAutoLoadedAsync(ct);
        }
    }

    public override Task InitializeAsync() => RunAsync(async ct =>
    {
        RequireSavedChanges();
        await FindProductsCoreAsync(ct);
    }, "products:read");

    [RelayCommand] private Task FindProductsAsync() { ProductPage = 1; return InitializeAsync(); }
    [RelayCommand] private Task PreviousProductsAsync() { if (ProductPage > 1 && CanBrowse) ProductPage--; return InitializeAsync(); }
    [RelayCommand] private Task NextProductsAsync() { if (ProductPage * 20 < ProductCount && CanBrowse) ProductPage++; return InitializeAsync(); }

    [RelayCommand]
    private Task LoadSkusAsync() => RunAsync(async ct =>
    {
        RequireSavedChanges();
        Require(SelectedProduct != null, "Chọn sản phẩm rồi bấm Tải SKU.");
        await LoadSkusCoreAsync(ct, autoSelectFirst: AutoSelectFirstSku);
        await OnSkuAutoLoadedAsync(ct);
    }, "products:read");

    protected override void ClearContext()
    {
        SuppressSkuAutoLoad = true;
        try
        {
            Products.Clear();
            Skus.Clear();
            SelectedSku = null;
            SelectedProduct = null;
            ProductPage = 1;
            ProductCount = 0;
            Search = "";
        }
        finally
        {
            SuppressSkuAutoLoad = false;
        }
    }
}
