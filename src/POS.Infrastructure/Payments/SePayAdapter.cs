using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using POS.Application.Abstractions.Payments;
using POS.Application.UseCases.Payments.DTOs;
using POS.Application.UseCases.Payments.Errors;
using POS.Domain.Common;
using POS.Domain.Orders.Enums;
using PaymentEntity = POS.Domain.Orders.Payment;

namespace POS.Infrastructure.Payments;

public sealed partial class SePayAdapter(HttpClient http, IOptions<SePayOptions> options, IEnumerable<IWebhookSignatureVerifier> verifiers,
    TimeProvider clock) : IPaymentGateway
{
    public PaymentMethod Method => PaymentMethod.BankTransfer;

    public Result<QrSessionDto> PrepareSession(QrSessionDto session, string merchantReference)
    {
        var o = options.Value;
        if (!o.IsConfigured) return PaymentErrors.GatewayUnavailable;
        return session with { BankCode = NormalizeBankCode(o.BankCode), AccountNo = o.AccountNo, AccountName = o.AccountName,
            Gateway = o.ExpectedGateway, Mode = o.Mode, WebhookAccountNo = string.IsNullOrWhiteSpace(o.WebhookAccountNo) ? o.AccountNo : o.WebhookAccountNo, SubAccount = o.SubAccount, TransferContent = (o.TransferPrefix + " " + merchantReference).Trim() };
    }

    public async Task<Result<QrSessionDto>> GenerateAsync(PaymentEntity payment, QrSessionDto session, CancellationToken ct)
    {
        var o = options.Value;
        if (!o.IsConfigured || payment.Amount <= 0 || payment.Amount != decimal.Truncate(payment.Amount)
            || payment.MerchantReference is null) return PaymentErrors.GatewayUnavailable;
        session = session with { BankCode = NormalizeBankCode(session.BankCode ?? o.BankCode), AccountNo = session.AccountNo ?? o.AccountNo,
            AccountName = session.AccountName ?? o.AccountName, Gateway = session.Gateway ?? o.ExpectedGateway,
            Mode = session.Mode ?? o.Mode, TransferContent = session.TransferContent ??
                (o.TransferPrefix + " " + payment.MerchantReference).Trim() };
        if (session.Mode != o.Mode) return PaymentErrors.GatewayUnavailable;
        // Official SePay QR image endpoint (VietQR here denotes the banking QR standard).
        var url = "https://vietqr.app/img?template=qronly&acc=" + Uri.EscapeDataString(session.AccountNo!)
            + "&bank=" + Uri.EscapeDataString(session.BankCode!) + "&amount=" + payment.Amount.ToString(CultureInfo.InvariantCulture)
            + "&des=" + Uri.EscapeDataString(session.TransferContent!) + "&holder=" + Uri.EscapeDataString(session.AccountName!);
        try
        {
            using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentType?.MediaType != "image/png"
                || response.Content.Headers.ContentLength > 1024 * 1024) return PaymentErrors.GatewayUnavailable;
            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var bytes = new MemoryStream();
            var buffer = new byte[8192];
            int read;
            while ((read = await stream.ReadAsync(buffer, ct)) != 0)
            {
                if (bytes.Length + read > 1024 * 1024) return PaymentErrors.GatewayUnavailable;
                bytes.Write(buffer, 0, read);
            }
            var png = bytes.ToArray();
            if (png.Length < 8 || !png.AsSpan(0, 8).SequenceEqual(new byte[] {137,80,78,71,13,10,26,10}))
                return PaymentErrors.GatewayUnavailable;
            return session with { QrCodeData = "data:image/png;base64," + Convert.ToBase64String(png), ProviderRef = payment.MerchantReference };
        }
        catch (HttpRequestException) { return PaymentErrors.GatewayUnavailable; }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return PaymentErrors.GatewayUnavailable; }
    }

    public Result<VerifiedWebhookDto> VerifyWebhook(WebhookEnvelopeDto webhook)
    {
        if (!verifiers.Single(x => x.Method == Method).Verify(webhook) || webhook.SePay is not { } p
            || p.Id <= 0 || p.TransferAmount <= 0 || p.TransferAmount > 9999999999999999m
            || p.TransferAmount != decimal.Truncate(p.TransferAmount) || p.TransferType is not ("in" or "out")
            || string.IsNullOrWhiteSpace(p.AccountNumber) || string.IsNullOrWhiteSpace(p.Gateway)
            || !TryDate(p.TransactionDate, out var occurredAt))
            return PaymentErrors.InvalidWebhook;
        // Bind the interpreted fields to the actual signed bytes, even for non-HTTP callers.
        try
        {
            if (JsonSerializer.Deserialize<SePayWebhookDto>(webhook.RawBody!, new JsonSerializerOptions(JsonSerializerDefaults.Web)) != p)
                return PaymentErrors.InvalidWebhook;
        }
        catch (JsonException) { return PaymentErrors.InvalidWebhook; }
        return new VerifiedWebhookDto(ExtractCode(p.Content, p.Code) ?? "", p.Id.ToString(CultureInfo.InvariantCulture),
            p.TransferAmount, p.TransferType == "in", occurredAt);
    }

    // SePay accepts bank codes/short names, e.g. TPBank, rather than display names like "TP Bank".
    private static string NormalizeBankCode(string value) => string.Concat(value.Where(c => !char.IsWhiteSpace(c)));

    public static bool TryDate(string value, out DateTimeOffset at)
    {
        if (DateTime.TryParseExact(value, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            at = new DateTimeOffset(date, TimeSpan.FromHours(7));
            return true;
        }
        at = default;
        return false;
    }

    public static string? ExtractCode(string? content, string? code)
    {
        var matches = MerchantReferencePattern().Matches(content ?? "");
        return matches.Count == 1 && (string.IsNullOrEmpty(code) || string.Equals(code, matches[0].Value, StringComparison.OrdinalIgnoreCase))
            ? matches[0].Value.ToUpperInvariant() : null;
    }

    [GeneratedRegex(@"(?<![A-Za-z0-9])POS[A-F0-9]{20}(?![A-Za-z0-9])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MerchantReferencePattern();
}
