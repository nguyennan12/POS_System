using System.Diagnostics;

namespace POS.Api.Middleware;

public sealed class PaymentWebhookTimingMiddleware(RequestDelegate next)
{
    public static readonly object TimestampKey = new();
    private static readonly Prometheus.Counter Requests = Prometheus.Metrics.CreateCounter(
        "pos_payment_webhook_requests_total", "Payment webhook responses", new Prometheus.CounterConfiguration { LabelNames = ["provider", "outcome"] });
    private static readonly Prometheus.Histogram Duration = Prometheus.Metrics.CreateHistogram(
        "pos_payment_webhook_duration_seconds", "Payment webhook response duration", new Prometheus.HistogramConfiguration { LabelNames = ["provider"] });

    public async Task InvokeAsync(HttpContext context)
    {
        var path = context.Request.Path.Value;
        var provider = path == "/api/v1/payments/webhook/sepay" ? "sepay" : path == "/api/v1/payments/webhook/momo" ? "momo" : null;
        if (provider is null) { await next(context); return; }
        var start = Stopwatch.GetTimestamp();
        context.Items[TimestampKey] = start;
        var failed = false;
        try { await next(context); }
        catch { failed = true; throw; }
        finally
        {
            Requests.WithLabels(provider, !failed && context.Response.StatusCode is >= 200 and < 300 ? "accepted" : "rejected").Inc();
            Duration.WithLabels(provider).Observe(Stopwatch.GetElapsedTime(start).TotalSeconds);
        }
    }
}
