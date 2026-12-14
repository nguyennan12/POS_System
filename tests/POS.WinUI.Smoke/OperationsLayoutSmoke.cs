using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using POS.WinUI.Core.Extensions;
using POS.WinUI.Core.Services;
using POS.WinUI.ViewModels.Operations;
using POS.WinUI.Views.Shared;

// Offline layout verification only. No seeded business records and no login bypass in the product.
internal static class OperationsLayoutSmoke
{
    public static void Run()
    {
        Directory.CreateDirectory("artifacts/operations-ui");
        if (File.Exists("artifacts/operations-layout-error.log")) File.Delete("artifacts/operations-layout-error.log");
        var trace = new BindingErrors();
        PresentationTraceSources.DataBindingSource.Listeners.Add(trace);
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddSingleton(new HttpClient(new NoRequests()) { BaseAddress = new("http://localhost/") });
        services.AddWinUIServices();
        using var provider = services.BuildServiceProvider();
        var session = provider.GetRequiredService<SessionService>();
        session.SetSession("layout-test", "layout-test", Guid.NewGuid().ToString(), "Layout verification", "Owner", Guid.NewGuid().ToString(), "Kiểm tra bố cục", isChainOwner: true);
        var types = new[] { typeof(SuppliersWorkspaceViewModel), typeof(RolesWorkspaceViewModel), typeof(OrganizationWorkspaceViewModel),
            typeof(EmployeeHistoryWorkspaceViewModel), typeof(SkuPoliciesWorkspaceViewModel), typeof(StockHistoryWorkspaceViewModel), typeof(SePayWorkspaceViewModel),
            typeof(TranslationWorkspaceViewModel), typeof(AccountWorkspaceViewModel), typeof(VouchersWorkspaceViewModel), typeof(OrderManagementWorkspaceViewModel), typeof(AdvancedReportsWorkspaceViewModel) };
        foreach (var type in types)
        {
            using var vm = (ApiWorkspaceViewModel)provider.GetRequiredService(type);
            var host = new ContentControl { Content = vm, Background = (Brush)Application.Current.FindResource("InputBackgroundBrush"), Padding = new Thickness(20) };
            foreach (var (width, height) in new[] { (1000, 680), (1366, 768) })
            {
                host.Width = width; host.Height = height;
                host.Measure(new Size(width, height)); host.Arrange(new Rect(0, 0, width, height)); host.UpdateLayout();
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                VerifyTableColumns(host, type);
                var scroll = Descendants<ScrollViewer>(host).First();
                scroll.ScrollToTop(); host.UpdateLayout();
                Capture(host, $"{vm.TabId}-{width}-top");
                scroll.ScrollToBottom(); host.UpdateLayout();
                Capture(host, $"{vm.TabId}-{width}-bottom");
            }
        }
        RenderModules(provider);
        PresentationTraceSources.DataBindingSource.Listeners.Remove(trace);
        File.WriteAllText("artifacts/operations-layout-result.log", $"Rendered 12 workspaces at 1000x680 and 1366x768, top and bottom (48 captures), plus the 7 integrated module tab strips. Verified table columns against API DTO types.\nBinding errors:\n{trace.Errors}");
        if (trace.Errors.Length > 0) throw new InvalidOperationException(trace.Errors.ToString());
    }
    private static void RenderModules(IServiceProvider provider)
    {
        var assembly = typeof(ApiWorkspaceViewModel).Assembly;
        foreach (var area in new[] { "Inventory", "Products", "Employees", "Orders", "Promotions", "Reports", "Settings" })
        {
            var modelType = assembly.GetType($"POS.WinUI.ViewModels.{area}.{area}ViewModel")!;
            using var model = (POS.WinUI.ViewModels.Common.ManagementTabViewModelBase)provider.GetRequiredService(modelType);
            var viewType = assembly.GetType($"POS.WinUI.Views.{area}.{area}View")!;
            var view = (UserControl)Activator.CreateInstance(viewType)!;
            view.DataContext = model;
            view.Background = (Brush)Application.Current.FindResource("InputBackgroundBrush");
            var nav = model.Sections!;
            if (nav.Tabs.Count == 0) throw new InvalidOperationException(area + " has no integrated tabs.");
            foreach (var selected in new[] { nav.Tabs[0].Id, nav.Tabs.Last().Id }.Distinct())
            {
                nav.SelectCommand.ExecuteAsync(selected).GetAwaiter().GetResult();
                foreach (var (width, height) in new[] { (1000, 680), (1366, 768) })
                {
                    view.Width = width; view.Height = height;
                    view.Measure(new Size(width, height)); view.Arrange(new Rect(0, 0, width, height)); view.UpdateLayout();
                    Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                    if (Descendants<SectionTabs>(view).Count() != 1) throw new InvalidOperationException(area + " must have exactly one tab strip.");
                    Capture(view, $"module-{area}-{selected}-{width}");
                }
            }
        }
    }
    private static void VerifyTableColumns(DependencyObject root, Type modelType)
    {
        Type Resolve(Type type, string path)
        {
            foreach (var part in path.Split('.'))
                type = (Nullable.GetUnderlyingType(type) ?? type).GetProperty(part)?.PropertyType
                    ?? throw new InvalidOperationException($"Invalid UI binding {type.Name}.{part}");
            return type;
        }
        foreach (var grid in Descendants<DataGrid>(root))
        {
            var path = BindingOperations.GetBinding(grid, ItemsControl.ItemsSourceProperty)?.Path.Path;
            if (path == null) continue;
            var collection = Resolve(modelType, path);
            var enumerable = collection.GetInterfaces().Append(collection).First(t => t.IsGenericType && t.GetGenericTypeDefinition() == typeof(IEnumerable<>));
            var itemType = enumerable.GenericTypeArguments[0];
            foreach (var column in grid.Columns.OfType<DataGridBoundColumn>())
                if (column.Binding is Binding binding) Resolve(itemType, binding.Path.Path);
        }
    }
    private static void Capture(FrameworkElement element, string name)
    {
        var bitmap = new RenderTargetBitmap((int)element.Width, (int)element.Height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(element);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create($"artifacts/operations-ui/{name}.png"); encoder.Save(file);
    }
    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match) yield return match;
            foreach (var nested in Descendants<T>(child)) yield return nested;
        }
    }
    private sealed class BindingErrors : TraceListener
    {
        public System.Text.StringBuilder Errors { get; } = new();
        public override void Write(string? message) => Errors.Append(message);
        public override void WriteLine(string? message) => Errors.AppendLine(message);
    }
    private sealed class NoRequests : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Layout verification must not send API requests.");
    }
}
