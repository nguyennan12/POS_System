using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using POS.Contracts.V1.AI;
using POS.Contracts.V1.Chatbot;
using POS.Contracts.V1.Common;
using POS.Contracts.V1.Orders;
using POS.WinUI.Core.ApiClients;
using POS.WinUI.Core.Models;
using POS.WinUI.Core.Services;
using POS.WinUI.ViewModels.AiAssistant;
using POS.WinUI.ViewModels.Cashier;
namespace POS.WinUI.Tests.AI;

public sealed class AiOrderWorkflowTests
{
    [Fact]
    public void UnresolvedProduct_PrefillsSearch_AndDoesNotDisplayUnverifiedPriceOrStock()
    {
        var item = new AiOrderProposalItemViewModel(new(Guid.NewGuid(), "Coca 330ml", 2,
            null, null, null, "NotFound", null, null, []));
        Assert.Equal("Coca 330ml", item.Search);
        Assert.Contains("Chưa tìm thấy", item.Description);
        Assert.DoesNotContain("Tồn:", item.Description);
        Assert.DoesNotContain("Giá:", item.Description);
        item.Candidates = [new(Guid.NewGuid(), "Coca-Cola lon 330ml", "C330", "330", 100)];
        Assert.Contains("Cần chọn SKU", item.Description);
        Assert.DoesNotContain("Chưa tìm thấy", item.Description);
    }
    [Fact]
    public void Chat_ProposalStaysWithItsReply_AndConfirmIsVisibleAtLatestMessage()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            var directory = System.IO.Directory.CreateTempSubdirectory("pos-ai-inline-");
            try
            {
                var session = Session();
                var history = new AiChatHistoryStore(directory.FullName);
                var proposal = Proposal();
                var requests = 0;
                using var handler = new Api(_ => new(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(ApiResponse<AskAiResponse>.Ok(
                        new("Đã chuẩn bị đề xuất. Kiểm tra rồi bấm xác nhận.", DateTimeOffset.UtcNow,
                            OrderProposal: ++requests == 13 ? proposal : null)))
                });
                using var http = new HttpClient(handler) { BaseAddress = new Uri("http://localhost") };
                using var services = new ServiceCollection().AddSingleton(new AiOrderProposalApiClient(http, session)).BuildServiceProvider();
                using var vm = new AiAssistantViewModel(new(http, session), session, history, services);
                for (var i = 0; i < 12; i++)
                {
                    vm.MessageDraft = $"Câu hỏi cũ {i}";
                    vm.SendMessageCommand.ExecuteAsync(null).GetAwaiter().GetResult();
                }
                vm.MessageDraft = "Tạo đơn khách lẻ 2 Coca";
                vm.SendMessageCommand.ExecuteAsync(null).GetAwaiter().GetResult();
                var reply = vm.Messages.Last();
                Assert.Equal(proposal.Id, reply.OrderProposal!.Proposal.Id);
                Assert.Same(Assert.Single(vm.OrderProposals), reply.OrderProposal);
                vm.IsChatOpen = true;
                // Use the production message template in a bounded viewport. Avoid initializing
                // WPF's shared ProgressBar theme resources on a second test STA thread.
                var document = System.Xml.Linq.XDocument.Load(System.IO.Path.Combine(FindRepository(),
                    "src", "POS.WinUI", "Views", "AiAssistant", "AiAssistantView.xaml"));
                System.Xml.Linq.XNamespace presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
                var messages = document.Descendants(presentation + "ItemsControl")
                    .Single(element => (string?)element.Attribute("ItemsSource") == "{Binding Messages}");
                var template = new System.Xml.Linq.XElement(messages.Element(presentation + "ItemsControl.ItemTemplate")!.Elements().Single());
                template.SetAttributeValue(System.Xml.Linq.XNamespace.Xmlns + "x", "http://schemas.microsoft.com/winfx/2006/xaml");
                template.SetAttributeValue(System.Xml.Linq.XNamespace.Xmlns + "local", "clr-namespace:POS.WinUI.Views.AiAssistant;assembly=POS.WinUI");
                foreach (var element in template.Descendants().Where(element => element.Name.NamespaceName == "clr-namespace:POS.WinUI.Views.AiAssistant"))
                    element.Name = System.Xml.Linq.XName.Get(element.Name.LocalName, "clr-namespace:POS.WinUI.Views.AiAssistant;assembly=POS.WinUI");
                template.AddFirst(new System.Xml.Linq.XElement(presentation + "DataTemplate.Resources",
                    new System.Xml.Linq.XElement(presentation + "BooleanToVisibilityConverter",
                        new System.Xml.Linq.XAttribute(System.Xml.Linq.XName.Get("Key", "http://schemas.microsoft.com/winfx/2006/xaml"), "BoolToVis"))));
                var items = new System.Windows.Controls.ItemsControl { ItemsSource = vm.Messages,
                    ItemTemplate = (System.Windows.DataTemplate)System.Windows.Markup.XamlReader.Parse(template.ToString()) };
                items.Resources.Add("BoolToVis", new System.Windows.Controls.BooleanToVisibilityConverter());
                var scroll = new System.Windows.Controls.ScrollViewer { Content = items, Width = 346, Height = 240,
                    HorizontalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Disabled };
                scroll.Measure(new System.Windows.Size(346, 240));
                scroll.Arrange(new System.Windows.Rect(0, 0, 346, 240)); scroll.UpdateLayout();
                scroll.ScrollToEnd();
                System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                scroll.UpdateLayout();
                var card = Assert.Single(Descendants(scroll).OfType<POS.WinUI.Views.AiAssistant.AiOrderProposalCard>());
                Assert.Same(reply.OrderProposal, card.DataContext);
                var confirm = Assert.Single(Descendants(card).OfType<System.Windows.Controls.Button>(),
                    button => ReferenceEquals(button.Command, reply.OrderProposal.ConfirmCommand));
                var bounds = confirm.TransformToAncestor(scroll).TransformBounds(new System.Windows.Rect(confirm.RenderSize));
                Assert.True(confirm.IsEnabled);
                Assert.True(bounds.Top >= 0 && bounds.Bottom <= scroll.ActualHeight,
                    $"Confirmation is outside chat viewport: {bounds}, height {scroll.ActualHeight}");
                using var reopened = new AiAssistantViewModel(new(http, session), session, history, services);
                Assert.Equal(proposal.Id, reopened.Messages.Last().OrderProposal!.Proposal.Id);
            }
            catch (Exception ex) { failure = ex; }
            finally { directory.Delete(recursive: true); }
        });
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); thread.Join();
        if (failure is not null) throw new Exception("Inline proposal regression failed", failure);
    }

    private static IEnumerable<System.Windows.DependencyObject> Descendants(System.Windows.DependencyObject root)
    {
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var descendant in Descendants(child)) yield return descendant;
        }
    }
    private static readonly Guid Store = Guid.NewGuid(), Employee = Guid.NewGuid(), OrderId = Guid.NewGuid(), Sku = Guid.NewGuid();
    private static OrderDetailResponse Order(decimal qty = 2) => new(OrderId, Store, Guid.NewGuid(), null, null, null,
        "Draft", "VND", qty * 100, 20, 5, qty * 100 - 15, null, Employee, DateTimeOffset.UtcNow, null,
        [new(Guid.NewGuid(), Sku, "COCA", "Coca", qty, 100, 20, 5, qty * 100 - 15)], [], []);
    private static AiOrderProposalResponse Proposal() => new(Guid.NewGuid(), "Pending", 2, DateTime.UtcNow.AddMinutes(10),
        [new(Guid.NewGuid(), "Coca", 2, Sku, "Coca", "COCA", "Resolved", 100, 10, [])], 200, 20, 5, 185, null);
    private static SessionService Session()
    {
        var s = new SessionService(); s.SetSession("test", "refresh", Employee.ToString(), "Cashier", "Cashier", Store.ToString()); return s;
    }
    [Fact]
    public async Task Card_ConflictUpdatesPreview_AndRequiresAnotherClick()
    {
        var p = Proposal(); var updated = p with { Revision = 3, Total = 195 };
        using var handler = new Api(request => new(HttpStatusCode.Conflict) { Content = JsonContent.Create(ApiResponse<object>.Fail(new ApiError
            { Code = "AI_ORDER_PRICE_CHANGED", Message = "Giá đã thay đổi", UpdatedProposal = updated })) });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://localhost") };
        var opened = 0;
        var vm = new AiOrderProposalViewModel(p, new(http, Session()), () => true, _ => opened++);
        await vm.ConfirmCommand.ExecuteAsync(null);
        Assert.Equal(0, opened); Assert.Equal(3, vm.Proposal.Revision); Assert.Equal(195, vm.Proposal.Total);
        Assert.True(vm.CanConfirm); Assert.Single(handler.Calls);
    }
    [Fact]
    public async Task Card_BlocksCommitWhenExistingCartCannotBeOpened_AndExpiredCardCannotConfirm()
    {
        using var handler = new Api(_ => throw new InvalidOperationException("Must not send"));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://localhost") };
        var vm = new AiOrderProposalViewModel(Proposal(), new(http, Session()), () => false, _ => throw new Exception());
        await vm.ConfirmCommand.ExecuteAsync(null); Assert.Empty(handler.Calls);
        vm = new(Proposal() with { ExpiresAt = DateTime.UtcNow.AddSeconds(-1) }, new(http, Session()), () => true, _ => { });
        Assert.False(vm.ConfirmCommand.CanExecute(null));
    }
    [Fact]
    public async Task LoadedDraft_CheckoutReusesOrder_AndPreservesServerDiscountAndTax()
    {
        using var handler = new Api(request =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/checkout"))
                return new(HttpStatusCode.OK) { Content = JsonContent.Create(ApiResponse<CheckoutResponse>.Ok(new(OrderId, 185, 185, 0, "Paid", []))) };
            if (request.RequestUri.AbsolutePath == $"/api/v1/orders/{OrderId}")
                return new(HttpStatusCode.OK) { Content = JsonContent.Create(ApiResponse<OrderDetailResponse>.Ok(Order())) };
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(ApiResponse<object>.Ok(null!)) };
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://localhost") };
        var session = new SessionService();
        using var network = new NetworkStatusService(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            { ["ApiSettings:BaseUrl"] = "http://127.0.0.1:1" }).Build());
        var vm = new PosCashierMainViewModel(session, new LocalDeviceSettingsService(), network,
            Substitute.For<INavigationService>(), Substitute.For<ICfdDisplayService>(), Substitute.For<ICfdSyncService>(),
            new(http, session), new(http, session), new(http, session), new(http, session), new(http, session),
            new(http, session), new(http, session), new(http, session), new(http, session), new(http, session), new(http, session));
        session.SetSession("test", "refresh", Employee.ToString(), "Cashier", "Cashier", Store.ToString());
        vm.LoadDraftOrder(Order());
        Assert.Equal(OrderId, vm.CurrentDraftOrderId); Assert.Equal(Sku, Assert.Single(vm.CartItems).SkuId);
        vm.CheckoutCommand.Execute(null);
        Assert.Equal(185, vm.GrandTotal); Assert.Equal(5, vm.TaxTotal);
        await vm.ConfirmPaymentCommand.ExecuteAsync(null);
        Assert.Contains(handler.Calls, c => c == $"POST /api/v1/orders/{OrderId}/checkout");
        Assert.DoesNotContain(handler.Calls, c => c == "POST /api/v1/orders");
        Assert.DoesNotContain(handler.Calls, c => c.Contains("/items"));
        Assert.Null(vm.CurrentDraftOrderId); Assert.Empty(vm.CartItems);
        var timer = typeof(PosCashierMainViewModel).GetField("_clockTimer", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        (timer!.GetValue(vm) as System.Windows.Threading.DispatcherTimer)!.Stop();
    }
    private sealed class Api(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<string> Calls { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        { Calls.Add($"{request.Method} {request.RequestUri!.AbsolutePath}"); return Task.FromResult(respond(request)); }
    }

    [Fact]
    public void ProposalCard_RendersTypedItemsAndActions()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                using var handler = new Api(_ => throw new Exception("No request during render"));
                using var http = new HttpClient(handler) { BaseAddress = new Uri("http://localhost") };
                var vm = new AiOrderProposalViewModel(Proposal(), new(http, Session()), () => true, _ => { });
                var card = new POS.WinUI.Views.AiAssistant.AiOrderProposalCard { DataContext = vm, Width = 360 };
                card.Measure(new System.Windows.Size(360, 900));
                card.Arrange(new System.Windows.Rect(0, 0, 360, card.DesiredSize.Height)); card.UpdateLayout();
                System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                card.Measure(new System.Windows.Size(360, 900));
                card.Arrange(new System.Windows.Rect(0, 0, 360, card.DesiredSize.Height)); card.UpdateLayout();
                Assert.True(card.ActualHeight > 200);
                var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(360, (int)Math.Ceiling(card.ActualHeight), 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                bitmap.Render(card);
                var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
                encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
                var output = System.IO.Path.Combine(FindRepository(), "TestResults", "ai-order-proposal.png");
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(output)!);
                using var file = System.IO.File.Create(output); encoder.Save(file);
                vm.Invalidate();
            }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); thread.Join();
        if (failure is not null) throw new Exception("Proposal card render failed", failure);
    }
    private static string FindRepository()
    {
        var directory = new System.IO.DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !System.IO.File.Exists(System.IO.Path.Combine(directory.FullName, "POS.sln"))) directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repository not found");
    }
}
