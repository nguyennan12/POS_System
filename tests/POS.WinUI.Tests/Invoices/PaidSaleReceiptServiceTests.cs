using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using Microsoft.Extensions.Configuration;
using NSubstitute;
using POS.Contracts.V1.Common;
using POS.Contracts.V1.Config;
using POS.Contracts.V1.Invoices;
using POS.Contracts.V1.Orders;
using POS.WinUI.Core.ApiClients;
using POS.WinUI.Core.Services;

namespace POS.WinUI.Tests.Invoices;

public sealed class PaidSaleReceiptServiceTests
{
    [Theory]
    [InlineData(InvoiceOutputService.SavePdfOption)]
    [InlineData("Microsoft Print to PDF")]
    public async Task Explicit_pdf_selection_is_honored_even_if_a_physical_printer_exists(string selection)
    {
        using var f = new Fixture();
        f.Values["printer_name"] = selection;
        f.Output.GetPrinterNames().Returns(new[] { "Counter Printer" });
        Assert.Equal("saved-original.pdf", (await f.Service.PrintAsync(f.OrderId)).PdfPath);
        f.Output.DidNotReceive().PrintSaleReceipt(Arg.Any<ReceiptDataResponse>(), Arg.Any<string>(), Arg.Any<int>());
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Missing_or_disconnected_printer_saves_original_pdf_at_configured_width(bool virtualOnly, bool spoolerFails)
    {
        using var f = new Fixture();
        f.Output.GetPrinterNames().Returns(virtualOnly ? new[] { "Microsoft Print to PDF" } : Array.Empty<string>());
        if (spoolerFails) f.Output.GetPrinterNames().Returns(_ => throw new InvalidOperationException("Spooler stopped"));
        var result = await f.Service.PrintAsync(f.OrderId);
        Assert.Equal("saved-original.pdf", result.PdfPath);
        Assert.Contains("reprint=false", f.Download!.Query);
        Assert.Contains("paperWidth=58", f.Download.Query);
        f.Output.DidNotReceive().PrintSaleReceipt(Arg.Any<ReceiptDataResponse>(), Arg.Any<string>(), Arg.Any<int>());
        f.Output.Received(1).SaveReceiptPdf(Arg.Any<byte[]>(), "HD-TEST", false);
    }

    [Fact]
    public async Task Installed_printer_uses_saved_name_copies_and_receipt_template()
    {
        using var f = new Fixture();
        f.Output.GetPrinterNames().Returns(new[] { "Other printer", "Counter Printer", InvoiceOutputService.ChoosePrinter });
        f.Output.PrintSaleReceipt(Arg.Any<ReceiptDataResponse>(), "Counter Printer", 2).Returns(true);
        var result = await f.Service.PrintAsync(f.OrderId);
        Assert.Null(result.PdfPath);
        f.Output.Received(1).PrintSaleReceipt(Arg.Is<ReceiptDataResponse>(r => r.ReceiptHeader == "Configured header"
            && r.ReceiptFooter == "Configured footer" && r.WifiSsid == "Test WiFi" && r.PaperWidth == 58), "Counter Printer", 2);
        Assert.Null(f.Download);
    }

    [Fact]
    public async Task Failed_physical_print_falls_back_to_pdf_without_losing_paid_receipt()
    {
        using var f = new Fixture();
        f.Output.GetPrinterNames().Returns(new[] { "Counter Printer" });
        f.Output.PrintSaleReceipt(Arg.Any<ReceiptDataResponse>(), Arg.Any<string>(), Arg.Any<int>())
            .Returns(_ => throw new InvalidOperationException("Printer offline"));
        Assert.Equal("saved-original.pdf", (await f.Service.PrintAsync(f.OrderId)).PdfPath);
    }

    [Fact]
    public async Task Auto_print_off_does_not_query_or_print_an_invoice()
    {
        using var f = new Fixture();
        f.Values["auto_print"] = "false";
        Assert.True((await f.Service.PrintAsync(f.OrderId)).Skipped);
        Assert.Equal(0, f.InvoiceReads);
        Assert.Empty(f.Output.ReceivedCalls());
    }

    [Fact]
    public void Fallback_pdf_is_written_locally_without_a_virtual_printer_or_save_dialog()
    {
        var directory = Path.Combine(Path.GetTempPath(), "receipt-test-" + Guid.NewGuid().ToString("N"));
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            { ["PrinterSettings:PdfDirectory"] = directory }).Build();
        var output = new InvoiceOutputService(configuration);
        string? file = null;
        try
        {
            file = output.SaveReceiptPdf("%PDF-test"u8.ToArray(), "HD/TEST", false);
            Assert.Equal(directory, Path.GetDirectoryName(file));
            Assert.Equal("%PDF-test"u8.ToArray(), File.ReadAllBytes(file));
            Assert.DoesNotContain("REPRINT", Path.GetFileName(file));
        }
        finally { if (file is not null) File.Delete(file); if (Directory.Exists(directory)) Directory.Delete(directory); }
    }

    private sealed class Fixture : IDisposable
    {
        public Guid OrderId { get; } = Guid.NewGuid();
        private readonly Guid invoiceId = Guid.NewGuid();
        public Dictionary<string, string> Values { get; } = new()
            { ["auto_print"] = "true", ["printer_model"] = "K58", ["print_copies"] = "2", ["printer_name"] = "Counter Printer" };
        public IInvoiceOutputService Output { get; } = Substitute.For<IInvoiceOutputService>();
        public PaidSaleReceiptService Service { get; }
        public Uri? Download { get; private set; }
        public int InvoiceReads { get; private set; }
        private readonly HttpClient http;
        public Fixture()
        {
            var session = new SessionService();
            session.SetSession("token", "refresh", Guid.NewGuid().ToString(), "Cashier", "Cashier", Guid.NewGuid().ToString());
            http = new(new Handler(request =>
            {
                Assert.Equal("token", request.Headers.Authorization?.Parameter);
                var path = request.RequestUri!.AbsolutePath;
                if (path.EndsWith("/store")) return Json(new StoreConfigResponse(Guid.Parse(session.StoreId!), Values));
                if (path == "/api/v1/invoices")
                {
                    InvoiceReads++;
                    return Json(new PagedResponse<InvoiceSummaryResponse>([
                        new(invoiceId, OrderId, "HD-TEST", null, 100, 0, 100, DateTimeOffset.Now)], 1, 20, 1));
                }
                if (path.EndsWith("/receipt"))
                    return Json(new ReceiptDataResponse("Store", null, null, "ORDER", "Cashier", DateTimeOffset.Now,
                        [], 100, 0, 0, 100, 100, 0, "Configured header", "Configured footer")
                        { InvoiceId = invoiceId, InvoiceNo = "HD-TEST", PaperWidth = 58, WifiSsid = "Test WiFi" });
                Download = request.RequestUri;
                var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent("%PDF-original"u8.ToArray()) };
                response.Content.Headers.ContentType = new("application/pdf");
                return response;
            })) { BaseAddress = new("http://localhost/") };
            Output.SaveReceiptPdf(Arg.Any<byte[]>(), Arg.Any<string>(), false).Returns("saved-original.pdf");
            Service = new(new(http, session), new(http, session), Output, session, new ConfigurationBuilder().Build());
        }
        private static HttpResponseMessage Json<T>(T data) => new(HttpStatusCode.OK) { Content = JsonContent.Create(ApiResponse<T>.Ok(data)) };
        public void Dispose() => http.Dispose();
    }
    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => Task.FromResult(respond(request));
    }
}
