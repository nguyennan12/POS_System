using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using POS.Application.UseCases.Payments.Commands.ProcessSePayWebhook;
using POS.Application.UseCases.Payments.DTOs;
using POS.Infrastructure.Payments;
using POS.Infrastructure.Persistence;

namespace POS.Infrastructure.Tests.Payments;

public class SePayDashboardProbeTests
{
    private const string Secret = "dashboard-probe-test-secret";
    // SePay documents Dashboard test-send as a sample payload with mock id=0.
    private const string Body = """
        {"id":0,"gateway":"TPBank","transactionDate":"2026-12-06 10:00:00",
        "accountNumber":"0123456789","subAccount":null,"code":null,
        "content":"Dashboard test","transferType":"in","description":"Test",
        "transferAmount":10000,"accumulated":0,"referenceCode":"TEST-PROBE"}
        """;

    [Theory]
    [InlineData("valid", true)]
    [InlineData("wrong-signature", false)]
    [InlineData("missing-signature", false)]
    [InlineData("stale", false)]
    [InlineData("tampered", false)]
    public async Task DashboardProbeRequiresAuthenticationAndNeverAccessesDatabase(string scenario, bool accepted)
    {
        var options = Options.Create(new SePayOptions
        {
            Enabled = true, Mode = "Production", BankCode = "TPBank",
            AccountNo = "0123456789", AccountName = "Test", WebhookSecret = Secret
        });
        var timestamp = DateTimeOffset.UtcNow.AddMinutes(scenario == "stale" ? -10 : 0)
            .ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        var signature = "sha256=" + Convert.ToHexStringLower(HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(scenario == "wrong-signature" ? "wrong" : Secret),
            Encoding.UTF8.GetBytes(timestamp + "." + Body)));
        var raw = Encoding.UTF8.GetBytes(Body + (scenario == "tampered" ? " " : ""));
        var payload = JsonSerializer.Deserialize<SePayWebhookDto>(Body, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        var envelope = new WebhookEnvelopeDto(SePay: payload, RawBody: raw,
            Signature: scenario == "missing-signature" ? null : signature, Timestamp: timestamp);
        var verifier = new SePayWebhookSignatureVerifier(options, TimeProvider.System);
        using var http = new HttpClient();
        var adapter = new SePayAdapter(http, options, [verifier], TimeProvider.System);
        // No database provider: any attempt to read or persist a probe fails this test.
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().Options);
        var result = await new SePayInbox(db, adapter, options).ReceiveAsync(envelope, default);
        Assert.Equal(accepted, result.IsSuccess);
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, true)]
    [InlineData(92704, true)]
    public void ValidatorAllowsZeroProbeAndPositiveTransactionsButRejectsNegativeIds(long id, bool accepted)
    {
        var payload = JsonSerializer.Deserialize<SePayWebhookDto>(Body, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        var command = new ProcessSePayWebhookCommand(payload with { Id = id },
            Encoding.UTF8.GetBytes(Body), "sha256=" + new string('a', 64), "1");
        Assert.Equal(accepted, new ProcessSePayWebhookCommandValidator().Validate(command).IsValid);
    }
}
