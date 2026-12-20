using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using POS.Contracts.V1.Categories;

namespace POS.WinUI.ViewModels.Products;

public partial class ProductsViewModel
{
    public ObservableCollection<CategoryItemModel> ParentCategoryOptions { get; } = new();

    private void RebuildParentCategoryOptions(Guid? excludeCategoryId)
    {
        ParentCategoryOptions.Clear();
        ParentCategoryOptions.Add(new CategoryItemModel { Id = Guid.Empty, Name = "Không có (Danh mục gốc)" });

        var excludedIds = new HashSet<Guid>();
        if (excludeCategoryId.HasValue && excludeCategoryId.Value != Guid.Empty)
        {
            var targetNode = FindCategoryInTree(CategoriesTree, excludeCategoryId.Value);
            if (targetNode != null)
            {
                CollectSubtreeIds(targetNode, excludedIds);
            }
            else
            {
                excludedIds.Add(excludeCategoryId.Value);
            }
        }

        foreach (var opt in CategoryFilterOptions)
        {
            if (opt.Id == Guid.Empty || excludedIds.Contains(opt.Id)) continue;
            ParentCategoryOptions.Add(opt);
        }
    }

    private static CategoryItemModel? FindCategoryInTree(IEnumerable<CategoryItemModel> nodes, Guid id)
    {
        foreach (var node in nodes)
        {
            if (node.Id == id) return node;
            var found = FindCategoryInTree(node.SubCategories, id);
            if (found != null) return found;
        }
        return null;
    }

    private static void CollectSubtreeIds(CategoryItemModel node, HashSet<Guid> acc)
    {
        if (!acc.Add(node.Id)) return;
        foreach (var child in node.SubCategories)
        {
            CollectSubtreeIds(child, acc);
        }
    }
    // ── Trạng thái Modal Quản Lý Danh Mục ──
    [ObservableProperty]
    private bool _isCategoryModalOpen = false;

    [ObservableProperty]
    private bool _isCategoryEditMode = false;

    public string CategoryModalTitle => IsCategoryEditMode ? "Chỉnh sửa danh mục" : "Thêm mới danh mục hàng";

    [ObservableProperty]
    private Guid _categoryEditId = Guid.Empty;

    [ObservableProperty]
    private string _categoryEditName = string.Empty;

    [ObservableProperty]
    private CategoryItemModel? _categoryEditSelectedParent;

    [ObservableProperty]
    private int _categoryEditDisplayOrder = 1;

    [ObservableProperty]
    private bool _categoryEditIsVisible = true;

    [ObservableProperty]
    private string _categoryEditErrorMessage = string.Empty;

    [RelayCommand]
    public void OpenCreateCategoryModal()
    {
        IsCategoryEditMode = false;
        CategoryEditId = Guid.Empty;
        CategoryEditName = string.Empty;
        RebuildParentCategoryOptions(null);
        CategoryEditSelectedParent = ParentCategoryOptions.FirstOrDefault();
        CategoryEditDisplayOrder = CategoriesTree.Count + 1;
        CategoryEditIsVisible = true;
        CategoryEditErrorMessage = string.Empty;

        OnPropertyChanged(nameof(CategoryModalTitle));
        IsCategoryModalOpen = true;
    }

    [RelayCommand]
    public void OpenEditCategoryModal(CategoryItemModel? cat)
    {
        if (cat == null) return;

        IsCategoryEditMode = true;
        CategoryEditId = cat.Id;
        CategoryEditName = cat.Name;
        CategoryEditDisplayOrder = cat.DisplayOrder;
        CategoryEditIsVisible = cat.IsVisible;
        CategoryEditErrorMessage = string.Empty;

        RebuildParentCategoryOptions(cat.Id);
        CategoryEditSelectedParent = cat.ParentId.HasValue
            ? ParentCategoryOptions.FirstOrDefault(c => c.Id == cat.ParentId.Value) ?? ParentCategoryOptions.FirstOrDefault()
            : ParentCategoryOptions.FirstOrDefault();

        OnPropertyChanged(nameof(CategoryModalTitle));
        IsCategoryModalOpen = true;
    }

    [RelayCommand]
    public void CloseCategoryModal()
    {
        IsCategoryModalOpen = false;
    }

