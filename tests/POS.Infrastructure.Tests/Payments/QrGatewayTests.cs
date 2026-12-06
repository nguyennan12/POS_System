using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging;
using NSubstitute;
using POS.Application.Abstractions.Payments;
using POS.Application.UseCases.Payments.DTOs;
using POS.Domain.Orders;
using POS.Domain.Orders.Enums;
using POS.Infrastructure.Payments;

namespace POS.Infrastructure.Tests.Payments;

public class QrGatewayTests
{
    private const string Secret = "unit-test-secret-only";
    private static readonly MomoOptions Momo = new()
    {
        PartnerCode = "TEST", AccessKey = "test-access", SecretKey = Secret,
        IpnUrl = "https://merchant.example/ipn", RedirectUrl = "https://merchant.example/result"
    };

    private static MomoWebhookDto Payload() => new("TEST", "merchant-id", "merchant-id", 180000,
        "Order", "momo_wallet", 1234567, 0, "Successful.", "qr", 1700000000000,
        Convert.ToBase64String(Encoding.UTF8.GetBytes("{\"orderId\":\"11111111-1111-1111-1111-111111111111\"}")), "");

    private static string IndependentSignature(MomoWebhookDto p) => Convert.ToHexStringLower(
        HMACSHA256.HashData(Encoding.UTF8.GetBytes(Secret), Encoding.UTF8.GetBytes(
            $"accessKey=test-access&amount={p.Amount}&extraData={p.ExtraData}&message={p.Message}&orderId={p.OrderId}&orderInfo={p.OrderInfo}&orderType={p.OrderType}&partnerCode={p.PartnerCode}&payType={p.PayType}&requestId={p.RequestId}&responseTime={p.ResponseTime}&resultCode={p.ResultCode}&transId={p.TransId}")));

    [Fact]
    public void Momo_VerifiesOfficialFieldOrder_AndExtractsSignedOrder()
    {
        var payload = Payload();
        payload = payload with { Signature = IndependentSignature(payload) };
        var verifier = new MomoWebhookSignatureVerifier(Options.Create(Momo));
        Assert.True(verifier.Verify(new(Momo: payload)));
        var adapter = new MoMoPaymentAdapter(new HttpClient(), Options.Create(Momo), [verifier]);
        var result = adapter.VerifyWebhook(new(Momo: payload));
        Assert.True(result.IsSuccess);
        Assert.Equal(Guid.Parse("11111111-1111-1111-1111-111111111111"), result.Value!.OrderId);
        Assert.Equal("1234567", result.Value.TransactionReference);
        Assert.Equal(TimeSpan.FromMinutes(5), result.Value.TimestampTolerance);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("wrong")]
    [InlineData("malformed")]
    [InlineData("amount")]
    [InlineData("message")]
    [InlineData("order")]
    public void Momo_RejectsMissingInvalidOrTamperedSignature(string kind)
    {
        var payload = Payload();
        payload = payload with { Signature = IndependentSignature(payload) };
        payload = kind switch
        {
            "missing" => payload with { Signature = "" },
            "wrong" => payload with { Signature = new string('0', 64) },
            "malformed" => payload with { Signature = new string('x', 64) },
            "amount" => payload with { Amount = payload.Amount + 1 },
            "message" => payload with { Message = "tampered" },
            _ => payload with { OrderId = "another-order" }
        };
        Assert.False(new MomoWebhookSignatureVerifier(Options.Create(Momo)).Verify(new(Momo: payload)));
    }

    [Theory]
    [InlineData(0, true, true)]
    [InlineData(9000, true, true)]
    [InlineData(1006, false, true)]
    [InlineData(1000, false, false)]
    [InlineData(7000, false, false)]
    [InlineData(7002, false, false)]
    [InlineData(8000, false, false)]
    public void Momo_MapsResultCodesForAutoCapture(int code, bool success, bool final)
    {
        var p = Payload() with { ResultCode = code };
        p = p with { Signature = IndependentSignature(p) };
        var verifier = new MomoWebhookSignatureVerifier(Options.Create(Momo));
        var result = new MoMoPaymentAdapter(new HttpClient(), Options.Create(Momo), [verifier]).VerifyWebhook(new(Momo: p));
        Assert.True(result.IsSuccess);
        Assert.Equal(success, result.Value!.Success);
        Assert.Equal(final, result.Value.IsFinal);
    }

