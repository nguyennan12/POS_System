using System.Text.Json;
using POS.Application.Abstractions.AI;
using POS.Application.UseCases.AI.Retrieval;
using POS.Application.UseCases.AI.Tools.Common;
using POS.Application.UseCases.AI.Tools.Customers;
using POS.Application.UseCases.AI.Tools.Invoices;
using POS.Application.UseCases.AI.Tools.Orders;
using static POS.Application.UseCases.AI.Tools.Common.AiToolNames;

namespace POS.Application.UseCases.AI.Queries.AskAi;

internal sealed class CustomerOrderLookup(AiRetrievalResult plan)
{
    private Guid? _customerId;
    private Guid? _orderId;
    private Guid? _invoiceId;

    internal int RoundLimit => plan.InvoiceDetail ? 5 : plan.InvoiceSearch ? 4 : 3;

    internal bool CanExecute(AiToolCall call) => call.Name switch
    {
        ListOrders => MatchesId(call.Arguments, "customerId", _customerId),
        GetOrderDetail or SearchInvoices => MatchesId(call.Arguments, "orderId", _orderId),
        GetInvoiceDetail => MatchesId(call.Arguments, "invoiceId", _invoiceId),
        _ => true
    };

    internal AiToolExecutionResult Project(AiToolExecutionResult result)
    {
        if (!plan.ItemsAndPaymentMethodsOnly || result.Data is not OrderDetailToolDto order)
            return result;

        return result with
        {
            Data = new
            {
                order.OrderId,
                order.Status,
                Items = order.Items.Select(item => new { item.SkuId, item.ProductName, item.Qty }).ToArray(),
                Payments = order.Payments.Select(payment => new { payment.Method, payment.Status }).ToArray()
            }
        };
    }

    internal string? NextTool(string name, AiToolExecutionResult result)
    {
        var unique = result.Success && (result.TotalCount ?? result.ResultCount) == 1;
        switch (name)
        {
            case SearchCustomers:
                _customerId = unique && result.Data is CustomerSearchToolItem[] { Length: 1 } customers
                    ? customers[0].CustomerId : null;
                _orderId = null;
                _invoiceId = null;
                return _customerId.HasValue ? ListOrders : null;
            case ListOrders:
                _orderId = unique && result.Data is OrderSummaryToolItemDto[] { Length: 1 } orders
                    ? orders[0].OrderId : null;
                _invoiceId = null;
                return !_orderId.HasValue ? null
                    : plan.OrderDetail ? GetOrderDetail
                    : plan.InvoiceSearch ? SearchInvoices : null;
            case GetOrderDetail when result.Success && plan.InvoiceSearch:
                return SearchInvoices;
            case SearchInvoices when plan.InvoiceDetail:
                _invoiceId = unique && result.Data is InvoiceSummaryToolItemDto[] { Length: 1 } invoices
                    ? invoices[0].InvoiceId : null;
                return _invoiceId.HasValue ? GetInvoiceDetail : null;
            default:
                return null;
        }
    }

    private static bool MatchesId(JsonElement arguments, string name, Guid? expected) =>
        expected.HasValue && AiToolArgumentReader.TryReadRequiredGuid(arguments, name, out var actual, out _)
        && actual == expected.Value;
}
