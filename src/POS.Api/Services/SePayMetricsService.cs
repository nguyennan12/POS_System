using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using POS.Infrastructure.Payments;
using POS.Infrastructure.Persistence;

namespace POS.Api.Services;

public sealed class SePayMetricsService(IServiceScopeFactory scopes, IOptions<SePayOptions> options) : BackgroundService
{
    private static readonly Prometheus.Gauge Inbox = Prometheus.Metrics.CreateGauge("pos_sepay_transactions",
        "Durable SePay receipts by state", new Prometheus.GaugeConfiguration { LabelNames = ["state"] });
    private static readonly Prometheus.Gauge RecoveryAge = Prometheus.Metrics.CreateGauge("pos_sepay_reconciliation_age_seconds", "Age of last successful reconciliation checkpoint");
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (options.Value.IsConfigured)
                {
                    using var scope = scopes.CreateScope();
                    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                    var counts = await db.Set<SePayBankTransaction>().Where(x => x.Mode == options.Value.Mode)
                        .GroupBy(x => x.Status).Select(x => new { State = x.Key, Count = x.Count() }).ToListAsync(stoppingToken);
                    foreach (var state in new[] { "Received", "Processed", "Retry", "RequiresReconciliation" })
                        Inbox.WithLabels(state).Set(counts.FirstOrDefault(x => x.State == state)?.Count ?? 0);
                    var checkpoint = await db.Set<SePayReconciliationCheckpoint>().AsNoTracking().FirstOrDefaultAsync(x => x.Mode == options.Value.Mode, stoppingToken);
                    if (checkpoint is not null) RecoveryAge.Set(Math.Max(0, (DateTime.UtcNow - checkpoint.Through).TotalSeconds));
                }
            }
            catch (Exception) when (!stoppingToken.IsCancellationRequested) { /* Telemetry cannot interrupt POS or payment processing. */ }
            await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
        }
    }
}
