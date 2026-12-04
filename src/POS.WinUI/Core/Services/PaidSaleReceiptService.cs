using Microsoft.Extensions.Configuration;
using POS.Contracts.V1.Common;
using POS.Contracts.V1.Invoices;
using POS.WinUI.Core.ApiClients;
namespace POS.WinUI.Core.Services;

public sealed class PaidSaleReceiptService(InvoiceApiClient invoices, ConfigApiClient config,
    IInvoiceOutputService output, SessionService session, IConfiguration configuration)
{
    public async Task PrintAsync(Guid orderId)
    {
        var page = await invoices.GetAllAsync(new InvoiceFilterRequest(OrderId: orderId));
        var invoice = page.Items.Single();
        var width = 80;
        var copies = 1;
        if (Guid.TryParse(session.StoreId, out var storeId))
        {
            var settings = await config.GetStoreConfigAsync(storeId);
            if (settings?.Data?.Configs is { } values)
            {
                if (values.GetValueOrDefault("auto_print") == "false") return;
                if (values.GetValueOrDefault("printer_model") == "K58") width = 58;
                if (int.TryParse(values.GetValueOrDefault("print_copies"), out var count)) copies = Math.Clamp(count, 1, 3);
            }
        }
        var receipt = await invoices.GetSaleReceiptAsync(invoice.Id, width);
        var printer = configuration["PrinterSettings:PrinterName"] ?? InvoiceOutputService.ChoosePrinter;
        if (!output.PrintSaleReceipt(receipt, printer, copies)) throw new InvalidOperationException("Receipt printing did not complete.");
    }
}
