using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using POS.WinUI.Core.Services;
using Wpf.Ui.Controls;

namespace POS.WinUI.ViewModels.Operations;

public sealed partial class SectionTab(string id, Func<string> title, SymbolRegular icon, ICommand command) : ObservableObject
{
    public string Id { get; } = id;
    public string Title => title();
    public SymbolRegular Icon { get; } = icon;
    public ICommand Command { get; } = command;
    [ObservableProperty] private bool _isSelected;
    public void RefreshTitle() => OnPropertyChanged(nameof(Title));
}

/// <summary>One tab strip per module. Existing content and API workspaces share its content area.</summary>
public sealed partial class SectionNavigationViewModel : ObservableObject, IDisposable
{
    private readonly IServiceProvider services;
    private readonly SessionService session;
    public SectionNavigationViewModel(IServiceProvider services, SessionService session)
    { this.services = services; this.session = session; session.SessionChanged += Dispose; }
    private sealed record Destination(Func<Task>? Native, Type? Workspace, string CacheKey, Action<ApiWorkspaceViewModel>? Configure);
    private readonly Dictionary<string, Destination> _destinations = [];
    private readonly Dictionary<string, (IServiceScope Scope, ApiWorkspaceViewModel Model)> _workspaces = [];
    private bool _disposed;
    private INotifyPropertyChanged? _parent;
    private Func<string>? _nativeId;
    private string[] _nativeProperties = [];
    public void BindNativeState(INotifyPropertyChanged parent, Func<string> readId, params string[] properties)
    {
        _parent = parent; _nativeId = readId; _nativeProperties = properties;
        parent.PropertyChanged += NativeChanged;
    }
    private void NativeChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!IsNative || !_nativeProperties.Contains(e.PropertyName)) return;
        var id = _nativeId!();
        if (!_destinations.TryGetValue(id, out var destination) || destination.Workspace != null) return;
        SelectedId = id; foreach (var tab in Tabs) tab.IsSelected = tab.Id == id;
    }
    public ObservableCollection<SectionTab> Tabs { get; } = [];
    [ObservableProperty] private ApiWorkspaceViewModel? _activeWorkspace;
    [ObservableProperty] private string _selectedId = "";
    public bool IsNative => ActiveWorkspace == null;
    public bool IsWorkspace => ActiveWorkspace != null;
    public bool CanNavigate => !_disposed && ActiveWorkspace?.IsLoading != true;

    public void AddNative(string id, Func<string> title, SymbolRegular icon, Func<Task> select)
        => Add(id, title, icon, new(select, null, id, null));
    public void AddWorkspace<T>(string id, Func<string> title, SymbolRegular icon, string? cacheKey = null,
        Action<ApiWorkspaceViewModel>? configure = null, Func<Task>? onSelect = null) where T : ApiWorkspaceViewModel
        => Add(id, title, icon, new(onSelect, typeof(T), cacheKey ?? id, configure));
    private void Add(string id, Func<string> title, SymbolRegular icon, Destination destination)
    {
        _destinations.Add(id, destination); Tabs.Add(new(id, title, icon, SelectCommand));
        if (Tabs.Count == 1) { SelectedId = id; Tabs[0].IsSelected = true; }
    }
    partial void OnActiveWorkspaceChanged(ApiWorkspaceViewModel? oldValue, ApiWorkspaceViewModel? newValue)
    {
        if (oldValue != null) oldValue.PropertyChanged -= WorkspaceChanged;
        if (newValue != null) newValue.PropertyChanged += WorkspaceChanged;
        OnPropertyChanged(nameof(IsNative)); OnPropertyChanged(nameof(IsWorkspace)); OnPropertyChanged(nameof(CanNavigate));
    }
    private void WorkspaceChanged(object? sender, PropertyChangedEventArgs e)
    { if (e.PropertyName == nameof(ApiWorkspaceViewModel.IsLoading)) OnPropertyChanged(nameof(CanNavigate)); }

    [RelayCommand] private async Task SelectAsync(string? id)
    {
        if (id == null || !CanNavigate || !session.IsLoggedIn || !_destinations.TryGetValue(id, out var destination)) return;
        SelectedId = id;
        foreach (var tab in Tabs) tab.IsSelected = tab.Id == id;
        var firstVisit = false;
        if (destination.Workspace == null) ActiveWorkspace = null;
        else
        {
            if (!_workspaces.TryGetValue(destination.CacheKey, out var workspace))
            {
                var scope = services.CreateScope();
                try { workspace = (scope, (ApiWorkspaceViewModel)scope.ServiceProvider.GetRequiredService(destination.Workspace)); }
                catch { scope.Dispose(); throw; }
                _workspaces.Add(destination.CacheKey, workspace); firstVisit = true;
            }
            ActiveWorkspace = workspace.Model;
            var shouldInitialize = firstVisit || (ActiveWorkspace.Error != null && !ActiveWorkspace.HasUnsavedChanges);
            destination.Configure?.Invoke(ActiveWorkspace);
            if (_disposed) return;
            // A tab switch preserves the draft and never re-fetches over unsaved input.
            if (shouldInitialize) await ActiveWorkspace.InitializeAsync();
            if (_disposed) return;
        }
        if (destination.Native != null) await destination.Native();
    }
    public void RefreshTitles() { foreach (var tab in Tabs) tab.RefreshTitle(); }
    public void Dispose()
    {
        if (_disposed) return; _disposed = true; ActiveWorkspace = null;
        session.SessionChanged -= Dispose;
        if (_parent != null) _parent.PropertyChanged -= NativeChanged;
        foreach (var item in _workspaces.Values) item.Scope.Dispose();
        _workspaces.Clear();
    }
}
