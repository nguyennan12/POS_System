using POS.Contracts.V1.Customers;
using POS.Contracts.V1.Inventory;

namespace POS.Contracts.V1.Orders;

public record OrderItemResponse(
    Guid Id,
    Guid SkuId,
    string SkuCode,
    string ProductName,
    decimal Qty,
    decimal UnitPrice,
    decimal DiscountAmount,
    decimal TaxAmount,
    decimal LineTotal
);

public record OrderDiscountResponse(
    Guid Id,
    Guid? PromotionId,
    Guid? VoucherId,
    decimal DiscountAmount,
    string? Description,
    DateTimeOffset AppliedAt
);

public record OrderPaymentResponse(
    Guid Id,
    string Method,
    decimal Amount,
    decimal? ChangeAmount,
    string? TransactionRef,
    string Status,
    DateTimeOffset? PaidAt
);

public record OrderSummaryResponse(
    Guid Id,
    Guid StoreId,
    Guid ShiftId,
    Guid? CustomerId,
    string? CustomerName,
    string? CustomerPhone,
    string Status,
    string CurrencyCode,
    decimal GrandTotal,
    int TotalItems,
    DateTimeOffset CreatedAt,
    DateTimeOffset? PaidAt
);

public record OrderDetailResponse(
    Guid Id,
    Guid StoreId,
    Guid ShiftId,
    Guid? CustomerId,
    string? CustomerName,
    string? CustomerPhone,
    string Status,
    string CurrencyCode,
    decimal Subtotal,
    decimal DiscountTotal,
    decimal TaxTotal,
    decimal GrandTotal,
    string? Note,
    Guid CreatedBy,
    DateTimeOffset CreatedAt,
    DateTimeOffset? PaidAt,
    IReadOnlyList<OrderItemResponse> Items,
    IReadOnlyList<OrderDiscountResponse> Discounts,
    IReadOnlyList<OrderPaymentResponse> Payments
);

public record ReceiptDataResponse(
    string StoreName,
    string? StoreAddress,
    string? StorePhone,
    string OrderNo,
    string CashierName,
    DateTimeOffset CreatedAt,
    IReadOnlyList<OrderItemResponse> Items,
    decimal Subtotal,
    decimal DiscountTotal,
    decimal TaxTotal,
    decimal GrandTotal,
    decimal AmountPaid,
    decimal ChangeAmount,
    string? ReceiptHeader,
    string? ReceiptFooter
)
{
    public Guid? InvoiceId { get; init; }
    public string? InvoiceNo { get; init; }
    public DateTimeOffset? IssuedAt { get; init; }
    public string? BuyerName { get; init; }
    public string? BuyerTaxCode { get; init; }
    public string? BuyerAddress { get; init; }
    public IReadOnlyList<OrderPaymentResponse> Payments { get; init; } = [];
    public bool IsReprint { get; init; }
    public int? PaperWidth { get; init; }
    public string? WifiSsid { get; init; }
    public string? WifiPassword { get; init; }
}

public record OrderPaidSideEffectsResponse(
    IReadOnlyList<StockTransactionResponse> StockTransactions,
    IReadOnlyList<StockAlertResponse> StockAlerts,
    PointTransactionResponse? PointTransaction
);

public record CheckoutResponse(
    Guid OrderId,
    decimal GrandTotal,
    decimal TotalPaid,
    decimal ChangeAmount,
    string Status,
    IReadOnlyList<OrderPaymentResponse> Payments,
    ReceiptDataResponse? ReceiptData = null,
    OrderPaidSideEffectsResponse? SideEffects = null
);