    [RelayCommand]
    public async Task SaveCategoryAsync()
    {
        if (string.IsNullOrWhiteSpace(CategoryEditName))
        {
            CategoryEditErrorMessage = "Vui lòng nhập tên danh mục.";
            return;
        }

        Guid? parentId = (CategoryEditSelectedParent != null && CategoryEditSelectedParent.Id != Guid.Empty && CategoryEditSelectedParent.Id != CategoryEditId)
            ? CategoryEditSelectedParent.Id
            : null;

        CategoryEditErrorMessage = string.Empty;
        IsLoading = true;

        try
        {
            if (!IsCategoryEditMode)
            {
                var req = new CreateCategoryRequest(
                    Name: CategoryEditName.Trim(),
                    ParentId: parentId,
                    DisplayOrder: CategoryEditDisplayOrder,
                    ImageUrl: null,
                    IsVisible: CategoryEditIsVisible
                );

                var res = await _categoryApi.CreateCategoryAsync(req);
                if (res != null && res.Success)
                {
                    ShowStatus($"Tạo danh mục '{CategoryEditName}' thành công!");
                    CloseCategoryModal();
                    _queryCache.InvalidateByPrefix("categories");
                    _queryCache.InvalidateByPrefix("products");
                    _queryCache.InvalidateByPrefix("kpi");
                    _queryCache.InvalidateByPrefix("pos-catalog");
                    await LoadCategoriesAsync();
                }
                else
                {
                    CategoryEditErrorMessage = res?.Error?.Message ?? "Không thể tạo danh mục.";
                }
            }
            else
            {
                var req = new UpdateCategoryRequest(
                    Name: CategoryEditName.Trim(),
                    ParentId: parentId,
                    DisplayOrder: CategoryEditDisplayOrder,
                    ImageUrl: null,
                    IsVisible: CategoryEditIsVisible
                );

                var res = await _categoryApi.UpdateCategoryAsync(CategoryEditId, req);
                if (res != null && res.Success)
                {
                    ShowStatus($"Cập nhật danh mục '{CategoryEditName}' thành công!");
                    CloseCategoryModal();
                    _queryCache.InvalidateByPrefix("categories");
                    _queryCache.InvalidateByPrefix("products");
                    _queryCache.InvalidateByPrefix("kpi");
                    _queryCache.InvalidateByPrefix("pos-catalog");
                    await LoadCategoriesAsync();
                }
                else
                {
                    CategoryEditErrorMessage = res?.Error?.Message ?? "Không thể cập nhật danh mục.";
                }
            }
        }
        catch (Exception ex)
        {
            CategoryEditErrorMessage = $"Lỗi: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    // ── Xác nhận Xóa Danh Mục ──
    [ObservableProperty]
    private bool _isDeleteCategoryConfirmOpen = false;

    [ObservableProperty]
    private CategoryItemModel? _categoryToDelete;

    [ObservableProperty]
    private string _deleteCategoryConfirmMessage = string.Empty;

    [RelayCommand]
    public void ToggleCategoryExpand(CategoryItemModel? cat)
    {
        if (cat == null) return;
        cat.ToggleExpanded();
    }

    [RelayCommand]
    public async Task DeleteCategoryAsync(CategoryItemModel? cat)
    {
        if (cat == null) return;

        var confirmed = await _confirmDialog.ShowDangerConfirmAsync(
            title: "Xác nhận xóa danh mục",
            message: $"Bạn có chắc chắn muốn xóa danh mục \"{cat.Name}\"?",
            warningMessage: "Nếu danh mục này có chứa hàng hóa hoặc danh mục con, hệ thống sẽ từ chối xóa để bảo toàn dữ liệu.",
            confirmText: "Xóa vĩnh viễn"
        );

        if (!confirmed) return;

        IsLoading = true;
        try
        {
            var res = await _categoryApi.DeleteCategoryAsync(cat.Id);
            if (res != null && res.Success)
            {
                ShowStatus($"Đã xóa danh mục '{cat.Name}'.");
                _queryCache.InvalidateByPrefix("categories");
                _queryCache.InvalidateByPrefix("kpi");
                await LoadCategoriesAsync();
                await LoadKpiSummaryAsync();
            }
            else
            {
                ShowStatus(res?.Error?.Message ?? "Không thể xóa danh mục. Có thể đang có sản phẩm hoặc danh mục con thuộc danh mục này.", isError: true);
            }
        }
        catch (Exception ex)
        {
            ShowStatus($"Lỗi khi xóa danh mục: {ex.Message}", isError: true);
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    public Task RequestDeleteCategoryAsync(CategoryItemModel? cat) => DeleteCategoryAsync(cat);
}
