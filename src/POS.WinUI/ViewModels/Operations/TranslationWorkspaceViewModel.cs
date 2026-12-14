using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using POS.Contracts.V1.Config;
using POS.WinUI.Core.ApiClients;
using POS.WinUI.Core.Services;

namespace POS.WinUI.ViewModels.Operations;

public sealed partial class TranslationEntry(string key, string text) : ObservableObject
{
    public string Key { get; } = key;
    [ObservableProperty] private string _text = text;
}

public sealed partial class TranslationWorkspaceViewModel(ConfigApiClient api, SessionService session) : ApiWorkspaceViewModel(session)
{
    public override string TabId => "Translations";
    public override string Title => "Nội dung ngôn ngữ";
    public override string Subtitle => "Biên tập bản dịch dùng chung. Khóa hiện có được giữ nguyên để không làm mất liên kết giao diện";
    public ObservableCollection<TranslationEntry> Entries { get; } = [];
    public ObservableCollection<TranslationEntry> FilteredEntries { get; } = [];
    public IReadOnlyList<Choice> Languages { get; } = [new("vi", "Tiếng Việt"), new("en", "English")];
    [ObservableProperty] private string _language = "vi";
    [ObservableProperty] private string _searchText = "";
    [ObservableProperty] private string _newKey = "";
    [ObservableProperty] private string _newText = "";
    [ObservableProperty] private bool _dirty;
    private string? _loadedLanguage;
    public bool CanChooseLanguage => !Dirty;
    partial void OnDirtyChanged(bool value) => OnPropertyChanged(nameof(CanChooseLanguage));
    partial void OnSearchTextChanged(string value) => ApplyFilter();
    public override bool HasUnsavedChanges => Dirty || !string.IsNullOrWhiteSpace(NewKey) || !string.IsNullOrWhiteSpace(NewText);

    public override Task InitializeAsync() => RunAsync(async ct =>
    {
        Require(!HasUnsavedChanges, "Hãy lưu bản dịch đang sửa hoặc đóng màn hình để bỏ thay đổi trước khi tải lại.");
        Require(Languages.Any(l => l.Code == Language), "Chọn ngôn ngữ hợp lệ.");
        var result = await api.GetI18nDictionaryAsync(Language, ct);
        Require(result is { Success: true, Data: not null }, "Không tải được từ điển ngôn ngữ.");
        ct.ThrowIfCancellationRequested();
        SetEntries(result!.Data!);
    }, "config:read");

    private void ApplyFilter()
    {
        var query = SearchText.Trim();
        var items = string.IsNullOrEmpty(query)
            ? Entries
            : Entries.Where(e =>
                e.Key.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                e.Text.Contains(query, StringComparison.OrdinalIgnoreCase));
        Replace(FilteredEntries, items);
    }

    private void SetEntries(I18nDictionaryResponse result)
    {
        foreach (var item in Entries) item.PropertyChanged -= EntryChanged;
        Replace(Entries, result.Translations.OrderBy(p => p.Key).Select(p => new TranslationEntry(p.Key, p.Value)));
        foreach (var item in Entries) item.PropertyChanged += EntryChanged;
        ApplyFilter();
        _loadedLanguage = result.LanguageCode;
        Dirty = false;
    }

    private void EntryChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => Dirty = true;

    [RelayCommand]
    private void AddKey()
    {
        if (!CanInteract) return;
        if (_loadedLanguage != Language) { Error = "Tải đúng ngôn ngữ trước khi thêm khóa."; return; }
        var key = NewKey.Trim();
        if (key.Length == 0 || Entries.Any(e => e.Key == key)) { Error = "Khóa không được trống hoặc trùng với khóa đã có."; return; }
        var item = new TranslationEntry(key, NewText);
        item.PropertyChanged += EntryChanged;
        Entries.Add(item);
        ApplyFilter();
        NewKey = NewText = "";
        Dirty = true;
        Error = null;
    }

    [RelayCommand]
    private Task SaveAsync() => RunAsync(async ct =>
    {
        Require(string.IsNullOrWhiteSpace(NewKey) && string.IsNullOrWhiteSpace(NewText), "Bấm Thêm vào danh sách cho khóa mới trước khi lưu bản dịch.");
        Require(_loadedLanguage == Language, "Tải đúng ngôn ngữ trước khi lưu.");
        Require(Entries.Count > 0, "Chưa có nội dung để lưu.");
        var result = await api.UpdateI18nDictionaryAsync(Language, new(Entries.ToDictionary(e => e.Key, e => e.Text)), ct);
        Require(result is { Success: true, Data: not null }, result?.Error?.Message ?? "Không lưu được bản dịch.");
        ct.ThrowIfCancellationRequested();
        SetEntries(result!.Data!);
        if (LocalizationService.Instance.LanguageCode == Language) LocalizationService.Instance.Apply(Language, result.Data!.Translations);
        ShowSuccess("Đã lưu nội dung bản dịch.");
    }, "config:manage_global");

    protected override void ClearContext()
    {
        foreach (var item in Entries) item.PropertyChanged -= EntryChanged;
        Entries.Clear();
        FilteredEntries.Clear();
        _loadedLanguage = null;
        Dirty = false;
        NewKey = NewText = SearchText = "";
    }
}
