using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging;
using POS.Application.Abstractions.Payments;
using POS.Application.UseCases.Payments.DTOs;
using POS.Domain.Orders.Enums;

namespace POS.Infrastructure.Payments;

public static class PaymentHmac
{
    public static string Sign(string secret, string value) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(value)));

    public static bool Verify(string secret, ReadOnlySpan<byte> body, string? signature)
    {
        if (string.IsNullOrWhiteSpace(secret) || signature is null || signature.Length != 64) return false;
        byte[] supplied;
        try { supplied = Convert.FromHexString(signature); }
        catch (FormatException) { return false; }
        var expected = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), body);
        return CryptographicOperations.FixedTimeEquals(expected, supplied);
    }
}

public sealed class MomoWebhookSignatureVerifier(IOptions<MomoOptions> options) : IWebhookSignatureVerifier
{
    public PaymentMethod Method => PaymentMethod.MoMo;

    // MoMo v2 captureWallet IPN signing fields, ordered exactly as documented:
    // https://developers.momo.vn/v3/vi/docs/payment/api/wallet/onetime/
    // This is deliberately different from the create-request signing string.
    public static string SigningData(string accessKey, MomoWebhookDto p) => string.Create(CultureInfo.InvariantCulture,
        $"accessKey={accessKey}&amount={p.Amount}&extraData={p.ExtraData}&message={p.Message}&orderId={p.OrderId}&orderInfo={p.OrderInfo}&orderType={p.OrderType}&partnerCode={p.PartnerCode}&payType={p.PayType}&requestId={p.RequestId}&responseTime={p.ResponseTime}&resultCode={p.ResultCode}&transId={p.TransId}");

    public bool Verify(WebhookEnvelopeDto webhook) => webhook.Momo is { } p
        && !string.IsNullOrWhiteSpace(options.Value.AccessKey)
        && PaymentHmac.Verify(options.Value.SecretKey, Encoding.UTF8.GetBytes(SigningData(options.Value.AccessKey, p)), p.Signature);
}

// https://developer.sepay.vn/vi/sepay-webhooks/xac-thuc
public sealed class SePayWebhookSignatureVerifier(IOptions<SePayOptions> options, TimeProvider clock,
    ILogger<SePayWebhookSignatureVerifier>? logger = null) : IWebhookSignatureVerifier
{
    public PaymentMethod Method => PaymentMethod.BankTransfer;
    public bool Verify(WebhookEnvelopeDto webhook)
    {
        if (!options.Value.IsConfigured) return Reject("SePayNotConfigured");
        if (webhook.RawBody is not { Length: > 0 } body) return Reject("EmptyBody");
        if (webhook.Signature is not { } signature || !signature.StartsWith("sha256=", StringComparison.Ordinal))
            return Reject("MissingOrMalformedSignature");
        if (!long.TryParse(webhook.Timestamp, NumberStyles.None, CultureInfo.InvariantCulture, out var timestamp))
            return Reject("MissingOrMalformedTimestamp");
        if (Math.Abs((decimal)clock.GetUtcNow().ToUnixTimeSeconds() - timestamp) > 300)
            return Reject("TimestampOutsideTolerance");
        var prefix = Encoding.UTF8.GetBytes(webhook.Timestamp + ".");
        return PaymentHmac.Verify(options.Value.WebhookSecret, [.. prefix, .. body], signature[7..])
            || Reject("SignatureMismatch");
    }

    private bool Reject(string reason)
    {
        logger?.LogWarning("SePay webhook signature rejected: {Reason}", reason);
        return false;
    }
}
