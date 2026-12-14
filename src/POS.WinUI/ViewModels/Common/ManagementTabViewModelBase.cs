using System;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using POS.WinUI.Core.Services;
using POS.WinUI.ViewModels.Operations;
using Wpf.Ui.Controls;

namespace POS.WinUI.ViewModels.Common;

public abstract partial class ManagementTabViewModelBase : ObservableObject, IDisposable
{
    protected readonly SessionService SessionService = default!;
    public SectionNavigationViewModel? Sections { get; private set; }
    public void ConfigureSections(SectionNavigationFactory factory)
    {
        if (Sections != null) return;
        Sections = factory.Create(this); OnPropertyChanged(nameof(Sections));
    }

    public abstract string TabId { get; }
    public abstract string Title { get; }
    public abstract string Subtitle { get; }
    public abstract SymbolRegular Icon { get; }

    [ObservableProperty]
    private bool _isLoading;

    // ── Toast Notification dùng chung toàn bộ các tab quản lý ──
    [ObservableProperty]
    private string? _toastMessage;

    [ObservableProperty]
    private string _toastType = "Info";

    public void ShowToast(string message, string type = "Info")
    {
        if (string.IsNullOrWhiteSpace(message)) return;
        ToastType = type;
        if (ToastMessage == message)
        {
            ToastMessage = string.Empty;
        }
        ToastMessage = message;
    }

    public void ShowError(string message) => ShowToast(message, "Error");
    public void ShowSuccess(string message) => ShowToast(message, "Success");
    public void ShowWarning(string message) => ShowToast(message, "Warning");
    public void ShowInfo(string message) => ShowToast(message, "Info");

    public bool IsOwner => SessionService?.IsOwner ?? false;
    public bool IsStoreManager => SessionService?.IsStoreManager ?? false;
    public bool IsCashier => SessionService?.IsCashier ?? false;
    public int RoleLevel => SessionService?.RoleLevel ?? 0;
    public string? CurrentStoreId => SessionService?.EffectiveStoreId;
    public string? CurrentStoreName => SessionService?.StoreName;
    public LocalizationService Loc => LocalizationService.Instance;

    protected ManagementTabViewModelBase(SessionService? sessionService = null)
    {
        SessionService = sessionService 
                      ?? SessionService.Current 
                      ?? App.Services?.GetService<SessionService>()!;

        if (SessionService != null)
        {
            SessionService.StoreChanged += OnStoreChangedInternal;
        }

        LocalizationService.Instance.PropertyChanged += OnLocalizationChanged;
    }

    private void OnLocalizationChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Subtitle));
        OnLanguageChanged();
        Sections?.RefreshTitles();
    }

    protected virtual void OnLanguageChanged()
    {
    }

    private void OnStoreChangedInternal(string storeId, string? storeName)
    {
        OnPropertyChanged(nameof(CurrentStoreId));
        OnPropertyChanged(nameof(CurrentStoreName));
        OnStoreChanged(storeId, storeName);
    }

    protected virtual void OnStoreChanged(string storeId, string? storeName)
    {
    }

    protected bool HasPermission(string permissionCode) => SessionService?.HasPermission(permissionCode) ?? false;

    protected bool IsInRole(string roles) => SessionService?.IsInRole(roles) ?? false;

    public virtual void Dispose()
    {
        Sections?.Dispose();
        if (SessionService != null)
        {
            SessionService.StoreChanged -= OnStoreChangedInternal;
        }
        LocalizationService.Instance.PropertyChanged -= OnLocalizationChanged;
        GC.SuppressFinalize(this);
    }
}