    [Fact]
    public void SePay_OfficialHmacBindsTimestampAndRawBody()
    {
        var options = Options.Create(new SePayOptions { Enabled = true, BankCode = "MB", AccountNo = "12345",
            AccountName = "Test", ExpectedGateway = "MBBank", WebhookSecret = Secret });
        var payload = new SePayWebhookDto(92704, "MBBank", "2026-11-29 10:00:00", "12345", null, "POS0123456789ABCDEF0123",
            "POS0123456789ABCDEF0123 chuyen tien", "in", "", 180000, 0, "FT123");
        var raw = JsonSerializer.SerializeToUtf8Bytes(payload, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
        var signed = Encoding.UTF8.GetBytes(timestamp + ".").Concat(raw).ToArray();
        var signature = "sha256=" + Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(Secret), signed));
        var logger = Substitute.For<ILogger<SePayWebhookSignatureVerifier>>();
        var verifier = new SePayWebhookSignatureVerifier(options, TimeProvider.System, logger);
        var envelope = new WebhookEnvelopeDto(SePay: payload, RawBody: raw, Signature: signature, Timestamp: timestamp);
        var adapter = new SePayAdapter(new HttpClient(), options, [verifier], TimeProvider.System);
        Assert.True(adapter.VerifyWebhook(envelope).IsSuccess);
        Assert.False(verifier.Verify(envelope with { Signature = null }));
        Assert.False(verifier.Verify(envelope with { Timestamp = "1" }));
        Assert.False(verifier.Verify(envelope with { Timestamp = long.MaxValue.ToString() }));
        Assert.False(verifier.Verify(envelope with { RawBody = [.. raw, (byte)' '] }));
        Assert.True(adapter.VerifyWebhook(envelope with { SePay = payload with { TransferAmount = 1 } }).IsFailure);
        Assert.Equal("POS0123456789ABCDEF0123", SePayAdapter.ExtractCode(payload.Content, payload.Code));
        Assert.Null(SePayAdapter.ExtractCode(payload.Content + " POSAAAAAAAAAAAAAAAAAAAA", null));
        Assert.Null(SePayAdapter.ExtractCode(payload.Content, "POSAAAAAAAAAAAAAAAAAAAA"));
        var diagnostics = logger.ReceivedCalls()
            .Where(call => call.GetMethodInfo().Name == nameof(ILogger.Log))
            .Select(call => call.GetArguments()[2]?.ToString() ?? "").ToArray();
        Assert.Contains(diagnostics, message => message.Contains("MissingOrMalformedSignature"));
        Assert.Contains(diagnostics, message => message.Contains("TimestampOutsideTolerance"));
        Assert.Contains(diagnostics, message => message.Contains("SignatureMismatch"));
        Assert.All(diagnostics, message =>
        {
            Assert.DoesNotContain(Secret, message);
            Assert.DoesNotContain(signature, message);
            Assert.DoesNotContain(payload.AccountNumber, message);
            Assert.DoesNotContain(payload.Content, message);
        });
    }

    [Fact]
    public async Task Momo_CreateRequestIsSignedWithStableIds_AndUncertaintyStaysPending()
    {
        var payment = Payment.CreatePendingQr(Guid.NewGuid(), PaymentMethod.MoMo, 180000,
            "POS0123456789ABCDEF0123", "{}");
        var session = new QrSessionDto("", null, DateTimeOffset.UtcNow.AddMinutes(15));
        var http = new HttpClient(new CallbackHandler(async request =>
        {
            using var json = JsonDocument.Parse(await request.Content!.ReadAsStringAsync());
            var root = json.RootElement;
            var orderId = root.GetProperty("orderId").GetString();
            Assert.Equal(payment.MerchantReference, orderId);
            Assert.Equal(orderId, root.GetProperty("requestId").GetString());
            var canonical = $"accessKey=test-access&amount=180000&extraData={root.GetProperty("extraData").GetString()}&ipnUrl=https://merchant.example/ipn&orderId={orderId}&orderInfo=POS {payment.OrderId:N}&partnerCode=TEST&redirectUrl=https://merchant.example/result&requestId={orderId}&requestType=captureWallet";
            Assert.Equal(Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(Secret), Encoding.UTF8.GetBytes(canonical))),
                root.GetProperty("signature").GetString());
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(new { resultCode = 0, orderId, requestId = orderId,
                    amount = 180000, payUrl = "https://payment.example/pay" }), Encoding.UTF8, "application/json")
            };
        })) { BaseAddress = new Uri(Momo.ApiBaseUrl) };
        var adapter = new MoMoPaymentAdapter(http, Options.Create(Momo), []);
        var result = await adapter.GenerateAsync(payment, session, default);
        Assert.True(result.IsSuccess);
        Assert.Equal("https://payment.example/pay", result.Value!.QrCodeData);
        Assert.Equal(session.ExpiresAt, result.Value.ExpiresAt);
        var failure = new MoMoPaymentAdapter(new HttpClient(new CallbackHandler(_ => throw new HttpRequestException()))
            { BaseAddress = new Uri(Momo.ApiBaseUrl) }, Options.Create(Momo), []);
        Assert.True((await failure.GenerateAsync(payment, session, default)).IsFailure);
        Assert.Equal(PaymentStatus.Pending, payment.Status);
    }

    [Theory]
    [InlineData("MB", "MB")]
    [InlineData(" TP Bank ", "TPBank")]
    public async Task SePay_QrUsesOfficialImageContractAndImmutableBeneficiarySnapshot(string bankCode, string expectedCode)
    {
        var configured = new SePayOptions { Enabled = true, Mode = "Sandbox", BankCode = bankCode, AccountNo = "123",
            AccountName = "TEST ACCOUNT", WebhookSecret = Secret };
        var client = new HttpClient(new CallbackHandler(request =>
        {
            Assert.Equal("vietqr.app", request.RequestUri!.Host);
            Assert.Contains("acc=123", request.RequestUri.Query);
            Assert.Contains("bank=" + expectedCode, request.RequestUri.Query);
            Assert.Contains("amount=100000", request.RequestUri.Query);
            Assert.Contains("des=POS0123456789ABCDEF0123", request.RequestUri.Query);
            Assert.DoesNotContain("CHANGED", request.RequestUri.Query);
            var bytes = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jRZkAAAAASUVORK5CYII=");
            var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
            response.Content.Headers.ContentType = new("image/png");
            return Task.FromResult(response);
        }));
        var adapter = new SePayAdapter(client, Options.Create(configured), [], TimeProvider.System);
        var payment = Payment.CreatePendingQr(Guid.NewGuid(), PaymentMethod.BankTransfer, 100000, "POS0123456789ABCDEF0123", "{}");
        var prepared = adapter.PrepareSession(new("", null, DateTimeOffset.UtcNow.AddMinutes(15)), payment.MerchantReference!);
        Assert.Equal(expectedCode, prepared.Value!.BankCode);
        configured.AccountNo = "CHANGED";
        // A reserved session created before normalization must also remain retryable.
        var result = await adapter.GenerateAsync(payment, prepared.Value with { BankCode = bankCode }, default);
        Assert.True(result.IsSuccess);
        Assert.Equal("123", result.Value!.AccountNo);
        Assert.Equal(expectedCode, result.Value.BankCode);
        Assert.StartsWith("data:image/png;base64,", result.Value.QrCodeData);
        configured.Enabled = false;
        Assert.True(adapter.PrepareSession(new("", null, default), "POS0123456789ABCDEF0123").IsFailure);
    }

    private sealed class CallbackHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => send(request);
    }
}
