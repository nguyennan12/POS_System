namespace POS.Contracts.V1.Payments;

public record GenerateQrPaymentRequest(
    Guid OrderId,
    string Method,
    decimal? Amount = null
);

public record MomoWebhookRequest(
    string PartnerCode,
    string OrderId,
    string RequestId,
    long Amount,
    string OrderInfo,
    string OrderType,
    long TransId,
    int ResultCode,
    string Message,
    string PayType,
    long ResponseTime,
    string ExtraData,
    string Signature
);

public record SePayWebhookRequest(
    long Id, string Gateway, string TransactionDate, string AccountNumber,
    string? SubAccount, string? Code, string Content, string TransferType,
    string? Description, decimal TransferAmount, decimal Accumulated, string? ReferenceCode);
