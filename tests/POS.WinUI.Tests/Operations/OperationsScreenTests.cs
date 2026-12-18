using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using NSubstitute;
using POS.Contracts.V1.Auth;
using POS.Contracts.V1.Common;
using POS.Contracts.V1.Config;
using POS.Contracts.V1.Inventory;
using POS.Contracts.V1.Rbac;
using POS.Contracts.V1.Reports;
using POS.Contracts.V1.Stores;
using POS.WinUI.Core.ApiClients;
using POS.WinUI.Core.Services;
using POS.WinUI.ViewModels.Operations;

namespace POS.WinUI.Tests.Operations;

public sealed class OperationsScreenTests
{
    private static SessionService Owner()
    {
        var session = new SessionService();
        session.SetSession("token", "refresh", Guid.NewGuid().ToString(), "Owner", "Owner", Guid.NewGuid().ToString(), isChainOwner: true);
        return session;
    }
    private static HttpClient Client(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) =>
        new(new Handler(respond)) { BaseAddress = new("http://localhost/") };
    private static HttpResponseMessage Ok<T>(T value) => new(HttpStatusCode.OK) { Content = JsonContent.Create(ApiResponse<T>.Ok(value)) };
    private static HttpResponseMessage Failure() => new(HttpStatusCode.ServiceUnavailable) { Content = new StringContent("{\"error\":{\"message\":\"Server unavailable\"}}") };
    private static readonly SupplierResponse Supplier = new(Guid.NewGuid(), "Supplier from API", null, null, null, null, null, null, true, DateTimeOffset.UtcNow);

    [Fact]
    public async Task Supplier_search_encodes_filters_and_uses_authenticated_store_scope()
    {
        var session = Owner(); Uri? url = null;
        using var http = Client((request, _) =>
        {
            url = request.RequestUri;
            Assert.Equal("token", request.Headers.Authorization?.Parameter);
            Assert.Equal(session.StoreId, Assert.Single(request.Headers.GetValues("X-Store-Id")));
            return Task.FromResult(Ok(new PagedResponse<SupplierResponse>([Supplier], 2, 20, 21)));
        });
        var result = await new OperationsApiClient(http, session).SuppliersAsync("Hà & Co", false, 2, default);
        Assert.Equal(Supplier, Assert.Single(result.Items));
        Assert.Contains("search=H%C3%A0%20%26%20Co", url!.AbsoluteUri);
        Assert.Contains("pageNumber=2", url.Query); Assert.Contains("isActive=false", url.Query);
    }

