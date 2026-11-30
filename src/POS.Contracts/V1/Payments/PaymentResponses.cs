namespace POS.Contracts.V1.Payments;

public record QrPaymentResponse(
    Guid PaymentId,
    Guid OrderId,
    string Method,
    decimal Amount,
    string QrCodeData,
    string? DeepLink,
    DateTimeOffset ExpiresAt,
    string? BankCode = null, string? AccountNo = null, string? AccountName = null, string? TransferContent = null, string? Mode = null
);

public record PaymentStatusResponse(
    Guid PaymentId,
    Guid OrderId,
    string Method,
    decimal Amount,
    string Status,
    string? TransactionRef,
    DateTimeOffset? PaidAt
);

public record MomoWebhookResponse(
    int ResultCode,
    string Message
);

public record SePayWebhookResponse(
    bool Success,
    string Message
);
