using Microsoft.Extensions.DependencyInjection;
using POS.WinUI.Core.Services;
using POS.WinUI.ViewModels.Operations;
using Wpf.Ui.Controls;

namespace POS.WinUI.Tests.Operations;

public sealed class SectionNavigationTests
{
    private static SessionService Session()
    {
        var session = new SessionService();
        session.SetSession("token", "refresh", Guid.NewGuid().ToString(), "Owner", "Owner", Guid.NewGuid().ToString(), isChainOwner: true);
        return session;
    }
    [Fact]
    public async Task Native_and_API_tabs_share_selection_and_preserve_the_form_between_switches()
    {
        var session = Session();
        using var provider = new ServiceCollection().AddSingleton(session).AddTransient<TestWorkspace>().BuildServiceProvider();
        using var tabs = new SectionNavigationViewModel(provider, session);
        var nativeSelections = 0;
        tabs.AddNative("Existing", () => "Existing", SymbolRegular.Box24, () => { nativeSelections++; return Task.CompletedTask; });
        tabs.AddWorkspace<TestWorkspace>("New", () => "New", SymbolRegular.People24);
        await tabs.SelectCommand.ExecuteAsync("New");
        var form = Assert.IsType<TestWorkspace>(tabs.ActiveWorkspace); form.Draft = "unsaved"; form.IsEditing = true;
        await tabs.SelectCommand.ExecuteAsync("Existing");
        Assert.True(tabs.IsNative); Assert.Null(tabs.ActiveWorkspace); Assert.Equal(1, nativeSelections);
        await tabs.SelectCommand.ExecuteAsync("New");
        Assert.Same(form, tabs.ActiveWorkspace); Assert.Equal("unsaved", form.Draft); Assert.Equal(1, form.Loads);
        Assert.Single(tabs.Tabs, t => t.IsSelected); Assert.Equal("New", tabs.SelectedId);
    }
    [Fact]
    public void Existing_internal_tab_changes_update_the_shared_tab_selection()
    {
        var session = Session();
        using var provider = new ServiceCollection().BuildServiceProvider();
        using var tabs = new SectionNavigationViewModel(provider, session);
        var parent = new NativePage();
        tabs.AddNative("List", () => "List", SymbolRegular.Box24, () => Task.CompletedTask);
        tabs.AddNative("Details", () => "Details", SymbolRegular.Box24, () => Task.CompletedTask);
        tabs.BindNativeState(parent, () => parent.Details ? "Details" : "List", nameof(parent.Details));
        parent.Details = true;
        Assert.Equal("Details", tabs.SelectedId); Assert.True(tabs.Tabs[1].IsSelected); Assert.False(tabs.Tabs[0].IsSelected);
    }
    private sealed class NativePage : CommunityToolkit.Mvvm.ComponentModel.ObservableObject
    {
        private bool _details;
        public bool Details { get => _details; set => SetProperty(ref _details, value); }
    }
    [Fact]
    public async Task Report_tabs_can_share_one_workspace_and_configure_its_type_without_a_second_selector()
    {
        var session = Session();
        using var provider = new ServiceCollection().AddSingleton(session).AddTransient<TestWorkspace>().BuildServiceProvider();
        using var tabs = new SectionNavigationViewModel(provider, session);
        tabs.AddWorkspace<TestWorkspace>("First", () => "First", SymbolRegular.Box24, "shared", vm => ((TestWorkspace)vm).Draft = "first");
        tabs.AddWorkspace<TestWorkspace>("Second", () => "Second", SymbolRegular.Box24, "shared", vm => ((TestWorkspace)vm).Draft = "second");
        await tabs.SelectCommand.ExecuteAsync("First"); var model = tabs.ActiveWorkspace;
        await tabs.SelectCommand.ExecuteAsync("Second");
        Assert.Same(model, tabs.ActiveWorkspace); Assert.Equal("second", ((TestWorkspace)model!).Draft); Assert.Equal(1, ((TestWorkspace)model).Loads);
    }
    [Fact]
    public async Task Logout_disposes_retained_forms_and_prevents_reopening_the_old_session()
    {
        var session = Session();
        using var provider = new ServiceCollection().AddSingleton(session).AddTransient<TestWorkspace>().BuildServiceProvider();
        using var tabs = new SectionNavigationViewModel(provider, session);
        tabs.AddWorkspace<TestWorkspace>("New", () => "New", SymbolRegular.People24);
        await tabs.SelectCommand.ExecuteAsync("New"); var form = (TestWorkspace)tabs.ActiveWorkspace!;
        session.Clear();
        Assert.True(form.WasDisposed); Assert.Null(tabs.ActiveWorkspace); Assert.False(tabs.CanNavigate);
        await tabs.SelectCommand.ExecuteAsync("New"); Assert.Null(tabs.ActiveWorkspace);
    }
    public sealed class TestWorkspace(SessionService session) : ApiWorkspaceViewModel(session)
    {
        public override string TabId => "Test";
        public override string Title => "Test";
        public override string Subtitle => "Test";
        public string Draft { get; set; } = "";
        public int Loads { get; private set; }
        public bool WasDisposed { get; private set; }
        public override Task InitializeAsync() { Loads++; return Task.CompletedTask; }
        public override void Dispose() { WasDisposed = true; base.Dispose(); }
    }
}