    [Fact]
    public async Task No_content_delete_and_credential_endpoints_do_not_attempt_json_deserialization()
    {
        var paths = new List<string>();
        using var http = Client((request, _) => { paths.Add(request.RequestUri!.AbsolutePath); return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent)); });
        var api = new OperationsApiClient(http, Owner());
        await api.DeleteSupplierAsync(Supplier.Id, default);
        await api.ChangePasswordAsync(new("current", "new-password"), default);
        await api.ChangePinAsync(new("123456", "654321"), default);
        Assert.Equal(3, paths.Count); Assert.Contains("/api/v1/auth/change-pin", paths);
    }

    [Fact]
    public async Task Empty_server_result_remains_empty_and_server_errors_are_visible()
    {
        var fail = false; var session = Owner();
        using var http = Client((_, _) => Task.FromResult(fail ? Failure() : Ok(new PagedResponse<SupplierResponse>([], 1, 20, 0))));
        using var vm = new SuppliersWorkspaceViewModel(new(http, session), new(http, session), new Dialogs(), session);
        await vm.InitializeAsync(); Assert.Empty(vm.Suppliers); Assert.Null(vm.Error);
        fail = true; await vm.InitializeAsync(); Assert.Empty(vm.Suppliers); Assert.Equal("Server unavailable", vm.Error); Assert.False(vm.IsLoading);
    }

    [Fact]
    public async Task Refresh_during_edit_preserves_the_draft_without_sending_a_request()
    {
        var requests = 0; var session = Owner();
        using var http = Client((_, _) => { requests++; return Task.FromResult(Failure()); });
        using var vm = new SuppliersWorkspaceViewModel(new(http, session), new(http, session), new Dialogs(), session);
        vm.NewCommand.Execute(null); vm.Name = "Unsaved supplier";
        await vm.RefreshCommand.ExecuteAsync(null);
        Assert.Equal(0, requests); Assert.Equal("Unsaved supplier", vm.Name); Assert.True(vm.IsEditing); Assert.NotNull(vm.Error);
    }

    [Fact]
    public async Task Denied_commands_never_send_a_mutation_request()
    {
        var requests = 0; var session = new SessionService();
        session.SetSession("token", "refresh", Guid.NewGuid().ToString(), "Cashier", "Cashier", Guid.NewGuid().ToString(), permissions: ["suppliers:read"]);
        using var http = Client((_, _) => { requests++; return Task.FromResult(Failure()); });
        using var vm = new SuppliersWorkspaceViewModel(new(http, session), new(http, session), new Dialogs(), session);
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.Equal(0, requests); Assert.Contains("quyền", vm.Error);
    }

    [Fact]
    public async Task Successful_payment_clears_form_even_when_history_refresh_fails()
    {
        var posts = 0; var session = Owner();
        using var http = Client((request, _) =>
        {
            if (request.Method == HttpMethod.Post)
            {
                posts++; return Task.FromResult(Ok(new SupplierPaymentResponse(Guid.NewGuid(), Supplier.Id, null, 120000, "Cash", null, Guid.NewGuid(), DateTimeOffset.UtcNow)));
            }
            return Task.FromResult(Failure());
        });
        using var vm = new SuppliersWorkspaceViewModel(new(http, session), new(http, session), new Dialogs(), session) { Selected = Supplier, PaymentAmount = "120000" };
        Assert.False(vm.CanChangeContext);
        await vm.PayCommand.ExecuteAsync(null);
        Assert.Empty(vm.PaymentAmount); Assert.Equal("Server unavailable", vm.Error);
        await vm.PayCommand.ExecuteAsync(null); Assert.Equal(1, posts);
    }

    [Fact]
    public async Task Role_permission_retry_updates_the_created_role_instead_of_creating_another()
    {
        var role = new RoleResponse(Guid.NewGuid(), "New role", null, false, null, DateTimeOffset.UtcNow);
        var creates = 0; var updates = 0; var permissionSaves = 0; var session = Owner();
        using var http = Client((request, _) =>
        {
            if (request.Method == HttpMethod.Post) { creates++; return Task.FromResult(Ok(role)); }
            if (request.Method == HttpMethod.Put && request.RequestUri!.AbsolutePath.EndsWith("/permissions"))
            {
                permissionSaves++;
                return Task.FromResult(permissionSaves == 1 ? Failure() : Ok(new RoleDetailResponse(role.Id, role.Name, null, false, null, [], role.CreatedAt, role.CreatedAt)));
            }
            if (request.Method == HttpMethod.Put) { updates++; return Task.FromResult(Ok(role)); }
            return Task.FromResult(Ok<IReadOnlyList<RoleResponse>>([role]));
        });
        using var vm = new RolesWorkspaceViewModel(new(http, session), session);
        vm.NewCommand.Execute(null); vm.Name = role.Name; vm.ApplyToCurrentStore = false;
        await vm.SaveCommand.ExecuteAsync(null); Assert.True(vm.IsEditing); Assert.Contains("bộ quyền", vm.Error); Assert.False(vm.CanChooseScope);
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.Null(vm.Error); Assert.False(vm.IsEditing); Assert.Equal(1, creates); Assert.Equal(1, updates); Assert.Equal(2, permissionSaves);
    }

    [Fact]
    public async Task Translation_refresh_does_not_discard_unsaved_edits()
    {
        var reads = 0; var session = Owner();
        using var http = Client((_, _) => { reads++; return Task.FromResult(Ok(new I18nDictionaryResponse("vi", new Dictionary<string, string> { ["app.title"] = "Title" }))); });
        using var vm = new TranslationWorkspaceViewModel(new(http, session), session);
        await vm.InitializeAsync(); vm.Entries[0].Text = "Unsaved title";
        await vm.RefreshCommand.ExecuteAsync(null);
        Assert.Equal(1, reads); Assert.Equal("Unsaved title", vm.Entries[0].Text); Assert.NotNull(vm.Error); Assert.False(vm.CanChooseLanguage);
    }

    [Fact]
    public async Task Created_store_is_not_resubmitted_after_a_failed_list_refresh()
    {
        var posts = 0; var session = Owner();
        using var http = Client((request, _) =>
        {
            if (request.Method == HttpMethod.Post) { posts++; return Task.FromResult(Ok(new StoreDetailResponse(Guid.NewGuid(), "New store", null, true))); }
            return Task.FromResult(Failure());
        });
        using var vm = new OrganizationWorkspaceViewModel(new(http, session), new(http, session), new(http, session), new(http, session), new Dialogs(), session);
        vm.NewStoreCommand.Execute(null); vm.StoreName = "New store";
        await vm.SaveStoreCommand.ExecuteAsync(null); Assert.False(vm.IsEditing); Assert.Empty(vm.StoreName);
        await vm.SaveStoreCommand.ExecuteAsync(null); Assert.Equal(1, posts);
    }

    [Theory]
    [InlineData("12345")]
    [InlineData("123456\n")]
    [InlineData("１２３４５６")]
    [InlineData("12a456")]
    public async Task Invalid_pin_is_rejected_before_calling_api(string pin)
    {
        var requests = 0; var session = Owner();
        using var http = Client((_, _) => { requests++; return Task.FromResult(Failure()); });
        using var vm = new AccountWorkspaceViewModel(new(http, session), Substitute.For<INavigationService>(), session) { OldPin = "654321", NewPin = pin, ConfirmPin = pin };
        await vm.ChangePinCommand.ExecuteAsync(null); Assert.Equal(0, requests); Assert.NotNull(vm.Error); Assert.True(session.IsLoggedIn);
    }

    [Fact]
    public async Task Disposing_workspace_cancels_pending_request_and_is_idempotent()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var http = Client(async (_, ct) => { entered.SetResult(); await Task.Delay(Timeout.Infinite, ct); return Failure(); });
        var session = Owner(); var vm = new SuppliersWorkspaceViewModel(new(http, session), new(http, session), new Dialogs(), session);
        var pending = vm.InitializeAsync(); await entered.Task; vm.Dispose(); vm.Dispose(); await pending;
        Assert.False(vm.IsLoading); Assert.Empty(vm.Suppliers); Assert.Null(vm.Error);
    }

    [Fact]
    public async Task Report_clients_preserve_selected_store_in_both_new_queries()
    {
        var urls = new List<Uri>(); var session = Owner(); var store = Guid.Parse(session.StoreId!);
        using var http = Client((request, _) =>
        {
            urls.Add(request.RequestUri!);
            return Task.FromResult(request.RequestUri!.AbsolutePath.EndsWith("slow-moving") ? Ok<IReadOnlyList<SlowMovingItemResponse>>([]) : Ok<IReadOnlyList<TopSellingProductItem>>([]));
        });
        var api = new ReportApiClient(http, session);
        await api.TopSellingAsync(DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now, 7, store, default);
        await api.SlowMovingAsync(45, store, default);
        Assert.All(urls, url => Assert.Contains($"storeId={store}", url.Query));
        Assert.Contains("limit=7", urls[0].Query); Assert.Contains("days=45", urls[1].Query);
    }

    [Fact]
    public async Task Advanced_reports_load_when_owner_selects_all_stores_without_store_id()
    {
        var session = new SessionService();
        session.SetSession("token", "refresh", Guid.NewGuid().ToString(), "Owner", "Owner", string.Empty, "Tất cả chi nhánh", isChainOwner: true);
        var requestedUrls = new List<string>();
        using var http = Client((request, _) =>
        {
            var path = request.RequestUri!.AbsolutePath;
            requestedUrls.Add(path);
            if (path.EndsWith("/categories"))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StringContent("{\"error\":{\"message\":\"Thiếu ngữ cảnh cửa hàng.\"}}") });
            if (path.EndsWith("/employees"))
                return Task.FromResult(Ok(new PagedResponse<POS.Contracts.V1.Employees.EmployeeResponse>([], 1, 100, 0)));
            if (path.EndsWith("/top-selling"))
                return Task.FromResult(Ok<IReadOnlyList<TopSellingProductItem>>([new(Guid.NewGuid(), "SKU1", "SP Test", 5, 100_000m)]));
            return Task.FromResult(Ok<IReadOnlyList<TopSellingProductItem>>([]));
        });

        using var vm = new AdvancedReportsWorkspaceViewModel(
            new(http, session), new(http, session), new(http, session), new(http, session), new(http, session), session);
        vm.ShowTypeSelector = false;
        vm.ReportType = "top-selling";

        await vm.InitializeAsync();

        Assert.Null(vm.Error);
        Assert.Single(vm.TopSelling);
        Assert.DoesNotContain("/api/v1/categories", requestedUrls);
        Assert.Contains("/api/v1/reports/top-selling", requestedUrls);
    }

    private sealed class Dialogs : IConfirmDialogService
    {
        public Task<bool> ShowConfirmAsync(ConfirmDialogOptions options) => Task.FromResult(true);
        public Task<bool> ShowDangerConfirmAsync(string title, string message, string? warningMessage = null, string confirmText = "") => Task.FromResult(true);
    }
    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => respond(request, cancellationToken);
    }
}
