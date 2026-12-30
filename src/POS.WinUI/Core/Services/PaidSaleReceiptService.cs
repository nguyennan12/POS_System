using Microsoft.Extensions.Configuration;
using POS.Contracts.V1.Invoices;
using POS.WinUI.Core.ApiClients;
namespace POS.WinUI.Core.Services;

public sealed record ReceiptPrintResult(bool Skipped = false, string? PdfPath = null);
public interface IPaidSaleReceiptService
{
    Task<ReceiptPrintResult> PrintAsync(Guid orderId);
}

public sealed class PaidSaleReceiptService(InvoiceApiClient invoices, ConfigApiClient config,
    IInvoiceOutputService output, SessionService session, IConfiguration configuration) : IPaidSaleReceiptService
{
    public async Task<ReceiptPrintResult> PrintAsync(Guid orderId)
    {
        var width = 80;
        var copies = 1;
        string? selectedPrinter = null;
        if (Guid.TryParse(session.StoreId, out var storeId))
        {
            var settings = await config.GetStoreConfigAsync(storeId);
            if (settings is not { Success: true, Data: not null })
                throw new InvalidOperationException("Không thể tải cấu hình in hóa đơn.");
            var values = settings.Data.Configs;
            if (bool.TryParse(values.GetValueOrDefault("auto_print"), out var autoPrint) && !autoPrint)
                return new(Skipped: true);
            if (values.GetValueOrDefault("printer_model") == "K58") width = 58;
            if (int.TryParse(values.GetValueOrDefault("print_copies"), out var count)) copies = Math.Clamp(count, 1, 3);
            selectedPrinter = values.GetValueOrDefault("printer_name") ?? values.GetValueOrDefault("printer_port");
        }
        var page = await invoices.GetAllAsync(new InvoiceFilterRequest(OrderId: orderId));
        var invoice = page.Items.Single(x => x.OrderId == orderId);
        var receipt = await invoices.GetSaleReceiptAsync(invoice.Id, width);
        if (receipt.InvoiceId != invoice.Id || receipt.IsReprint || receipt.AmountPaid != receipt.GrandTotal)
            throw new InvalidOperationException("Hóa đơn chưa được máy chủ xác nhận thanh toán đủ.");
        IReadOnlyList<string> names;
        try { names = output.GetPrinterNames(); }
        catch { names = []; } // A stopped spooler must not prevent saving the paid receipt.
        var physical = names.Where(InvoiceOutputService.IsPhysicalPrinter).ToArray();
        selectedPrinter ??= configuration["PrinterSettings:PrinterName"];
        var printer = selectedPrinter == InvoiceOutputService.SavePdfOption ||
                      selectedPrinter?.Contains("Microsoft Print to PDF", StringComparison.OrdinalIgnoreCase) == true
            ? null : physical.FirstOrDefault(p => p.Equals(selectedPrinter, StringComparison.OrdinalIgnoreCase)) ?? physical.FirstOrDefault();
        if (printer is not null)
        {
            try
            {
                if (output.PrintSaleReceipt(receipt, printer, copies)) return new();
            }
            catch (Exception) { /* Disconnected or removed printer: preserve the receipt as a PDF. */ }
        }
        var bytes = await invoices.DownloadReceiptPdfAsync(invoice.Id, width, reprint: false);
        return new(PdfPath: output.SaveReceiptPdf(bytes, invoice.InvoiceNo, reprint: false));
    }
}
