using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using POS.Infrastructure.Persistence;

namespace POS.Infrastructure.Payments;

public sealed class SePayReconciliationService(HttpClient http, AppDbContext db, SePayInbox inbox,
    IOptions<SePayOptions> options)
{
    public async Task RecoverAsync(CancellationToken ct)
    {
        var o = options.Value;
        if (string.IsNullOrWhiteSpace(o.ApiToken)) throw new InvalidOperationException("SePay API token is required for recovery.");
        var checkpoint = await db.Set<SePayReconciliationCheckpoint>().FindAsync([o.Mode], ct);
        var through = DateTime.UtcNow;
        var recoveryRequestId = checkpoint?.RecoveryRequestId;
        var from = checkpoint?.RequestedFrom ?? checkpoint?.Through.AddHours(-24) ?? through.AddDays(-Math.Clamp(o.RecoveryLookbackDays, 1, 365));
        static string Date(DateTime value) => Uri.EscapeDataString(value.AddHours(7).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
        for (var page = 1; ; page++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, o.ApiBaseUrl + "transactions?per_page=100&page=" + page
                + "&transaction_date_sort=asc&transaction_date_from=" + Date(from) + "&transaction_date_to=" + Date(through));
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", o.ApiToken);
            using var response = await http.SendAsync(request, ct);
            if (response.StatusCode == System.Net.HttpStatusCode.TooManyRequests)
            {
                var delay = response.Headers.RetryAfter?.Delta ??
                    (response.Headers.RetryAfter?.Date - DateTimeOffset.UtcNow) ?? TimeSpan.FromSeconds(60);
                throw new SePayRateLimitException(TimeSpan.FromSeconds(Math.Clamp(delay.TotalSeconds, 1, 3600)));
            }
            response.EnsureSuccessStatusCode(); // Worker exponential retry keeps the checkpoint unchanged, including 429.
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            var root = body.RootElement;
            if (root.GetProperty("status").GetString() != "success") throw new InvalidOperationException("SePay recovery failed.");
            foreach (var item in root.GetProperty("data").EnumerateArray())
            {
                static string Str(JsonElement e, string key) => e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
                if (!SePayAdapter.TryDate(Str(item, "transaction_date"), out var at)) throw new InvalidOperationException("Invalid SePay date.");
                var amountIn = item.GetProperty("amount_in").GetDecimal();
                var amountOut = item.GetProperty("amount_out").GetDecimal();
                if (amountIn < 0 || amountOut < 0 || (amountIn > 0 && amountOut > 0)
                    || amountIn != decimal.Truncate(amountIn) || amountOut != decimal.Truncate(amountOut))
                    throw new InvalidOperationException("Invalid SePay amount.");
                var content = Str(item, "transaction_content");
                var row = new SePayBankTransaction {
                    Mode = o.Mode, DeliveryId = "api:" + Str(item, "id"), BankReference = Str(item, "reference_number"),
                    Gateway = Str(item, "bank_brand_name"), AccountNo = Str(item, "account_number"), SubAccount = Str(item, "va"),
                    Content = content, PaymentCode = SePayAdapter.ExtractCode(content, Str(item, "code")) ?? "",
                    Incoming = amountIn > 0, Amount = amountIn > 0 ? amountIn : amountOut, OccurredAt = at.UtcDateTime
                };
                if (row.DeliveryId == "api:" || row.Amount <= 0) throw new InvalidOperationException("Invalid SePay transaction.");
                await inbox.StoreAsync(row, ct);
            }
            if (!root.GetProperty("meta").GetProperty("pagination").GetProperty("has_more").GetBoolean()) break;
            await Task.Delay(500, ct); // Stay below the official 3 requests/second/IP limit.
        }
        if (checkpoint is null) db.Add(new SePayReconciliationCheckpoint { Mode = o.Mode, Through = through });
        else checkpoint.Through = through;
        await db.SaveChangesAsync(ct);
        if (recoveryRequestId.HasValue)
            await db.Set<SePayReconciliationCheckpoint>().Where(x => x.Mode == o.Mode && x.RecoveryRequestId == recoveryRequestId)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.RequestedFrom, (DateTime?)null)
                    .SetProperty(x => x.RecoveryRequestId, (Guid?)null), ct);
    }
}

public sealed class SePayRateLimitException(TimeSpan retryAfter) : Exception("SePay rate limit exceeded.")
{
    public TimeSpan RetryAfter { get; } = retryAfter;
}
