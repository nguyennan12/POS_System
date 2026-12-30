using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using POS.Contracts.V1.Orders;
using POS.WinUI.Core.Services;
using POS.WinUI.Views.Shared;

namespace POS.WinUI.Tests.Invoices;

[Collection("Bank QR WPF")]
public sealed class ReceiptTemplateTests
{
    [Theory]
    [InlineData(58)]
    [InlineData(80)]
    public void Preview_and_print_share_configured_content_and_long_metadata_wraps(int width)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var receipt = new ReceiptDataResponse("Cửa Hàng Trung Tâm 1", "123 Nguyễn Huệ, Quận 1, TP.HCM", "0901234567", "ORDER",
                    "Thu ngân 3 - Cửa Hàng Trung Tâm", DateTimeOffset.Now,
                    [new(Guid.NewGuid(), Guid.NewGuid(), "SKU1", "Bánh cupcake Solite kem bơ sữa 276g", 1, 55600, 0, 4448, 60048),
                     new(Guid.NewGuid(), Guid.NewGuid(), "SKU2", "Bánh tráng Safoco Việt Nam gói 200g", 2, 15700, 0, 2512, 33912)],
                    87000, 0, 6960, 93960, 93960, 0, "ORAPOS - Tiêu đề đã cấu hình", "Cảm ơn quý khách! Hẹn gặp lại.")
                    { InvoiceNo = "HD-CH01-20261231-000012", BuyerName = "Trần Hoàng Nam", IsReprint = true,
                      PaperWidth = width, WifiSsid = "Configured Network", WifiPassword = "test-password",
                      Payments = [new(Guid.NewGuid(), "Cash", 93960, 0, null, "Success", DateTimeOffset.Now)] };
                var preview = new ReceiptPreview { Receipt = receipt };
                var printed = InvoiceOutputService.CreateReceiptDocument(receipt, width * 96d / 25.4, receipt.WifiSsid, receipt.WifiPassword);
                string Text(FlowDocument doc) => string.Join("\n", doc.Blocks.OfType<BlockUIContainer>()
                    .SelectMany(b => Descendants<TextBlock>(b.Child)).Select(t => t.Text));
                Assert.Equal(Text(printed), Text(preview.Document));
                Assert.Contains(receipt.ReceiptHeader!, Text(printed));
                Assert.Contains(receipt.ReceiptFooter!, Text(printed));
                Assert.Contains("Configured Network", Text(printed));
                Assert.Contains("BẢN SAO / REPRINT", Text(printed));
                Assert.Contains(receipt.CashierName, Text(printed));
                Assert.Contains(receipt.BuyerName!, Text(printed));
                var paginator = ((IDocumentPaginatorSource)printed).DocumentPaginator;
                printed.PageHeight = 1200;
                paginator.ComputePageCount();
                var page = paginator.GetPage(0);
                var directory = Environment.GetEnvironmentVariable("RECEIPT_PREVIEW_DIRECTORY");
                if (!string.IsNullOrWhiteSpace(directory))
                {
                    Directory.CreateDirectory(directory);
                    var render = new RenderTargetBitmap((int)Math.Ceiling(page.Size.Width * 2), (int)Math.Ceiling(page.Size.Height * 2), 192, 192, PixelFormats.Pbgra32);
                    render.Render(page.Visual);
                    var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(render));
                    using var file = File.Create(Path.Combine(directory, $"wpf-{width}.png")); png.Save(file);
                }
            }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); thread.Join();
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }
    private static IEnumerable<T> Descendants<T>(DependencyObject parent) where T : DependencyObject
    {
        if (parent is T match) yield return match;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            foreach (var child in Descendants<T>(VisualTreeHelper.GetChild(parent, i))) yield return child;
    }
}
